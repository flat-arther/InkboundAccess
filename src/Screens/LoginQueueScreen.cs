using System;
using System.Collections.Generic;
using HarmonyLib;
using InkboundAccess.Localization;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using Button = InkboundAccess.UI.Widgets.Button;

namespace InkboundAccess.Screens
{
    /// <summary>Native queue status and Leave Queue, independent of decorative video playback.</summary>
    [HarmonyPatch]
    internal static class LoginQueueScreen
    {
        private static LoginQueueScreenVisual _visual;
        private static Dialog _root;
        private static bool _pending;
        private static readonly Dictionary<Widget, (bool Hidden, bool Enabled, string Text)> States =
            new Dictionary<Widget, (bool, bool, string)>();
        private static bool Usable => _visual != null && _visual.IsVisible() && _visual.IsInteractable();

        private static void Guard(Action action)
        {
            try { action(); }
            catch (Exception e) { Plugin.Log.LogError($"[LoginQueueScreen] {e}"); }
        }

        private static string Status(LoginQueueScreenVisual visual) => visual == null ? "" :
            Message.Join("\n", Message.Raw(GameText.Of(visual.positionHeaderLocEvent)),
                Message.Raw(visual.positionNumericLocEvent.gameObject.activeSelf
                    ? GameText.Of(visual.positionNumericLocEvent) : "")).Resolve();

        private static void Leave(LoginQueueScreenVisual visual)
        {
            if (visual != _visual || !Usable || _pending) return;
            _pending = true;
            if (!GameButtons.Click(visual.GetLeaveQueueButton())) _pending = false;
        }

        private static void Build(LoginQueueScreenVisual visual)
        {
            Shutdown();
            var manager = UIManager.Instance;
            if (manager == null || visual.OnLeaveQueuePressed == null) return;
            _visual = visual;
            var status = new StaticText("login-queue:status")
            {
                Label = new Dynamic<string>(() => Status(visual)),
            };
            var native = visual.GetLeaveQueueButton();
            var leave = new Button("login-queue:leave", () => Guard(() => Leave(visual)))
            {
                Label = new Dynamic<string>(() => GameText.Label(native)),
            }.Mirror(native);
            // Keep status review available while the native leave request completes.
            leave.Enabled = new Dynamic<bool>(() => !_pending && native != null && native.CanBeActivated());
            _root = Dialog.Make("login-queue", "", new Widget[] { status }, new[] { leave });
            _root.Layer = 60;
            _root.Hidden = new Dynamic<bool>(() => !Usable);
            _root.Unbind("Cancel"); // The native queue has no Escape action.
            Sync();
            manager.Add(_root, focusTarget: status);
        }

        private static void Sync()
        {
            var manager = UIManager.Instance;
            if (_root == null || manager == null) return;
            var focus = manager.CaptureFocus(_root);
            manager.Batch(() =>
            {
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

        [HarmonyPostfix, HarmonyPatch(typeof(ShinyShoe.LoginQueueScreen), "OnRegisterVisual")]
        private static void Register(LoginQueueScreenVisual visual) => Guard(() => Build(visual));

        [HarmonyPostfix, HarmonyPatch(typeof(ShinyShoe.LoginQueueScreen), "OnUnRegisterVisual")]
        private static void Unregister() => Guard(Shutdown);

        [HarmonyPostfix, HarmonyPatch(typeof(BaseScreenVisual), "OnDestroy")]
        private static void Destroy(BaseScreenVisual __instance) => Guard(() =>
        {
            if (ReferenceEquals(__instance, _visual)) Shutdown();
        });
    }
}
