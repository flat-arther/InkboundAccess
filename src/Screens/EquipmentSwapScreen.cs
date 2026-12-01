using InkboundAccess.Buffers;
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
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

        // These services consume the vestige as soon as it is chosen, without a confirmation.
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
            var root = new Panel("equipmentswap")
            {
                Layer = 50,
                // Part of the label, so it is read every time even when descriptions are off.
                Label = Message.Join("\n", Message.Raw(GameText.Of(_modification ? _visual.vestigeActionLabel
                    : vestige ? _visual.vestigeSwapLabel : _visual.consumableSwapLabel)),
                    Destroys ? Message.Raw(Loc.T("swap.destroys_immediately")) : null).Resolve(),
            };
            Container choices = vestige ? (Container)new Tree("equipmentswap:choices") : new ListWidget("equipmentswap:choices");
            root.Add(choices);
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
                        Message.Raw(UpgradeDraftScreen.ReadVestigeSets(treeItem, card, _context))).Resolve();
                choices.Add(incoming);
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
                Action activate = () => Guard(() =>
                {
                    if (!Current()) return;
                    DraftPresentation.PrepareForAction(_visual);
                    if (Current()) GameButtons.Click(Resolve(slot).GetGameUIButton());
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
                    parts.Add(Message.Raw(UpgradeDraftScreen.ReadVestigeSets(itemChoice, Sets(equipment, player), player, _context)));
                choice.Description = Message.Join("\n", parts.ToArray()).Resolve();
                choice.Description = GameText.EquipmentKeywords(choice.Description.Get(), equipment, player, _context.worldStateRo, _context.assetLibrary);
                choice.Enabled = new Dynamic<bool>(Current);
                choice.SetFocusSound(() => Resolve(slot)?.GetGameUIButton().PlayHoverAudio());
                ItemBufferSources.Inventory(choice, () => Resolve(slot), () => _context.networkRo.LocalEntityHandleInWorld);
                choices.Add(choice);
            }
            choices.DefaultIndex = _modification
                ? Math.Max(0, choices.GetChildren().FindIndex(w => w.IsEnabled())) : 1;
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
            if (_root != null)
            {
                // Inventory updates can precede the native close event. Refresh the choices
                // silently in place instead of reopening the entire replacement panel.
                var children = choices.GetChildren();
                choices.ClearChildren(destroy: false);
                var current = _root.Children[0];
                if (current.GetType() == choices.GetType()) current.ReplaceChildren(children, announce: false);
                else
                {
                    choices.AddChildren(children);
                    root.RemoveChild(choices);
                    var manager = _root.Manager;
                    var focus = manager.CaptureFocus(_root);
                    manager.Batch(() =>
                    {
                        _root.RemoveChild(current, destroy: true);
                        _root.Add(choices, 0);
                        manager.RestoreFocus(_root, focus, announce: false);
                    }, announce: false);
                }
                _root.Label = root.Label;
                root.Destroy();
                _identity = Identity();
                return;
            }
            ScreenLifecycle.Track(_visual, root);
            try { UIManager.Instance.Add(root); }
            catch { if (root.Manager != null) root.RemoveFromParent(destroy: true); throw; }
            _root = root;
            _identity = Identity();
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
            if (!Ready) return;
            if (UIManager.Instance != null && (_root == null || _identity != Identity())) Build();
        });

        private static void Remove()
        {
            _generation++;
            if (_root != null && !_root.Destroyed) _root.RemoveFromParent(destroy: true);
            _root = null;
            _identity = null;
        }

        private static void Guard(Action action)
        {
            try { action(); }
            catch (Exception e) { Plugin.Log.LogError($"[EquipmentSwapScreen] {e}"); }
        }

        [HarmonyPostfix, HarmonyPatch(typeof(GameScreen), "OnRegisterVisual")]
        private static void Register(GameScreen __instance, SwapScreenVisual visual, GameScreen.Components comps) => Guard(() =>
        {
            Remove(); _active = false; _modification = false; _screen = __instance; _visual = visual;
            _context = DraftReadContext.Capture(comps);
            GameText.Localization = comps.localizationRo;
        });

        [HarmonyPostfix, HarmonyPatch(typeof(InventoryHandScreen), "OnRegisterVisual")]
        private static void RegisterHand(InventoryHandScreenVisual visual) => Guard(() => { _hand = visual; });

        [HarmonyPostfix, HarmonyPatch(typeof(GameScreen), "HandleEventOpenSwapScreen")]
        private static void Open(GameScreen __instance, EventOpenSwapScreen ev, GameScreen.Components comps) => Guard(() =>
        {
            if (__instance != _screen || comps.networkRo.LocalEntityHandleInWorld != ev.PlayerEntityHandle) return;
            _generation++;
            _identity = null;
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
