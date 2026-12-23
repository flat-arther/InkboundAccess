using System;
using System.Collections.Generic;
using HarmonyLib;
using InkboundAccess.Localization;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using Button = InkboundAccess.UI.Widgets.Button;
using Key = UnityEngine.InputSystem.Key;

namespace InkboundAccess.Screens
{
    /// <summary>Native queue status and Leave Queue, independent of decorative video playback.</summary>
    [HarmonyPatch]
    internal static class LoginQueueScreen
    {
        private static LoginQueueScreenVisual _visual;
        private static Dialog _root;
        private static bool _pending;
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
            _root.SetActionShortcuts(Key.L);
            _root.Layer = 60;
            _root.Hidden = new Dynamic<bool>(() => !Usable);
            _root.Unbind("Cancel"); // The native queue has no Escape action.
            Sync();
            ScreenLifecycle.Track(visual, _root, () => { if (!Usable) _pending = false; });
            manager.Add(_root, focusTarget: status);
        }

        private static void Sync() => _root?.Refresh();


        internal static void Shutdown()
        {
            if (_root != null && !_root.Destroyed) _root.RemoveFromParent(destroy: true);
            _root = null;
            _visual = null;
            _pending = false;

        }

        [HarmonyPostfix, HarmonyPatch(typeof(ShinyShoe.LoginQueueScreen), "OnRegisterVisual")]
        internal static void Register(LoginQueueScreenVisual visual) => Guard(() => Build(visual));

        [HarmonyPostfix, HarmonyPatch(typeof(ShinyShoe.LoginQueueScreen), "OnUnRegisterVisual")]
        private static void Unregister() => Guard(Shutdown);

        [HarmonyPostfix, HarmonyPatch(typeof(BaseScreenVisual), "OnDestroy")]
        private static void Destroy(BaseScreenVisual __instance) => Guard(() =>
        {
            if (ReferenceEquals(__instance, _visual)) Shutdown();
        });
    }
}
