using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using InkboundAccess.Localization;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using ShinyShoe.Ares;
using Button = InkboundAccess.UI.Widgets.Button;
using NativeScreen = ShinyShoe.CosmeticsScreen;

namespace InkboundAccess.Screens
{
    [HarmonyPatch]
    internal static class CosmeticsScreen
    {
        private static NativeScreen _screen;
        private static CosmeticsScreenVisual _visual;
        private static Panel _root;
        private static Tree _tree;
        private static TreeItem _appearance, _emotes;
        private static readonly Dictionary<CosmeticSlotType, Dropdown> Slots = new Dictionary<CosmeticSlotType, Dropdown>();
        private static bool _mounted, _pending, _requestOpen, _linkEmotes;

        internal static bool BlocksWorldInput => _screen != null && _screen.IsOpen() && _visual != null && _visual.IsVisible();
        private static bool Ready => BlocksWorldInput && _visual.IsInteractable() && !_visual.isLocked && !_pending;
        private static bool CanAct => Ready && UIManager.Instance?.ActiveRoot == _root;
        private static void Guard(Action action)
        {
            try { action(); }
            catch (Exception error) { Plugin.Log.LogError($"[CosmeticsScreen] {error}"); }
        }

        // The emotes link waits until the wheel has closed and the native menu bar accepts input again.
        // Closing a menu screen locks the menu bar for a few ticks; its unlock schedules the retry.
        internal static void RequestEmotes() { _requestOpen = _linkEmotes = true; ScreenLifecycle.Schedule(Tick); }
        internal static void CancelRequest() => _requestOpen = _linkEmotes = false;
        internal static void MenuChanged() { if (_requestOpen) ScreenLifecycle.Schedule(Tick); }
        private static string SlotName(CosmeticSlotType slot) => TextUtil.StripRichText(
            _visual.cosmeticSlotTypeVisualData.GetCosmeticSlotTypeLocString(slot, useFullEmoteName: true).GetLocalizedString());
        private static string Current(CosmeticSlotType slot) => _visual.cosmeticWrappers.FirstOrDefault(w => w.CosmeticSlot == slot)?.CosmeticData.Guid ?? "none";
        private static CosmeticsScreenVisual.CosmeticDefinition Definition(CosmeticSlotType slot) => _visual == null ? null
            : _visual.cosmeticDefinitions.FirstOrDefault(d => d.SlotType == slot);
        private static IEnumerable<PlayerCosmeticWrapper> Choices(CosmeticSlotType slot) => ValidChoices(_visual.cosmeticWrappers, slot, _visual.classType);
        private static IEnumerable<PlayerCosmeticWrapper> ValidChoices(IEnumerable<PlayerCosmeticWrapper> cosmetics, CosmeticSlotType slot, CharacterClassType aspect) => cosmetics.Where(w =>
            w.CosmeticData.CosmeticSlotType == (CosmeticSlotTypeHelper.IsEmoteSlot(slot) ? CosmeticSlotType.Emote1 : slot)
            && (w.CosmeticData.CharacterClassFilter.Count == 0 || w.CosmeticData.CharacterClassFilter.Any(c => c == aspect)));

        private static void SelectSlot(CosmeticSlotType slot)
        {
            if (!CanAct || _visual.lastCosmeticSlotType == slot) return;
            var definition = Definition(slot);
            if (definition == null || !definition.Item.GetGameUIButton().CanBeActivated()) return;
            definition.Item.GetGameUIButton().PlaySelectAudio();
            definition.Item.OnSelfSelected?.Invoke(definition.Item);
        }

        private static void Assign(CosmeticSlotType slot, string guid)
        {
            if (!CanAct) return;
            SelectSlot(slot);
            if (_visual.lastCosmeticSlotType != slot) return;
            var native = guid == "none" ? _visual.selectItems.FirstOrDefault()
                : _visual.selectItems.FirstOrDefault(item => item.ItemData is ShinyShoe.Ares.SharedSOs.CosmeticData data && data.Guid == guid);
            if (native == null || !native.GetGameUIButton().CanBeActivated()
                || (guid == "none" && CosmeticSlotTypeHelper.DoesRequireDefaultAttached(slot))) return;
            native.GetGameUIButton().PlaySelectAudio();
            native.OnSelfSelected?.Invoke(native);
            SyncSelections();
        }

        private static void Build()
        {
            _root = new Panel("cosmetics")
            {
                Layer = 65, TrapInput = true, Label = new Dynamic<string>(() => GameText.UI("UI_MenuBar_CosmeticsTitle")),
                Hidden = new Dynamic<bool>(() => !BlocksWorldInput),
            };
            _tree = _root.Add(new Tree("cosmetics:slots") { Label = new Dynamic<string>(() => Loc.T("cosmetics.slots")) });
            _appearance = _tree.Add(new TreeItem("cosmetics:appearance") { Label = new Dynamic<string>(() => Loc.T("cosmetics.appearance")) });
            _emotes = _tree.Add(new TreeItem("cosmetics:emotes") { Label = new Dynamic<string>(() => GameText.UI("UI_MenuBar_EmoteTitle")) });
            _root.Add(new Button("cosmetics:confirm", () => Guard(() =>
            {
                if (CanAct && GameButtons.Click(_visual.confirmButton)) _pending = true;
            })) { Label = new Dynamic<string>(() => { string label = GameText.Label(_visual.confirmButton); return label.Length > 0 ? label : GameText.DialogOption("Confirm"); }),
                Enabled = new Dynamic<bool>(() => Ready && _visual.confirmButton.CanBeActivated()) });
            SettingsControls.BindClose(_root, () => Guard(() =>
            {
                // Native x-button computes dirty state and supplies Save/Discard/Cancel.
                if (CanAct) GameButtons.Click(_visual.xButton);
            }));
        }

        private static void ReconcileSlots()
        {
            var manager = _root.Manager ?? UIManager.Instance;
            var focus = manager?.CaptureFocus(_tree);
            var keep = new HashSet<CosmeticSlotType>();
            foreach (var definition in _visual.cosmeticDefinitions)
            {
                var slot = definition.SlotType;
                keep.Add(slot);
                if (!Slots.TryGetValue(slot, out var dropdown))
                {
                    dropdown = new Dropdown("cosmetics:slot:" + slot)
                    {
                        Label = new Dynamic<string>(() => SlotName(slot)),
                        Enabled = new Dynamic<bool>(() => Ready),
                        Description = new Dynamic<string>(() =>
                        {
                            var current = _visual?.cosmeticWrappers.FirstOrDefault(w => w.CosmeticSlot == slot);
                            return current == null ? "" : GameText.Key(current.CosmeticData.DescriptionKey);
                        }),
                    };
                    dropdown.OnOpened.Subscribe(e => { if (e.When == EventWhen.Before) Guard(() => SelectSlot(slot)); });
                    dropdown.OnValueChange.Subscribe(e =>
                    {
                        if (e.When != EventWhen.Before) return;
                        string guid = (string)e.Value;
                        if (!CanAct || (guid == "none" ? slot.DoesRequireDefaultAttached() : !Choices(slot).Any(w => w.CosmeticData.Guid == guid))) e.Prevent();
                    });
                    dropdown.ValueSetter = value => Guard(() => Assign(slot, (string)value));
                    dropdown.OnOptionFocus.Subscribe(e => Guard(() =>
                    {
                        if (e.When != EventWhen.Before || _visual == null) return;
                        if (e.Direction == FocusDirection.Leave) { _visual.OnItemUnhovered?.Invoke(); return; }
                        if (!CanAct) return;
                        var item = _visual.selectItems.FirstOrDefault(ui => ui.ItemData is ShinyShoe.Ares.SharedSOs.CosmeticData data && data.Guid == e.OptionId);
                        if (item != null) _visual.ItemHovered(item);
                    }));
                    dropdown.SetFocusSound(() => { var native = Definition(slot)?.Item.GetGameUIButton(); if (native != null) native.PlayHoverAudio(); });
                    (slot.IsEmoteSlot() ? _emotes : _appearance).Add(dropdown);
                    Slots[slot] = dropdown;
                    CosmeticArtwork.Bind(dropdown,
                        () => _visual?.cosmeticWrappers.FirstOrDefault(w => w.CosmeticSlot == slot)?.CosmeticData,
                        () => slot.IsEmoteSlot() ? "normal" : "large");
                }
                var options = new List<DropdownOption>();
                if (!slot.DoesRequireDefaultAttached()) options.Add(new DropdownOption { Id = "none", Value = "none",
                    Label = new Dynamic<string>(() => Loc.T("cosmetics.none")) });
                foreach (var wrapper in Choices(slot))
                {
                    string guid = wrapper.CosmeticData.Guid;
                    var data = wrapper.CosmeticData;
                    options.Add(new DropdownOption
                    {
                        Id = guid, Value = guid, Label = new Dynamic<string>(() => GameText.Key(data.NameKey)),
                        Description = new Dynamic<string>(() =>
                        {
                            var current = _visual?.cosmeticWrappers.FirstOrDefault(w => w.CosmeticData.Guid == guid);
                            string assignment = current?.IsAttached == true ? Loc.T("cosmetics.assigned", new { slot = SlotName(current.CosmeticSlot) }) : "";
                            return Message.Join("\n", Message.Raw(GameText.Key(data.DescriptionKey)), Message.Raw(assignment)).Resolve();
                        }),
                    });
                }
                if (!dropdown.Options.Select(o => o.Id).SequenceEqual(options.Select(o => o.Id)))
                {
                    dropdown.SetOptions(options);
                    for (int index = 0; index < options.Count; index++)
                    {
                        string id = options[index].Id;
                        CosmeticArtwork.Bind(dropdown.List.Children[index],
                            () => _visual?.cosmeticWrappers.FirstOrDefault(w => w.CosmeticData.Guid == id)?.CosmeticData,
                            () => "normal");
                    }
                }
            }
            foreach (var slot in Slots.Keys.Where(s => !keep.Contains(s)).ToArray())
            { Slots[slot].RemoveFromParent(destroy: true); Slots.Remove(slot); }
            SyncSelections();
            if (focus != null) manager.RestoreFocus(_tree, focus, announce: false);
        }

        private static void SyncSelections()
        {
            foreach (var pair in Slots)
            {
                string current = Current(pair.Key);
                if (pair.Value.SelectedId != current)
                {
                    pair.Value.SetValue(current, silent: true);
                    pair.Value.Refresh();
                }
            }
        }

        internal static void Tick() => Guard(() =>
        {
            if (_requestOpen)
            {
                if (!HudMenu.CosmeticsAvailable) CancelRequest();
                // One attempt once the wheel is gone and the menu is ready; never left pending afterwards.
                else if (!EmoteScreen.BlocksWorldInput && HudMenu.CanOpenCosmetics)
                {
                    _requestOpen = false;
                    if (!HudMenu.OpenCosmetics()) _linkEmotes = false;
                }
            }
            if (_root == null) return;
            if (_mounted) SyncSelections();
            if (_visual == null || _screen == null || !_screen.IsOpen()) { Remove(); return; }
            if (!_mounted && Ready)
            {
                var category = _linkEmotes ? _emotes : _appearance;
                category.Expand(silent: true, skipAnnouncement: true);
                var target = category.Children.FirstOrDefault() ?? category;
                _mounted = true; _linkEmotes = false;
                ScreenLifecycle.Track(_visual, _root);
                UIManager.Instance.Add(_root, focusTarget: target);
                ScreenOpening.Mark(ScreenName.Cosmetics, "accessible focus");
            }

        });

        private static void Remove()
        {
            if (_root != null && !_root.Destroyed) _root.RemoveFromParent(destroy: true);
            _root = null; _tree = null; _appearance = _emotes = null;
            Slots.Clear(); _mounted = _pending = false;
        }
        internal static void Shutdown() { Remove(); _screen = null; _visual = null; _requestOpen = _linkEmotes = false; }

        [HarmonyPostfix, HarmonyPatch(typeof(NativeScreen), "OnRegisterVisual")]
        internal static void Register(NativeScreen __instance, CosmeticsScreenVisual visual, NativeScreen.Components comps) => Guard(() =>
        {
            if (_visual != visual) Remove();
            _screen = __instance; _visual = visual; GameText.Localization = comps.localizationRo;
        });
        [HarmonyPostfix, HarmonyPatch(typeof(CosmeticsScreenVisual), nameof(CosmeticsScreenVisual.Set))]
        private static void Set(CosmeticsScreenVisual __instance) => Guard(() =>
        {
            if (__instance != _visual) return;
            _pending = false;
            if (_root == null) Build();
            (_root.Manager ?? UIManager.Instance).Batch(ReconcileSlots, announce: false);
            if (!_mounted) ScreenOpening.Mark(ScreenName.Cosmetics, "native data and slots ready");
        });
        [HarmonyPostfix, HarmonyPatch(typeof(BaseScreenVisual), "OnDestroy")]
        private static void Destroy(BaseScreenVisual __instance) => Guard(() => { if (ReferenceEquals(__instance, _visual)) { Remove(); _visual = null; _screen = null; } });
    }
}
