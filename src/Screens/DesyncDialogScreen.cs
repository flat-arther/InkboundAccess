using System;
using System.Collections.Generic;
using HarmonyLib;
using InkboundAccess.Localization;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using TMPro;
using UnityEngine.Localization.Components;
using Button = InkboundAccess.UI.Widgets.Button;

namespace InkboundAccess.Screens
{
    /// <summary>Native desync status and actions, refreshed without replacing the dialog.</summary>
    [HarmonyPatch]
    internal static class DesyncDialogScreen
    {
        private static DesyncDialogScreenVisual _visual;
        private static Dialog _root;
        private static bool _pending;
        private static readonly Dictionary<Widget, (bool Hidden, bool Enabled, string Text)> States =
            new Dictionary<Widget, (bool, bool, string)>();
        private static bool Usable => _visual != null && _visual.IsVisible() && _visual.IsInteractable();

        private static void Guard(Action action)
        {
            try { action(); }
            catch (Exception e) { Plugin.Log.LogError($"[DesyncDialogScreen] {e}"); }
        }

        private static string Text(DesyncDialogScreenVisual visual)
        {
            if (visual == null) return "";
            if (visual.waitingTitleTextObject.activeSelf)
            {
                var localized = visual.waitingTitleTextObject.GetComponentInChildren<LocalizeStringEvent>(true);
                return localized != null ? GameText.Of(localized)
                    : GameText.Of(visual.waitingTitleTextObject.GetComponentInChildren<TMP_Text>(true));
            }
            return visual.errorTextLabel.gameObject.activeSelf ? GameText.Of(visual.errorTextLabel) : "";
        }

        private static void Click(DesyncDialogScreenVisual visual, GameUIButton button)
        {
            if (visual != _visual || !Usable || _pending) return;
            // Set before native dispatch: cancellation can synchronously change mode.
            _pending = true;
            if (!GameButtons.Click(button)) _pending = false;
        }

        private static void Escape()
        {
            if (!Usable || _pending) return;
            _pending = true;
            var visual = _visual;
            // Matches ApplyScreenInputInternal's Escape branch, including both callbacks.
            visual.OnContinueButtonPressed?.Invoke();
            visual.CloseCallback?.Invoke();
        }

        private static void Build(DesyncDialogScreenVisual visual)
        {
            Shutdown();
            var manager = UIManager.Instance;
            if (manager == null) return;
            _visual = visual;
            var buttons = new List<Button>();
            void Add(string id, GameUIButton native, bool close = false)
            {
                buttons.Add(new Button("desync:" + id, () => Guard(() => Click(visual, native)))
                {
                    Label = new Dynamic<string>(() => close ? GameText.DialogOption("Close") : GameText.Label(native)),
                }.Mirror(native));
            }
            Add("cancel", visual.cancelButton);
            Add("continue", visual.continueButton);
            Add("quit", visual.quitButton);
            Add("close", visual.xButton, close: true);
            var text = new StaticText("desync:text")
            {
                Label = new Dynamic<string>(() => Text(visual)),
                Hidden = new Dynamic<bool>(() => string.IsNullOrWhiteSpace(Text(visual))),
            };
            _root = Dialog.Make("desync", "", new Widget[] { text }, buttons);
            _root.Layer = SimpleDialogScreen.Layer;
            _root.Hidden = new Dynamic<bool>(() => !Usable);
            _root.Enabled = new Dynamic<bool>(() => !_pending);
            _root.OnCancel.Subscribe(e =>
            {
                if (e.When != EventWhen.Before) return;
                e.Prevent();
                Guard(Escape);
            });
            Sync();
            manager.Add(_root);
        }

        private static void Sync()
        {
            var manager = UIManager.Instance;
            if (_root == null || manager == null) return;
            var focus = manager.CaptureFocus(_root);
            manager.Batch(() =>
            {
                _root.SetDefaultActionWidget(_root.GetActionButtons().Find(w => !w.IsHidden() && w.IsEnabled()));
                bool changed = false;
                foreach (var widget in _root.Walk())
                {
                    var state = (widget.IsHidden(), widget.IsEnabled(), widget.GetLabel());
                    if (States.TryGetValue(widget, out var previous) && previous == state) continue;
                    States[widget] = state;
                    widget.Refresh();
                    changed = true;
                }
                if (changed && focus != null) manager.RestoreFocus(_root, focus, announce: false);
            });
        }

        internal static void Tick() => Guard(() =>
        {
            if (_root == null) return;
            if (_visual == null) { Shutdown(); return; }
            Sync();
        });

        internal static void Shutdown()
        {
            if (_root != null && !_root.Destroyed) _root.RemoveFromParent(destroy: true);
            _root = null;
            _visual = null;
            _pending = false;
            States.Clear();
        }

        [HarmonyPostfix, HarmonyPatch(typeof(ShinyShoe.DesyncDialogScreen), "OnRegisterVisual")]
        private static void Register(DesyncDialogScreenVisual visual) => Guard(() => Build(visual));

        [HarmonyPostfix, HarmonyPatch(typeof(DesyncDialogScreenVisual), "SetMode")]
        private static void Mode(DesyncDialogScreenVisual __instance) => Guard(() =>
        {
            if (__instance == _visual) { _pending = false; Sync(); }
        });

        [HarmonyPostfix, HarmonyPatch(typeof(BaseDialogScreenVisual), nameof(BaseDialogScreenVisual.Clear))]
        private static void Clear(BaseDialogScreenVisual __instance) => Guard(() =>
        {
            if (ReferenceEquals(__instance, _visual)) Shutdown();
        });

        [HarmonyPostfix, HarmonyPatch(typeof(BaseScreenVisual), "OnDestroy")]
        private static void Destroy(BaseScreenVisual __instance) => Guard(() =>
        {
            if (ReferenceEquals(__instance, _visual)) Shutdown();
        });
    }
}
