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
using Key = UnityEngine.InputSystem.Key;

namespace InkboundAccess.Screens
{
    /// <summary>Native desync status and actions, refreshed without replacing the dialog.</summary>
    [HarmonyPatch]
    internal static class DesyncDialogScreen
    {
        private static DesyncDialogScreenVisual _visual;
        private static Dialog _root;
        private static bool _pending;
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
                var button = new Button("desync:" + id, () => Guard(() => Click(visual, native)))
                {
                    Label = new Dynamic<string>(() => close ? GameText.DialogOption("Close") : GameText.Label(native)),
                }.Mirror(native);
                button.Enabled = new Dynamic<bool>(() => !_pending && native != null && native.CanBeActivated());
                buttons.Add(button);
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
            _root.OnCancel.Subscribe(e =>
            {
                if (e.When != EventWhen.Before) return;
                e.Prevent();
                Guard(Escape);
            });
            Sync();
            ScreenLifecycle.Track(visual, _root, () => { if (!Usable) _pending = false; });
            manager.Add(_root);
        }

        private static void Sync()
        {
            var manager = UIManager.Instance;
            if (_root == null || manager == null) return;
            manager.Batch(() =>
            {
                // Cancel and Close occupy mutually exclusive native modes.
                bool waiting = _visual.cancelButton.gameObject.activeSelf;
                _root.SetActionShortcuts(waiting ? Key.X : Key.None, Key.C, Key.Q, waiting ? Key.None : Key.X);
                _root.SetDefaultActionWidget(_root.GetActionButtons().Find(w => !w.IsHidden() && w.IsEnabled()));
                _root.Refresh();
            });
        }


        internal static void Shutdown()
        {
            if (_root != null && !_root.Destroyed) _root.RemoveFromParent(destroy: true);
            _root = null;
            _visual = null;
            _pending = false;

        }

        [HarmonyPostfix, HarmonyPatch(typeof(ShinyShoe.DesyncDialogScreen), "OnRegisterVisual")]
        internal static void Register(DesyncDialogScreenVisual visual) => Guard(() => Build(visual));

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
