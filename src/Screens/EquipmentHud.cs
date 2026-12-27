using InkboundAccess.Buffers;
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using InkboundAccess.Combat;
using InkboundAccess.Events;
using InkboundAccess.Exploration;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using InkboundAccess.Speech;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using ShinyShoe.Ares;
using ShinyShoe.Ares.WorldHandle;
using ShinyShoe.EcsEventSystem;
using UnityEngine;
using UnityEngine.InputSystem;
using InputBinding = InkboundAccess.Input.InputBinding;
using EquipmentData = ShinyShoe.Ares.SharedSOs.EquipmentData;
using Tree = InkboundAccess.UI.Widgets.Tree;

namespace InkboundAccess.Screens
{
    /// <summary>The local player's equipment HUD and its remappable number-key actions.</summary>
    [HarmonyPatch]
    public static class EquipmentHud
    {
        private static Tree _tree;
        private static TreeItem _bindings, _vestiges, _consumables;
        private static AbilityHandScreenVisual _bindingHand;
        private static InventoryHandScreenVisual _inventoryHand;

        private static int _player = -1;
        private static int? _moveTo;
        private static EntityHandle _movingItem;
        private static float _moveDeadline;
        private static readonly Dictionary<string, string> Identities = new Dictionary<string, string>();
        // A selected consumable awaiting Enter, like an aimed binding awaiting its target.
        private static int _pendingSlot = -1;
        private static string _pendingIdentity;

        private static bool Available => WorldModel.Available && GameViewScreen.Root?.Manager != null;
        private static bool CanAct => Available && UIManager.Instance.ActiveRoot == GameViewScreen.Root
            && GameViewScreen.View.IsEnabled();
        private static WorldState.IReadonly World => WorldModel.Application.GetWorldClientRo().GetPredictedWorldStateRo();
        private static EntityHandle Player => WorldModel.Application.GetNetworkRo().LocalEntityHandleInWorld;

        internal static void Initialize()
        {
            _tree = GameViewScreen.Root.Add(new Tree("equipment")
            {
                Label = new Dynamic<string>(() => Loc.T("hud.equipment")),
                Hidden = new Dynamic<bool>(() => !Available),
            });
            _tree.QuickNav(Key.E);
            _bindings = _tree.Add(new TreeItem("equipment:bindings") { Label = new Dynamic<string>(() => GameText.UI("UI_Logbook_CollectionsAbilityHeader")) });
            _consumables = _tree.Add(new TreeItem("equipment:consumables") { Label = new Dynamic<string>(() => GameText.UI("UI_Logbook_CollectionsConsumableHeader")) });
            _vestiges = _tree.Add(new TreeItem("equipment:vestiges") { Label = new Dynamic<string>(() => GameText.UI("UI_Logbook_CollectionsEquipmentHeader")) });
            ItemBufferSources.Trinket(_tree.Add(new TreeItem("equipment:trinket")
            {
                Label = new Dynamic<string>(() => LivePartyBuild.TrinketLabel(Player)),
                Description = new Dynamic<string>(() => LivePartyBuild.TrinketDescription(Player)),
            }), () => LivePartyBuild.Trinket(Player), () => Player);
            _tree.SetFocusSound(() => _bindingHand?.GetFirstAbility()?.GetGameUIButton().PlayHoverAudio());
            _bindings.SetFocusSound(() => _bindingHand?.GetFirstAbility()?.GetGameUIButton().PlayHoverAudio());
            _vestiges.SetFocusSound(() => Enumerable.Range(0, 7).Select(Vestige).FirstOrDefault(ui => ui != null && ui.ItemData != null)?.GetGameUIButton().PlayHoverAudio());
            _consumables.SetFocusSound(() => Enumerable.Range(0, 2).Select(Consumable).FirstOrDefault(ui => ui != null && ui.ItemData != null)?.GetGameUIButton().PlayHoverAudio());
            _tree.Bind(new InputBinding
            {
                Id = "ReturnToGame", Key = Key.Escape, Phase = InputPhase.Press, AllowRepeat = false, Description = "hud.return",
                Action = e => { e.Prevent(); UIManager.Instance.SetFocus(GameViewScreen.View); },
            });
            for (int i = 0; i < 7; i++)
            {
                int slot = i;
                string readId = i < 5 ? "ReadBinding" + (i + 1) : "ReadConsumable" + (i - 4);
                ModInput.RegisterGameAction(new InputBinding
                {
                    Id = readId, Key = (Key)((int)Key.Digit1 + i), Shift = true, AllowRepeat = false,
                    Description = "hud.action." + readId,
                    When = e => CanAct,
                    Available = () => CanAct,
                    Action = e => { e.Prevent(); Guard(() => ScreenReader.Say(DescribeSlot(slot))); },
                });
                ModInput.RegisterGameAction(new InputBinding
                {
                    Id = i < 5 ? "AimAbility" + (i + 1) : "UseConsumable" + (i - 4),
                    Key = (Key)((int)Key.Digit1 + i),
                    Description = i < 5 ? "nav.action.AimAbility" + (i + 1) : "hud.action.UseConsumable" + (i - 4),
                    When = e => WorldModel.Available,
                    Available = () => CanAct && (slot < 5 ? BindingIdentity(slot) : ItemIdentity(Consumable(slot - 5))) != "",
                    Action = e =>
                    {
                        e.Prevent();
                        if (e.IsRepeat) return;
                        Guard(() => { if (slot < 5) ActivateBinding(slot, BindingIdentity(slot)); else UseConsumable(slot - 5, ItemIdentity(Consumable(slot - 5))); });
                    },
                });
            }
        }

        private static string DescribeSlot(int slot)
        {
            bool binding = slot < 5;
            int index = binding ? slot : slot - 5;
            string id = binding ? "equipment:binding:" + index : "equipment:consumable:" + index;
            string identity = binding ? BindingIdentity(index) : ItemIdentity(Consumable(index));
            if (_player != Player.Handle || !Identities.TryGetValue(id, out var previous) || previous != identity) return "";
            if (identity == "") return Loc.T("preview.empty");
            var row = (binding ? _bindings : _consumables).Children.FirstOrDefault(child => child.Id == id);
            if (row == null) return "";
            var description = Message.Raw(row.GetDescription());
            if (binding)
                return Message.Join("\n", Message.Raw(BindingName(Binding(index))), description).Resolve();
            var item = Consumable(index);
            return Message.Join("\n", Message.Raw(GameText.Key(item.ItemData.NameKey)),
                Message.Raw(Rarity(item.rarityVisualData, item.ItemData.Rarity)), description).Resolve();
        }

        private static string BindingName(AbilityUI ui)
        {
            bool critical = World.GetAbilityDBRo().TryGetAbilityInUseWillCrit(Player, ui.AbilityHandle, out var charged) && charged;
            return GameText.BindingName(GameText.Key(ui.AbilityData.NameKey), critical);
        }

        private static AbilityUI Binding(int slot) => _bindingHand == null ? null
            : _bindingHand.handPileUI.AbilityUIs.FirstOrDefault(ui => ui != null && ui.AbilityLocationIndex == slot);

        private static InventoryItemUI Consumable(int slot) => _inventoryHand == null ? null
            : slot == 0 ? _inventoryHand.worldItem1 : _inventoryHand.worldItem2;
        private static InventoryItemUI Vestige(int slot)
        {
            if (_inventoryHand == null) return null;
            return new[] { _inventoryHand.accessoryItem1, _inventoryHand.accessoryItem2, _inventoryHand.accessoryItem3,
                _inventoryHand.accessoryItem4, _inventoryHand.accessoryItem5, _inventoryHand.accessoryItem6, _inventoryHand.accessoryItem7 }[slot];
        }

        private static string BindingIdentity(int slot)
        {
            var ui = Binding(slot);
            return ui == null || !ui.AbilityHandle.IsValid || ui.AbilityData == null ? ""
                : ui.AbilityHandle.RawInt + ":" + ui.AbilityData.Guid;
        }
        private static string ItemIdentity(InventoryItemUI ui) => ui == null || ui.ItemData == null || !ui.ItemEntityHandle.IsValid
            ? "" : ui.ItemEntityHandle.Handle + ":" + ui.InventoryHandle.RawInt + ":" + ui.ItemData.Guid;

        private static void ActivateBinding(int slot, string identity)
        {
            if (ModLog.Debugging) Plugin.Log.LogDebug($"[combat] Requested binding slot {slot + 1}");
            if (!CanAct || identity != BindingIdentity(slot))
            {
                ModLog.Trace("[combat] Blocked action or stale binding slot");
                return;
            }
            var ui = Binding(slot);
            if (identity == "") { ScreenReader.Say(Loc.T("nav.no_ability")); return; }
            if (World.GetAbilityDBRo().GetAbilityInUseAtLocationIndex(Player, slot) != ui.AbilityHandle) return;
            UIManager.Instance.SetFocus(GameViewScreen.View, announce: false);
            string failure = BindingAvailability.Failure(ui.AbilityHandle);
            if (failure != null)
            {
                if (ModLog.Tracing) ModLog.Trace($"[combat] Binding unavailable: {failure}");
                ScreenReader.Say(BindingAvailability.NamedFailure(ui.AbilityHandle, failure));
                return;
            }
            if (_bindingHand.isLocked || _bindingHand.swapInteractionType != SwapInteractionType.Default || !ui.isInteractable)
            {
                ModLog.Trace("[combat] Binding hand locked, swapping or disabled");
                return;
            }
            // Clicking the aimed binding again deselects it natively, without speech.
            var targeting = WorldModel.Application.Targeting;
            bool deselecting = targeting.GetIsTargeting() && targeting.AbilityHandle == ui.AbilityHandle;
            NavigationCursor.PrepareEquipmentActivation();
            if (!GameButtons.Click(ui.GetGameUIButton())) return;
            UIManager.Instance.SetFocus(GameViewScreen.View, announce: false);
            if (deselecting) NavigationCursor.Announce(Loc.T("nav.cancelled"));
        }

        private static bool InventoryIdle => CanAct && _inventoryHand != null && !_inventoryHand.isLocked
            && _inventoryHand.swapInteractionType == SwapInteractionType.Default;

        private static bool CurrentItem(InventoryItemUI ui) => ui != null && ui.ItemData != null
            && ui.InventoryHandle.IsValid && World.GetInventoryDBRo().HasInventoryState(Player, ui.InventoryHandle)
            && World.GetInventoryDBRo().GetInventoryLocation(Player, ui.InventoryHandle) == ui.InventoryLocation
            && World.GetInventoryDBRo().GetItemEntityHandle(Player, ui.InventoryHandle) == ui.ItemEntityHandle;

        private static void UseConsumable(int slot, string identity)
        {
            if (!InventoryIdle || identity != ItemIdentity(Consumable(slot))) return;
            var ui = Consumable(slot);
            if (identity == "") { ScreenReader.Say(Loc.T("hud.empty_consumable", new { slot = slot + 1 })); return; }
            if (!ui.AllowClicks || !CurrentItem(ui)) return;
            UIManager.Instance.SetFocus(GameViewScreen.View, announce: false);
            // The confirmation is only for an item that can be used now; restrictions come first.
            if (CombatOnlyRefused(ui)) return;
            // Selecting the pending consumable again deselects it, as a selected binding does.
            if (ConsumablePending && _pendingSlot == slot)
            {
                ClearPendingConsumable();
                NavigationCursor.Announce(Loc.T("nav.cancelled"));
                return;
            }
            // The native item handler ignores consumables while a binding is aimed. Selecting a
            // consumable replaces the aim, as selecting another binding does.
            if (NavigationCursor.Aiming)
            {
                CursorTargeting.CancelPending();
                WorldModel.Application.EventSystemState.AddEvent(EventAbilityDeactivate.Create(simForcedDeactivation: true));
            }
            _pendingSlot = slot;
            _pendingIdentity = identity;
            NavigationCursor.Announce(Loc.T("hud.consumable_confirm", new { name = GameText.Key(ui.ItemData.NameKey) }));
        }

        internal static bool ConsumablePending => _pendingSlot >= 0 && Available
            && _pendingIdentity == ItemIdentity(Consumable(_pendingSlot));

        internal static void ClearPendingConsumable() { _pendingSlot = -1; _pendingIdentity = null; }

        /// <summary>Enter in gameplay: use the pending consumable. False when none is pending.</summary>
        internal static bool ConfirmPendingConsumable()
        {
            if (_pendingSlot < 0) return false;
            // A consumed, dropped or moved item ends the selection; Enter keeps its ordinary meaning.
            if (!ConsumablePending || NavigationCursor.Aiming) { ClearPendingConsumable(); return false; }
            var ui = Consumable(_pendingSlot);
            if (!InventoryIdle || !ui.AllowClicks || !CurrentItem(ui))
            {
                NavigationCursor.Announce(Loc.T("hud.consumable_unavailable"));
                return true;
            }
            if (CombatOnlyRefused(ui)) { ClearPendingConsumable(); return true; }
            ClearPendingConsumable();
            NavigationCursor.PrepareEquipmentActivation();
            GameButtons.Click(ui.GetGameUIButton());
            return true;
        }

        // Mirrors InventoryHandScreen's combat-only refusal: the native notification and fail
        // sound, plus speech for the floating notification text.
        private static bool CombatOnlyRefused(InventoryItemUI ui)
        {
            if (!(ui.ItemData is EquipmentData equipment)
                || LootFilterHelper.CanConsumeLootInCurrentCombatState(Player, equipment, World.GetUnitCombatDBRo())) return false;
            string key = _inventoryHand.CombatOnlyConsumableWarningNotifTextKey;
            var events = WorldModel.Application.EventSystemState;
            events.AddEvent(EventFireUnusableCombatOnlyConsumableNotification.Create(Player,
                WorldModel.Application.GetLocalizationRo().Localize(key)));
            events.AddEvent(EventPlaySound.Create(_inventoryHand.UseFailSound));
            NavigationCursor.Announce(GameText.Key(key));
            return true;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(TargetingSystem), "HandleAbilityActivateEvent")]
        private static void BindingAimed(TargetingSystem.Components comps)
        {
            try { if (comps.targeting.IsTargeting) ClearPendingConsumable(); }
            catch (Exception e) { Plugin.Log.LogError($"[equipment:aim] {e}"); }
        }

        private static bool ItemReady(int slot, bool consumable, string identity)
        {
            if (!InventoryIdle || identity == "") return false;
            var ui = consumable ? Consumable(slot) : Vestige(slot);
            return identity == ItemIdentity(ui) && CurrentItem(ui);
        }

        private static void DropItem(int slot, bool consumable, string identity)
        {
            if (!ItemReady(slot, consumable, identity)) return;
            var ui = consumable ? Consumable(slot) : Vestige(slot);
            if (NavigationCursor.Aiming) { ScreenReader.Say(Loc.T("hud.drop_aiming")); return; }
            // The native drop command validates combat, item restrictions, and vestige status effects.
            ui.GetGameUIButton().PlaySelectAudio();
            _inventoryHand.OnItemGamepadDropped?.Invoke(ui);
        }

        private static bool CanSwap(InventoryItemUI source, InventoryItemUI target) =>
            InventoryDBHelper.CanSwapInventorySlots(Player, source.InventoryLocation, source.InventoryHandle,
                target.InventoryLocation, target.InventoryHandle, World, WorldModel.Application.AssetLibrary);

        private static bool CanMoveConsumable(int slot, int direction, string identity)
        {
            int destination = slot + direction;
            if (destination < 0 || destination > 1 || NavigationCursor.Aiming || !ItemReady(slot, true, identity)) return false;
            var target = Consumable(destination);
            return ItemReady(destination, true, ItemIdentity(target)) && CanSwap(Consumable(slot), target);
        }

        private static void MoveConsumable(int slot, int direction, string identity)
        {
            if (!InventoryIdle || identity == "" || identity != ItemIdentity(Consumable(slot))) return;
            int destination = slot + direction;
            if (destination < 0 || destination > 1) return;
            var source = Consumable(slot);
            var target = Consumable(destination);
            if (!CurrentItem(source)) return;
            if (target == null || !target.InventoryHandle.IsValid || ItemIdentity(target) == "")
            {
                ScreenReader.Say(Loc.T("hud.move_empty"));
                return;
            }
            if (!CurrentItem(target)) return;
            if (NavigationCursor.Aiming) { ScreenReader.Say(Loc.T("hud.move_aiming")); return; }
            if (!CanSwap(source, target)) return;
            source.GetGameUIButton().PlaySelectAudio();
            // Same command as the native inventory hand's drag-to-slot handler.
            WorldModel.Application.WorldClient.BufferWorldCommand(new WorldCommandSwapInventorySlots(Player, source.InventoryHandle, target.InventoryHandle));
            _movingItem = source.ItemEntityHandle;
            _moveTo = destination;
            _moveDeadline = Time.unscaledTime + 3f;
        }

        private static TreeItem Row(TreeItem parent, string id, string identity, Action activate, Action<TreeItem> configure = null)
        {
            var row = parent.Children.FirstOrDefault(w => w.Id == id) as TreeItem;
            if (row != null && Identities.TryGetValue(id, out var previous) && previous == identity) return row;
            int index = row == null ? parent.Children.Count : parent.GetChildIndex(row);
            if (row != null) parent.Remove(row, destroy: true);
            row = new TreeItem(id);
            if (activate != null)
            {
                row.Enabled = new Dynamic<bool>(() => CanAct);
                row.OnActivation.Subscribe(e => { if (e.When == EventWhen.After) Guard(activate); });
                var current = row;
                row.Bind(new InputBinding
                {
                    Id = "Activate:Space", Key = Key.Space, Phase = InputPhase.Press, AllowRepeat = false, Description = "action.activate",
                    Action = e => { e.Prevent(); current.Activate(e); },
                });
            }
            configure?.Invoke(row);
            parent.Add(row, index);
            Identities[id] = identity;
            return row;
        }

        internal static void Refresh() => Guard(() =>
        {
            if (_tree == null || !Available) return;
            if (_player != Player.Handle) { Reset(); _player = Player.Handle; }
            var manager = UIManager.Instance;
            var focus = StructureChanged() ? manager.CaptureFocus(_tree) : null;
            manager.Batch(() =>
            {
                GameText.Localization = WorldModel.Application.GetLocalizationRo();
                for (int i = 0; i < 5; i++) ReadBinding(i);
                for (int i = 0; i < 7; i++) ReadItem(i, false);
                for (int i = 0; i < 2; i++) ReadItem(i, true);
                if (focus != null) manager.RestoreFocus(_tree, focus, announce: false);
            }, announce: false);
            if (_moveTo.HasValue)
            {
                int destination = _moveTo.Value;
                if (Consumable(destination)?.ItemEntityHandle == _movingItem)
                {
                    _moveTo = null;
                    if (_tree.HasFocus) manager.SetFocus("equipment:consumable:" + destination, exact: true);
                }
                else if (Time.unscaledTime > _moveDeadline) _moveTo = null;
            }
        });

        // Ordinary native value/lock updates keep every control. Focus restoration
        // is needed only when a slot or one of its detail controls is replaced.
        private static bool StructureChanged()
        {
            bool Changed(TreeItem parent, string id, string identity, IEnumerable<string> children)
            {
                var row = parent.Children.FirstOrDefault(w => w.Id == id);
                return row == null || !Identities.TryGetValue(id, out var old) || old != identity
                    || !row.Children.Select(w => w.Id).SequenceEqual(children);
            }
            for (int slot = 0; slot < 5; slot++)
            {
                string id = "equipment:binding:" + slot;
                var ui = Binding(slot);
                var children = new List<string>();
                if (BindingIdentity(slot) != "")
                    foreach (var upgrade in World.GetAbilityDBRo().GetUpgrades(Player, ui.AbilityHandle))
                        if (WorldModel.Application.AssetLibrary.TryGetData<ShinyShoe.Ares.SharedSOs.AbilityUpgradeData>(upgrade.GetAbilityUpgradeGuid(), out var unused))
                            children.Add(id + ":augment:" + children.Count);
                if (Changed(_bindings, id, BindingIdentity(slot), children)) return true;
            }
            for (int slot = 0; slot < 9; slot++)
            {
                bool consumable = slot >= 7;
                int index = consumable ? slot - 7 : slot;
                var ui = consumable ? Consumable(index) : Vestige(index);
                string id = "equipment:" + (consumable ? "consumable:" : "vestige:") + index;
                var children = !consumable && ui?.ItemData is EquipmentData equipment
                    ? equipment.GetVestigeSetDatas().Select(set => id + ":set:" + set.Guid)
                    : Enumerable.Empty<string>();
                if (Changed(consumable ? _consumables : _vestiges, id, ItemIdentity(ui), children)) return true;
            }
            return false;
        }

        internal static void Tick()
        {
            if (_moveTo.HasValue && Time.unscaledTime > _moveDeadline) _moveTo = null;
        }

        private static void ReadBinding(int slot)
        {
            string identity = BindingIdentity(slot);
            var row = Row(_bindings, "equipment:binding:" + slot, identity, () => ActivateBinding(slot, identity));
            row.SetFocusSound(() => Binding(slot)?.GetGameUIButton().PlayHoverAudio());
            if (identity == "") { row.Label = Loc.T("hud.empty_binding", new { slot = slot + 1 }); row.Description = ""; return; }
            BindingArtwork.Bind(row, () => Binding(slot)?.AbilityData,
                () => BindingArtwork.Alternate(Binding(slot)?.AbilityData, Player, World), () => Player,
                () => Binding(slot)?.AbilityHandle ?? Handle<AbilityInUse>.Invalid);
            var ui = Binding(slot);
            var app = WorldModel.Application;
            var world = World;
            var abilities = world.GetAbilityDBRo();
            var data = ui.AbilityData;
            row.Label = Loc.T("hud.binding_slot", new { slot = slot + 1, name = BindingName(ui) });
            var parts = new List<Message>();
            int will = data.GetUnadjustedCostForResource(ResourceType.ManaPoints);
            foreach (var cost in UnitResourceDBHelper.GetAbilityAdjustedResourceCosts(data, Player, world.GetUnitCombatDBRo(), abilities))
                if (cost.ResourceType == ResourceType.ManaPoints) will = cost.Amount;
            parts.Add(Message.Raw(GameText.WillCost(will)));
            parts.Add(Message.Raw(GameText.Cooldown(data.CooldownTurnCount)));
            parts.Add(Message.Raw(Loc.T("hud.cooldown_remaining", new { turns = abilities.GetAbilityCooldownTurnCount(Player, ui.AbilityHandle) })));
            using (AbilityDataLocalizationContext.GetFromPool(data, ui.AbilityHandle, Player, Player, DamagePreviewType.AbilityState,
                world, app.GetLocalizationRo(), app.AssetLibrary, out var context))
                parts.Add(Message.Raw(GameText.Format(data.DescriptionKey, context)));
            if (abilities.GetAbilityAscended(Player, ui.AbilityHandle)) parts.Add(Message.Raw(Loc.T("hud.ascended")));
            row.Description = Message.Join("\n", parts.ToArray()).Resolve();
            row.Description = GameText.BindingKeywords(row.Description.Get(), data, Player, world, app.AssetLibrary);
            var keep = new HashSet<string>();
            int index = 0;
            foreach (var upgrade in abilities.GetUpgrades(Player, ui.AbilityHandle))
            {
                if (!app.AssetLibrary.TryGetData<ShinyShoe.Ares.SharedSOs.AbilityUpgradeData>(upgrade.GetAbilityUpgradeGuid(), out var augment)) continue;
                var effect = augment.StatusEffect;
                string id = row.Id + ":augment:" + index++;
                keep.Add(id);
                var child = row.Children.FirstOrDefault(w => w.Id == id) as TreeItem ?? row.Add(new TreeItem(id));
                string augmentGuid = upgrade.GetAbilityUpgradeGuid();
                ItemBufferSources.Effect(child, () => app.AssetLibrary.TryGetData<ShinyShoe.Ares.SharedSOs.AbilityUpgradeData>(augmentGuid, out var current)
                    ? current.StatusEffect : null, () => Player,
                    () => World.GetAbilityDBRo().GetUpgrades(Player, Binding(slot).AbilityHandle).FirstOrDefault(u => u.GetAbilityUpgradeGuid() == augmentGuid)?.GetRarity(),
                    () => Binding(slot)?.AbilityData?.AssetAddressIconLarge);
                child.Label = Message.Join("\n", Message.Raw(GameText.Key(effect.NameKey)), Message.Raw(Rarity(ui.rarityVisualData, upgrade.GetRarity()))).Resolve();
                using (StatusEffectDataLocalizationContext.GetFromPool(effect, Player, Player, world, app.AssetLibrary, out var context))
                    child.Description = GameText.WithKeywords(GameText.Format(effect.DescriptionKey, context), effect.GetAdditionalHelperDatas(), context,
                        sourceKey: effect.DescriptionKey, assets: app.AssetLibrary);
                child.SetFocusSound(() => Binding(slot)?.GetGameUIButton().PlayHoverAudio());
            }
            foreach (var child in row.GetChildren()) if (!keep.Contains(child.Id)) row.Remove(child, destroy: true);
        }

        private static void ReadItem(int slot, bool consumable)
        {
            var ui = consumable ? Consumable(slot) : Vestige(slot);
            string identity = ItemIdentity(ui);
            var row = Row(consumable ? _consumables : _vestiges, "equipment:" + (consumable ? "consumable:" : "vestige:") + slot,
                identity, consumable ? (Action)(() => UseConsumable(slot, identity)) : null, item =>
                {
                    if (identity != "")
                    {
                        item.Bind(new InputBinding
                        {
                            Id = "Drop", Key = Key.Delete, Phase = InputPhase.Press, AllowRepeat = false, Description = "hud.drop",
                            When = e => item.IsFocused,
                            Available = () => !NavigationCursor.Aiming && ItemReady(slot, consumable, identity),
                            Action = e => { e.Prevent(); Guard(() => DropItem(slot, consumable, identity)); },
                        });
                    }
                    if (!consumable) return;
                    foreach (int direction in new[] { -1, 1 })
                    {
                        int movement = direction;
                        item.Bind(new InputBinding
                        {
                            Id = movement < 0 ? "MoveUp" : "MoveDown", Key = movement < 0 ? Key.UpArrow : Key.DownArrow,
                            Shift = true, Phase = InputPhase.Press, AllowRepeat = false, Description = movement < 0 ? "hud.move_up" : "hud.move_down",
                            Available = () => CanMoveConsumable(slot, movement, identity),
                            Action = e => { e.Prevent(); Guard(() => MoveConsumable(slot, movement, identity)); },
                        });
                    }
                });
            row.SetFocusSound(() => (consumable ? Consumable(slot) : Vestige(slot))?.GetGameUIButton().PlayHoverAudio());
            ItemBufferSources.Inventory(row, () => consumable ? Consumable(slot) : Vestige(slot), () => Player);
            if (identity == "") { row.Label = Loc.T(consumable ? "hud.empty_consumable" : "hud.empty_vestige", new { slot = slot + 1 }); row.Description = ""; return; }
            row.Label = Message.Join("\n", Message.Raw(Loc.T(consumable ? "hud.consumable_slot" : "hud.vestige_slot",
                new { slot = slot + 1, name = GameText.Key(ui.ItemData.NameKey) })), Message.Raw(Rarity(ui.rarityVisualData, ui.ItemData.Rarity))).Resolve();
            if (!(ui.ItemData is EquipmentData equipment)) return;
            var app = WorldModel.Application;
            var world = World;
            var parts = new List<Message>();
            var stats = new List<(ShinyShoe.Ares.SharedSOs.StatData data, int amount)>();
            foreach (var stat in equipment.GetEquipmentAttributeStatEntries())
                if (stat.IsPrimaryAttribute) stats.Add((stat.StatData, stat.Value));
            var db = world.GetEquipmentDBRo();
            if (db.GetHasEntity(ui.ItemEntityHandle))
                foreach (var stat in db.GetEquipmentDynamicStats(ui.ItemEntityHandle).GetDynamicStatsRo())
                    if (app.AssetLibrary.TryGetData<ShinyShoe.Ares.SharedSOs.StatData>(stat.StatDataGuid, out var data)) stats.Add((data, stat.StatValue));
            foreach (var group in stats.GroupBy(stat => stat.data.Guid))
                parts.Add(Message.Raw(Loc.T("swap.stat", new { amount = group.Sum(stat => stat.amount).ToString("+0;-#;0"), stat = GameText.Key(group.First().data.NameKey) })));
            using (EquipmentDataLocalizationContext.GetFromPool(Player, equipment, ui.ItemEntityHandle, DamagePreviewType.EquipmentData, world, app.AssetLibrary, out var context))
                parts.Add(Message.Raw(GameText.Format(equipment.DescriptionKey, context)));
            if (!consumable)
            {
                parts.Add(Message.Raw(ItemPresentation.ReadVestigeSets(row, Sets(equipment), Player)));
                foreach (var child in row.Children) child.SetFocusSound(() => Vestige(slot)?.GetGameUIButton().PlayHoverAudio());
            }
            row.Description = Message.Join("\n", parts.ToArray()).Resolve();
            row.Description = GameText.EquipmentKeywords(row.Description.Get(), equipment, Player, world, app.AssetLibrary);
        }

        private static IEnumerable<VestigeSetState> Sets(EquipmentData equipment)
        {
            foreach (var data in equipment.GetVestigeSetDatas())
            {
                StatEntryState.IReadonly entry = new StatEntryState(data.SetBonusStatGuid, 0, false, false);
                if (World.GetUnitCombatDBRo().TryGetStatsRo(Player, out var stats))
                    foreach (var stat in stats.GetSetBonusStatEntriesRo())
                        if (stat.StatDataGuid == data.SetBonusStatGuid && stat.StatValue > 0) entry = stat;
                yield return new VestigeSetState(data, entry);
            }
        }

        private static string Rarity(RarityVisualData visual, RarityType rarity) =>
            TextUtil.StripRichText(visual?.GetNameKey(rarity)?.GetLocalizedString()) ?? "";

        internal static string RarityName(RarityType rarity) => Rarity(Binding(0)?.rarityVisualData, rarity);

        internal static void Reset()
        {
            Identities.Clear(); _player = -1; _moveTo = null; ClearPendingConsumable();
            if (_bindings == null) return;
            foreach (var category in new[] { _bindings, _vestiges, _consumables })
            {
                category.ClearChildren(); category.SetExpanded(false, silent: true, announce: false); category.ClearDescent();
            }
        }

        private static void Guard(Action action)
        {
            try { action(); }
            catch (Exception e) { Plugin.Log.LogError($"[EquipmentHud] {e}"); }
        }

        [HarmonyPostfix, HarmonyPatch(typeof(AbilityHandScreen), "OnRegisterVisual")]
        internal static void BindingsRegistered(AbilityHandScreenVisual visual) => Guard(() => { _bindingHand = visual; ScreenLifecycle.Schedule(Refresh); });

        [HarmonyPostfix, HarmonyPatch(typeof(InventoryHandScreen), "OnRegisterVisual")]
        internal static void InventoryRegistered(InventoryHandScreenVisual visual) => Guard(() => { _inventoryHand = visual; ScreenLifecycle.Schedule(Refresh); });
    }
}
