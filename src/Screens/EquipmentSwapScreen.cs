using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using InkboundAccess.Buffers;
using InkboundAccess.Events;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using ShinyShoe.Ares;
using ShinyShoe.EcsEventSystem;
using UnityEngine.InputSystem;
using Button = InkboundAccess.UI.Widgets.Button;
using InputBinding = InkboundAccess.Input.InputBinding;
using GameScreen = ShinyShoe.SwapScreen;
using EquipmentData = ShinyShoe.Ares.SharedSOs.EquipmentData;

namespace InkboundAccess.Screens
{
    /// <summary>Item replacement and vestige services through the native inventory hand.</summary>
    [HarmonyPatch]
    public static class EquipmentSwapScreen
    {
        private static GameScreen _screen;
        private static SwapScreenVisual _visual;
        private static InventoryHandScreenVisual _hand;
        private static DraftReadContext _context;
        private static Panel _root;
        private static Dialog _confirmation;
        private static bool _active;
        private static bool _modification;
        private static VestigeModificationType _modificationType;
        private static int _generation;
        private static string _identity;

        internal static bool BlocksWorldInput => _active && _screen != null && !_screen.IsClosing
            && _visual != null && _visual.IsVisible();

        private static bool Ready => BlocksWorldInput && DraftPresentation.CanBrowse(_visual, _visual.GetItemCardUI(), _modification)
            && _hand != null && !_hand.isLocked
            && (_modification ? _hand.swapInteractionType == SwapInteractionType.Action && _hand.actionInteractableHandle.IsValid
                : _hand.swapInteractionType == SwapInteractionType.ActivelySwapping && _visual.GetItemCardUI()?.ItemData is EquipmentData);

        private static bool Destroys => _modification
            && (_modificationType == VestigeModificationType.DestroyVestigeGainKwillingsByRarity
                || _modificationType == VestigeModificationType.DestroyVestigeGainStatsPermanently
                || _modificationType == VestigeModificationType.DestroyVestigeGainSetsPermanently
                || _modificationType == VestigeModificationType.DestroyVestigeGainDoubleSetsPermanently);

        private static InventoryItemUI[] Slots() => !_modification && _screen.SwapType == GameScreen.SwapScreenType.Consumable
            ? new[] { _hand.worldItem1, _hand.worldItem2 }
            : new[] { _hand.accessoryItem1, _hand.accessoryItem2, _hand.accessoryItem3, _hand.accessoryItem4,
                _hand.accessoryItem5, _hand.accessoryItem6, _hand.accessoryItem7 };

        private static string Identity() => _modification + ":" + _screen.SwapType + ":"
            + (_modification ? _hand.actionInteractableHandle.Handle : _visual.GetItemCardUI().ItemEntityHandle.Handle)
            + ":" + string.Join(";", Slots().Select(ui => ui == null ? "" : ui.ItemEntityHandle.Handle + ":"
                + ui.InventoryHandle.RawInt + ":" + ui.ItemData?.Guid + ":" + ui.GetSwapHighlighted()));

        private static InventoryItemUI Resolve(int slot) => _hand == null ? null : Slots()[slot];

        private static void Build()
        {
            int generation = ++_generation;
            bool vestige = _modification || _screen.SwapType == GameScreen.SwapScreenType.Vestige;
            // Modification hides both cards; retain only the native stat aggregation helper.
            var card = _modification ? _visual.leftCardUI : _visual.GetItemCardUI();
            bool first = _root == null;
            var root = _root ?? new Panel("equipmentswap") { Layer = 50 };
            string title = GameText.Of(_modification ? _visual.vestigeActionLabel
                : vestige ? _visual.vestigeSwapLabel : _visual.consumableSwapLabel);
            var current = first ? null : root.Children[0];
            bool replaceContainer = current != null && (current is Tree) != vestige;
            Container choices = current != null && !replaceContainer ? (Container)current
                : vestige ? (Container)new Tree("equipmentswap:choices") : new ListWidget("equipmentswap:choices");
            var rows = new List<Widget>();
            if (!_modification)
            {
                Widget incoming = vestige ? (Widget)new TreeItem("equipmentswap:incoming") : new StaticText("equipmentswap:incoming");
                incoming.Label = Message.Join("\n", Message.Raw(Loc.T(vestige ? "swap.incoming_vestige" : "swap.incoming_consumable")),
                    Message.Raw(GameText.Of(card.titleLabel)), Message.Raw(Rarity(card.rarityVisualData, card.ItemData.Rarity))).Resolve();
                using (EquipmentDataLocalizationContext.GetFromPool(card.OwnerEntHandle, (EquipmentData)card.ItemData,
                    card.ItemEntityHandle, DamagePreviewType.EquipmentData, _context.worldStateRo, _context.assetLibrary, out var localization))
                    incoming.Description = GameText.Prepared(card.descriptionLabel.text, localization);
                incoming.Description = GameText.EquipmentKeywords(incoming.Description.Get(), (EquipmentData)card.ItemData,
                    card.OwnerEntHandle, _context.worldStateRo, _context.assetLibrary);
                if (incoming is TreeItem treeItem)
                    incoming.Description = Message.Join("\n", Message.Raw(incoming.GetDescription()),
                        Message.Raw(ItemPresentation.ReadVestigeSets(treeItem, card))).Resolve();
                rows.Add(incoming);
                ItemBufferSources.Card(incoming, () => _visual == null ? null : _visual.GetItemCardUI());
            }
            var slots = Slots();
            for (int index = 0; index < slots.Length; index++)
            {
                var ui = slots[index];
                if (ui == null || !(ui.ItemData is EquipmentData equipment) || !ui.ItemEntityHandle.IsValid) continue;
                int slot = index;
                var entity = ui.ItemEntityHandle;
                var inventory = ui.InventoryHandle;
                var service = _hand.actionInteractableHandle;
                bool Current() => Ready && generation == _generation && Resolve(slot) is InventoryItemUI current
                    && current.ItemEntityHandle == entity && current.InventoryHandle == inventory
                    && (!_modification || _hand.actionInteractableHandle == service)
                    && current.ItemData == equipment && current.GetSwapHighlighted()
                    && current.GetGameUIButton().CanBeActivated();
                void Submit()
                {
                    if (!Current()) return;
                    DraftPresentation.PrepareForAction(_visual);
                    if (Current()) GameButtons.Click(Resolve(slot).GetGameUIButton());
                }
                Action activate = () => Guard(() =>
                {
                    if (!Current()) return;
                    if (Destroys) ConfirmDestruction(equipment, entity, Current, Submit);
                    else Submit();
                });
                Widget choice;
                if (vestige)
                {
                    var item = new TreeItem("equipmentswap:slot:" + slot);
                    item.OnActivation.Subscribe(e => { if (e.When == EventWhen.After) activate(); });
                    item.Bind(new InputBinding
                    {
                        Id = "Activate:Space", Key = Key.Space, Phase = InputPhase.Press, AllowRepeat = false, Description = "action.activate",
                        Action = e => { e.Prevent(); item.Activate(e); },
                    });
                    choice = item;
                }
                else choice = new Button("equipmentswap:slot:" + slot, activate);
                choice.Label = Message.Join("\n", Message.Raw(GameText.Key(equipment.NameKey)),
                    Message.Raw(Rarity(ui.rarityVisualData, equipment.Rarity))).Resolve();
                var player = _context.networkRo.LocalEntityHandleInWorld;
                var parts = new List<Message>();
                // Use the same primary-attribute aggregation as native cards.
                var stats = new List<(ShinyShoe.Ares.SharedSOs.StatData statData, int statValue)>();
                var dynamicStats = new List<(ShinyShoe.Ares.SharedSOs.StatData statData, int statValue)>();
                var equipmentDb = _context.worldStateRo.GetEquipmentDBRo();
                if (equipmentDb.GetHasEntity(entity))
                    foreach (var stat in equipmentDb.GetEquipmentDynamicStats(entity).GetDynamicStatsRo())
                        if (_context.assetLibrary.TryGetData<ShinyShoe.Ares.SharedSOs.StatData>(stat.StatDataGuid, out var data))
                            dynamicStats.Add((data, stat.StatValue));
                card.CombineEquipmentStats(equipment.GetEquipmentAttributeStatEntries(),
                    dynamicStats, stats);
                foreach (var stat in stats)
                    parts.Add(Message.Raw(Loc.T("swap.stat", new { amount = stat.statValue.ToString("+0;-#;0"), stat = GameText.Key(stat.statData.NameKey) })));
                using (EquipmentDataLocalizationContext.GetFromPool(player, equipment, entity, DamagePreviewType.EquipmentData,
                    _context.worldStateRo, _context.assetLibrary, out var localization))
                    parts.Add(Message.Raw(GameText.Format(equipment.DescriptionKey, localization)));
                if (choice is TreeItem itemChoice)
                    parts.Add(Message.Raw(ItemPresentation.ReadVestigeSets(itemChoice, Sets(equipment, player), player)));
                choice.Description = Message.Join("\n", parts.ToArray()).Resolve();
                choice.Description = GameText.EquipmentKeywords(choice.Description.Get(), equipment, player, _context.worldStateRo, _context.assetLibrary);
                choice.Enabled = new Dynamic<bool>(Current);
                choice.SetFocusSound(() => Resolve(slot)?.GetGameUIButton().PlayHoverAudio());
                ItemBufferSources.Inventory(choice, () => Resolve(slot), () => _context.networkRo.LocalEntityHandleInWorld);
                rows.Add(choice);
            }
            choices.DefaultIndex = _modification
                ? Math.Max(0, rows.FindIndex(w => w.IsEnabled())) : 1;
            void RefreshChoices()
            {
                var focus = replaceContainer ? root.Manager?.CaptureFocus(root) : null;
                choices.ReplaceChildren(rows, announce: false);
                if (first) root.Add(choices);
                else if (replaceContainer)
                {
                    root.RemoveChild(current, destroy: true);
                    root.Add(choices, 0);
                    if (focus != null) root.Manager.RestoreFocus(root, focus, announce: false);
                }
                root.Label = title;
                CloseConfirmation();
            }
            if (!first)
            {
                root.Manager.Batch(RefreshChoices);
                _identity = Identity();
                return;
            }
            RefreshChoices();
            root.Add(new Button("equipmentswap:cancel", () => Guard(Cancel))
            {
                Label = new Dynamic<string>(() => GameText.DialogOption("Cancel")),
                Enabled = new Dynamic<bool>(() => Ready && !_visual.requireModificationTaken),
            });
            root.Bind(new InputBinding
            {
                Id = "Cancel", Key = Key.Escape, Phase = InputPhase.Press, AllowRepeat = false, Description = "action.cancel",
                When = e => Ready && !_visual.requireModificationTaken,
                Action = e => { e.Prevent(); Guard(Cancel); },
            });
            ScreenLifecycle.Track(_visual, root);
            try { UIManager.Instance.Add(root); }
            catch { if (root.Manager != null) root.RemoveFromParent(destroy: true); throw; }
            _root = root;
            _identity = Identity();
        }

        private static void ConfirmDestruction(EquipmentData equipment, EntityHandle entity, Func<bool> current, Action submit)
        {
            if (_confirmation != null || UIManager.Instance?.ActiveRoot != _root) return;
            string name = GameText.Key(equipment.NameKey);
            string title = string.IsNullOrEmpty(name) ? Loc.T("swap.destroy_question")
                : Loc.T("swap.destroy_named_question", new { name });
            StaticText details = null;
            if (_modificationType == VestigeModificationType.DestroyVestigeGainSetsPermanently
                || _modificationType == VestigeModificationType.DestroyVestigeGainDoubleSetsPermanently)
                details = DescribeExtraction(entity);

            ShowConfirmation(title, details, current, submit);
        }

        private static void ShowConfirmation(string title, StaticText details, Func<bool> current, Action submit)
        {
            var confirm = new Button("equipmentswap:destroy:confirm", () => Guard(() =>
            {
                if (UIManager.Instance?.ActiveRoot != _confirmation || !current()) return;
                // The native request is queued. Keep focus here until the service closes
                // both roots or refreshes the choices for another modification.
                submit();
            }))
            {
                Label = GameText.DialogOption("Confirm"),
                Enabled = new Dynamic<bool>(current),
            };
            var cancel = new Button("equipmentswap:destroy:cancel", CloseConfirmation)
            {
                Label = GameText.DialogOption("Cancel"),
            };
            var content = details == null ? Array.Empty<Widget>() : new Widget[] { details };
            var confirmation = Dialog.Make("equipmentswap:destroy", title, content, new[] { confirm, cancel });
            confirmation.SetActionShortcuts(Key.C, Key.X);
            confirmation.Layer = _root.GetLayer() + 1;
            confirmation.OnCancel.Subscribe(e => { if (e.When == EventWhen.After) CloseConfirmation(); });
            _confirmation = confirmation;
            confirmation.Own(() => { if (_confirmation == confirmation) _confirmation = null; });
            try { UIManager.Instance.Add(confirmation, focusTarget: (Widget)details ?? confirm); }
            catch { confirmation.Destroy(); throw; }
        }

        private static StaticText DescribeExtraction(EntityHandle entity)
        {
            var world = _context.worldStateRo;
            var assets = _context.assetLibrary;
            var owner = _context.networkRo.LocalEntityHandleInWorld;
            if (!world.GetEquipmentDBRo().TryGetEquipmentStateRo(entity, out var item)) return null;

            int multiplier = _modificationType == VestigeModificationType.DestroyVestigeGainDoubleSetsPermanently ? 2 : 1;
            var stats = world.GetUnitCombatDBRo();
            var entries = item.GetStatEntryListState().GetStatEntriesEnumerableRo().Select(s => (s.StatDataGuid, s.StatValue))
                .Concat(item.GetEquipmentDynamicStats().GetDynamicStatsRo().Select(s => (s.StatDataGuid, s.StatValue)));
            var gains = new List<Message>();
            var buffers = new List<ReviewBuffer>();
            foreach (var group in entries.Where(s => s.StatDataGuid.IsSetBonusStat()).GroupBy(s => s.StatDataGuid))
            {
                int equipped = group.Sum(s => s.StatValue);
                if (equipped == 0 || !SetBonusHelper.TryGetSetBonusFromStat(group.Key, out var set, null, null, assets, null))
                    continue;
                // The native action removes the equipped contribution before granting permanent points.
                int remaining = stats.GetRawStat(owner, group.Key) - equipped;
                int amount = equipped * multiplier;
                string name = GameText.Key(set.NameKey);
                gains.Add(Message.Raw(Loc.T(remaining > 0 ? "swap.set_gain_total" : "swap.set_gain",
                    new { amount, name, total = remaining + amount })));
                var subject = ItemBufferSources.Live(owner, world, assets);
                subject.Set = set;
                buffers.AddRange(ItemBufferSources.Snapshot(subject));
            }
            string summary = gains.Count == 0 ? Loc.T("swap.no_set_gain") : Loc.T("swap.set_gains",
                new { sets = Message.Join("\n", gains.ToArray()) });
            var details = new StaticText("equipmentswap:destroy:details") { Label = summary };
            if (buffers.Count > 0) ItemBufferSources.AttachSnapshot(details, buffers);
            return details;
        }

        private static void CloseConfirmation()
        {
            var dialog = _confirmation;
            _confirmation = null;
            if (dialog != null && !dialog.Destroyed) dialog.RemoveFromParent(destroy: true);
        }

        private static string Rarity(RarityVisualData visual, RarityType rarity) =>
            TextUtil.StripRichText(visual.GetNameKey(rarity)?.GetLocalizedString()) ?? "";

        private static IEnumerable<VestigeSetState> Sets(EquipmentData equipment, EntityHandle player)
        {
            foreach (var data in equipment.GetVestigeSetDatas())
            {
                StatEntryState.IReadonly entry = new StatEntryState(data.SetBonusStatGuid, 0, false, false);
                if (_context.worldStateRo.GetUnitCombatDBRo().TryGetStatsRo(player, out var stats))
                    foreach (var stat in stats.GetSetBonusStatEntriesRo())
                        if (stat.StatDataGuid == data.SetBonusStatGuid && stat.StatValue > 0) entry = stat;
                yield return new VestigeSetState(data, entry);
            }
        }

        private static void Cancel()
        {
            if (Ready && !_visual.requireModificationTaken)
            {
                DraftPresentation.PrepareForAction(_visual);
                if (Ready) _visual.OnCloseScreenInput?.Invoke();
            }
        }

        internal static void Tick() => Guard(() =>
        {
            if (!_active || _screen == null || _visual == null || _screen.IsClosing)
            {
                Remove();
                return;
            }
            if (!BlocksWorldInput) CloseConfirmation();
            if (!Ready) return;
            if (UIManager.Instance != null && (_root == null || _identity != Identity())) Build();
        });

        private static void Remove()
        {
            _generation++;
            void RemoveRoots()
            {
                if (_root != null && !_root.Destroyed) _root.RemoveFromParent(destroy: true);
                CloseConfirmation();
            }
            if (_root?.Manager is UIManager manager) manager.Batch(RemoveRoots);
            else RemoveRoots();
            _root = null;
            _identity = null;
        }

        private static void Guard(Action action)
        {
            try { action(); }
            catch (Exception e) { Plugin.Log.LogError($"[EquipmentSwapScreen] {e}"); }
        }

        [HarmonyPostfix, HarmonyPatch(typeof(GameScreen), "OnRegisterVisual")]
        internal static void Register(GameScreen __instance, SwapScreenVisual visual, GameScreen.Components comps) => Guard(() =>
        {
            Remove(); _active = false; _modification = false; _screen = __instance; _visual = visual;
            _context = DraftReadContext.Capture(comps);
            GameText.Localization = comps.localizationRo;
        });

        [HarmonyPostfix, HarmonyPatch(typeof(InventoryHandScreen), "OnRegisterVisual")]
        internal static void RegisterHand(InventoryHandScreenVisual visual) => Guard(() => { _hand = visual; });

        [HarmonyPostfix, HarmonyPatch(typeof(GameScreen), "HandleEventOpenSwapScreen")]
        private static void Open(GameScreen __instance, EventOpenSwapScreen ev, GameScreen.Components comps) => Guard(() =>
        {
            if (__instance != _screen || comps.networkRo.LocalEntityHandleInWorld != ev.PlayerEntityHandle) return;
            _generation++;
            _identity = null;
            CloseConfirmation();
            _modification = false;
            _context = DraftReadContext.Capture(comps);
            _active = ev.EquipmentData != null && (__instance.SwapType == GameScreen.SwapScreenType.Vestige
                || __instance.SwapType == GameScreen.SwapScreenType.Consumable);
        });

        [HarmonyPostfix, HarmonyPatch(typeof(GameScreen), "HandleEventOnVestigeModificationStarted")]
        private static void Modify(GameScreen __instance, EventOnVestigeModificationStarted ev, GameScreen.Components comps) => Guard(() =>
        {
            if (__instance != _screen || comps.networkRo.LocalEntityHandleInWorld != ev.WorldStateChange.EntityHandle) return;
            _generation++;
            _identity = null;
            CloseConfirmation();
            _context = DraftReadContext.Capture(comps);
            _modification = true;
            _modificationType = ev.WorldStateChange.VestigeModificationType;
            _active = true;
        });

        [HarmonyPostfix, HarmonyPatch(typeof(GameScreen), "HandleEventCloseSwapScreen")]
        private static void Close(GameScreen __instance, EventCloseSwapScreen ev, GameScreen.Components comps) => Guard(() =>
        {
            if (__instance != _screen || comps.networkRo.LocalEntityHandleInWorld != ev.PlayerEntityHandle) return;
            _active = false; Remove();
        });

        [HarmonyPostfix, HarmonyPatch(typeof(SwapScreenVisual), nameof(SwapScreenVisual.OnDestroyInternal))]
        private static void Destroy(SwapScreenVisual __instance) => Guard(() =>
        {
            if (__instance != _visual) return;
            _active = false; Remove(); _screen = null; _visual = null; _context = null; _hand = null;
        });
    }
}
