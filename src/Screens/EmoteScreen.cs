using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using ShinyShoe.Ares;
using ShinyShoe.SharedDataLoader;
using UnityEngine.InputSystem;
using Button = InkboundAccess.UI.Widgets.Button;
using InputBinding = InkboundAccess.Input.InputBinding;
using Data = ShinyShoe.Ares.SharedSOs;

namespace InkboundAccess.Screens
{
    [HarmonyPatch]
    internal static class EmoteScreen
    {
        private static EmotePlayScreenVisual _visual;
        private static ListWidget _root;
        private static bool _populated, _closing, _mounted;
        private static readonly Dictionary<CosmeticSlotType, string> Assigned = new Dictionary<CosmeticSlotType, string>();
        private static AssetLibrary _library;
        internal static bool BlocksWorldInput => _populated && _visual != null && _visual.IsVisible();
        private static bool Ready => _visual != null && _visual.IsVisible() && _visual.IsInteractable()
            && !_visual.isLocked && !_closing;
        private static void Guard(Action action)
        {
            try { action(); }
            catch (Exception error) { Plugin.Log.LogError($"[EmoteScreen] {error}"); }
        }

        internal static string SlotName(CosmeticSlotType slot)
        {
            return GameText.CosmeticSlot(slot);
        }

        private static GameUIButton Native(CosmeticSlotType slot)
        {
            if (_visual == null) return null;
            int index = _visual.SlotTypeIndexMap.IndexOf(slot);
            return index >= 0 && index < _visual.buttons.Count ? _visual.buttons[index].button : null;
        }

        private static void Close()
        {
            if (!Ready || UIManager.Instance?.ActiveRoot != _root) return;
            _closing = true;
            _visual.OnCloseScreen?.Invoke();
        }

        private static void Build()
        {
            _root = new ListWidget("emotes")
            {
                Layer = 60, TrapInput = true, Label = new Dynamic<string>(() => GameText.UI("UI_MenuBar_EmoteTitle")),
                Hidden = new Dynamic<bool>(() => _visual == null || !_visual.IsVisible()),
            };
            _root.Bind(new InputBinding { Id = "Close", Key = Key.Escape, Phase = InputPhase.Press, AllowRepeat = false,
                Description = "emotes.close", Action = e => { e.Prevent(); Guard(Close); } });
            ScreenLifecycle.Track(_visual, _root);
            _root.BindGameAction("OpenEmotes", e => { e.Prevent(); Guard(Close); }, "emotes.close");
            _root.Add(new Button("emotes:manage", () => Guard(() =>
            {
                if (!Ready || !HudMenu.CosmeticsAvailable || UIManager.Instance?.ActiveRoot != _root) return;
                CosmeticsScreen.RequestEmotes();
                Close();
            })) { Label = new Dynamic<string>(() => Loc.T("emotes.manage")),
                Enabled = new Dynamic<bool>(() => Ready && HudMenu.CosmeticsAvailable) });
        }

        private static void Reconcile()
        {
            var manager = _root.Manager ?? UIManager.Instance;
            var focus = manager?.CaptureFocus(_root);
            var keep = new HashSet<string> { "emotes:manage" };
            int position = 0;
            foreach (var slot in _visual.SlotTypeIndexMap)
            {
                if (!Assigned.TryGetValue(slot, out var guid) || !_library.TryGetData<Data.CosmeticData>(guid, out var data)) continue;
                string id = "emotes:slot:" + slot + ":" + guid;
                keep.Add(id);
                var row = _root.Children.FirstOrDefault(w => w.Id == id);
                if (row == null)
                {
                    var selectedSlot = slot;
                    row = new Button(id, () => Guard(() =>
                    {
                        if (!Ready || UIManager.Instance?.ActiveRoot != _root || !Assigned.TryGetValue(selectedSlot, out var current)
                            || current != guid || Native(selectedSlot)?.CanBeActivated() != true) return;
                        Native(selectedSlot).PlaySelectAudio();
                        _closing = true;
                        _visual.OnEmoteButtonSelected?.Invoke(selectedSlot);
                    }))
                    {
                        Label = new Dynamic<string>(() => Loc.T("emotes.entry", new { name = GameText.Key(data.NameKey), slot = SlotName(selectedSlot) })),
                        Description = new Dynamic<string>(() => GameText.Key(data.DescriptionKey)),
                        Enabled = new Dynamic<bool>(() => Ready && Native(selectedSlot)?.CanBeActivated() == true),
                    };
                    CosmeticArtwork.Bind(row, () => Assigned.TryGetValue(selectedSlot, out var current)
                        && current == guid && _library != null && _library.TryGetData<Data.CosmeticData>(current, out var selected)
                        ? selected : null, () => "large");
                    row.SetFocusSound(() => { if (Native(selectedSlot) != null) Native(selectedSlot).PlayHoverAudio(); });
                    row.OnFocus.Subscribe(e => Guard(() =>
                    {
                        if (_visual == null || e.When != EventWhen.Before) return;
                        int index = _visual.SlotTypeIndexMap.IndexOf(selectedSlot);
                        if (e.Direction == FocusDirection.Enter && Ready && index >= 0)
                            _visual.SetSelectedEntry(_visual.buttons[index]);
                        else if (e.Direction == FocusDirection.Leave) _visual.SetSelectedEntry(null);
                    }));
                    _root.Add(row, position);
                }
                if (row.IndexInParent != position) _root.ReorderChild(row, position);
                position++;
            }
            foreach (var row in _root.GetChildren()) if (!keep.Contains(row.Id)) _root.Remove(row, destroy: true);
            if (focus != null) manager.RestoreFocus(_root, focus, announce: false);
        }

        internal static void Tick() => Guard(() =>
        {
            if (!_populated || _root == null) return;
            if (_visual == null || !_visual.IsVisible()) { Remove(); return; }
            if (!_mounted && Ready)
            {
                _mounted = true;
                UIManager.Instance.Add(_root, focusTarget: _root.GetDefaultChild());
            }

        });

        private static void Remove()
        {
            if (_root != null && !_root.Destroyed) _root.RemoveFromParent(destroy: true);
            _root = null; _populated = _mounted = _closing = false;
            Assigned.Clear();
            CosmeticsScreen.MenuChanged();
        }
        internal static void Shutdown() { Remove(); _visual = null; _library = null; }

        [HarmonyPostfix, HarmonyPatch(typeof(EmotePlayScreenVisual), nameof(EmotePlayScreenVisual.Set))]
        private static void Set(EmotePlayScreenVisual __instance, CharacterClassType characterClassType,
            IReadOnlyList<CosmeticState> cosmeticStates, AssetLibrary assetLibrary) => Guard(() =>
        {
            if (_visual != __instance) Remove();
            _visual = __instance; _library = assetLibrary; _closing = false;
            Assigned.Clear();
            foreach (var cosmetic in cosmeticStates)
            {
                var slot = cosmetic.GetAttachedSlot(characterClassType);
                if (slot.IsEmoteSlot()) Assigned[slot] = cosmetic.GetCosmeticGuid();
            }
            if (_root == null)
            {
                // A fresh opening supersedes an unfinished Manage request.
                CosmeticsScreen.CancelRequest();
                Build();
            }
            var manager = _root.Manager ?? UIManager.Instance;
            manager.Batch(Reconcile, announce: false);
            _populated = true;
        });
        [HarmonyPostfix, HarmonyPatch(typeof(EmotePlayScreenVisual), nameof(EmotePlayScreenVisual.Clear))]
        private static void Clear(EmotePlayScreenVisual __instance) => Guard(() =>
        {
            // Clear starts native closure; the wheel still owns input until it becomes hidden.
            // Returning to Game View here lets a quick reopen toggle the still-open wheel shut.
            if (__instance == _visual) _closing = true;
        });
        [HarmonyPostfix, HarmonyPatch(typeof(BaseScreenVisual), "OnDestroy")]
        private static void Destroy(BaseScreenVisual __instance) => Guard(() => { if (ReferenceEquals(__instance, _visual)) Shutdown(); });
    }
}
