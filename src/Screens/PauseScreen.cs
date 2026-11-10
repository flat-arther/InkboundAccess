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
    /// <summary>The native pause menu; nested screens and confirmations own their own roots.</summary>
    [HarmonyPatch]
    internal static class PauseScreen
    {
        private static PauseScreenVisual _visual;
        private static Panel _root;
        private static bool _pending;
        private static readonly Dictionary<Widget, (bool Hidden, bool Enabled)> States = new Dictionary<Widget, (bool, bool)>();

        private static bool Usable => _visual != null && _visual.IsVisible() && _visual.IsInteractable()
            && _visual.mainArea != null && _visual.mainArea.activeSelf;

        private static void Guard(Action action)
        {
            try { action(); }
            catch (Exception e) { Plugin.Log.LogError($"[PauseScreen] {e}"); }
        }

        private static void Click(GameUIButton button)
        {
            if (Usable && !_pending) _pending = GameButtons.Click(button);
        }

        private static Button Item(string id, GameUIButton native) => new Button("pause:" + id, () => Guard(() => Click(native)))
        {
            Label = new Dynamic<string>(() => GameText.Label(native)),
        }.Mirror(native);

        private static void Build(PauseScreenVisual visual)
        {
            Shutdown();
            if (UIManager.Instance == null) return;
            _visual = visual;
            _root = new Panel("pause")
            {
                Label = new Dynamic<string>(() => GameText.UI("UI_MenuBar_EscapeTitle")), Layer = 50,
                Hidden = new Dynamic<bool>(() => !Usable),
            };
            var list = _root.Add(new ListWidget("pause:menu"));
            var resume = list.Add(Item("resume", visual.xButton));
            resume.Label = new Dynamic<string>(() => GameText.UI("UI_MainMenuScreen_ResumeRunUI_Resume"));
            list.Add(Item("settings", visual.settingsButton));
            list.Add(Item("abandon", visual.abandonRunOrPartyButton));
            list.Add(Item("redeem", visual.redeemCodeButton));
            list.Add(Item("mainmenu", visual.mainMenuButton));
            list.Add(Item("quit", visual.quitGameButton));
            _root.Add(new StaticText("pause:network")
            {
                Label = new Dynamic<string>(() => GameText.Of(visual.regionLocEvent)),
                Hidden = new Dynamic<bool>(() => visual == null || visual.regionLocEvent == null
                    || !visual.regionLocEvent.gameObject.activeInHierarchy),
            });
            _root.Add(new StaticText("pause:build")
            {
                Label = new Dynamic<string>(() => GameText.Of(visual.buildLocEvent)),
            });
            SettingsControls.BindClose(_root, resume);
            UIManager.Instance.Add(_root);
        }

        internal static void Tick() => Guard(() =>
        {
            if (_root == null || _root.Destroyed) return;
            if (_visual == null) { Shutdown(); return; }
            // Queued native actions lock, cover, hide or close this screen. Once that transition
            // has occurred the guard can be released, including when Settings later uncovers it.
            if (!Usable) _pending = false;
            UIManager.Instance?.Batch(() =>
            {
                foreach (var widget in _root.Walk())
                {
                    var state = (widget.IsHidden(), widget.IsEnabled());
                    if (States.TryGetValue(widget, out var previous) && previous == state) continue;
                    States[widget] = state;
                    widget.Refresh();
                }
            });
        });

        internal static void Shutdown()
        {
            if (_root != null && !_root.Destroyed) _root.RemoveFromParent(destroy: true);
            _root = null;
            _visual = null;
            _pending = false;
            States.Clear();
        }

        [HarmonyPostfix, HarmonyPatch(typeof(ShinyShoe.PauseScreen), nameof(ShinyShoe.PauseScreen.OnRegisterVisual))]
        private static void Register(PauseScreenVisual visual) => Guard(() => Build(visual));

        [HarmonyPostfix, HarmonyPatch(typeof(PauseScreenVisual), nameof(PauseScreenVisual.Set))]
        private static void Set(PauseScreenVisual __instance) => Guard(() =>
        {
            if (__instance != _visual || _root == null) return;
            _pending = false;
            // Each new opening starts on Resume. Covering the menu with Settings preserves its history.
            foreach (var widget in _root.Walk())
            {
                widget.LastFocusedChild = null;
                widget.LastFocusedKey = null;
            }
        });

        [HarmonyPostfix, HarmonyPatch(typeof(BaseScreenVisual), "OnDestroy")]
        private static void Destroy(BaseScreenVisual __instance) => Guard(() =>
        {
            if (ReferenceEquals(__instance, _visual)) Shutdown();
        });
    }
}
