using System;
using System.Collections.Generic;
using HarmonyLib;
using InkboundAccess.Exploration;
using InkboundAccess.Localization;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using ShinyShoe.Ares;
using UnityEngine.Localization;
using Button = InkboundAccess.UI.Widgets.Button;

namespace InkboundAccess.Screens
{
    /// <summary>The native pause menu; nested screens and confirmations own their own roots.</summary>
    [HarmonyPatch]
    internal static class PauseScreen
    {
        private static PauseScreenVisual _visual;
        private static Panel _root;
        private static Button _abandon;
        private static bool _pending;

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

        private static Button Item(string id, GameUIButton native, Action activate = null) =>
            new Button("pause:" + id, () => Guard(activate ?? (() => Click(native))))
        {
            Label = new Dynamic<string>(() => GameText.Label(native)),
        }.Mirror(native);

        /// <summary>The native Set rule for Abandon run/Leave party, from current party and world state.</summary>
        private static bool AbandonAllowed(out LocalizedString label)
        {
            label = null;
            var app = WorldModel.Application;
            if (app == null || _visual == null) return false;
            var world = app.WorldClient.GetWorldStateRo().GetWorldGenerationDBRo();
            var party = app.GetPartyRo();
            bool hub = app.GetGameFsmRo().GetGameStateCur().gameState != GameState.World
                || WorldGenerationHelper.IsCurrentWorldHub(world);
            bool solo = party.IsInSoloParty();
            if (hub) label = _visual.leavePartyLocString;
            else if (solo) label = _visual.abandonSoloLocString;
            else label = party.IsPartyLeader(app.PlayerAccount.PlayerId, app.PlayerAccount.CurrentCharacterId)
                ? _visual.abandonMultiplayerLocString : _visual.leavePartyLocString;
            return !solo || (!hub && !WorldGenerationHelper.IsCurrentWorldIntroStage(world,
                app.AssetLibrary.GetOrLoadGlobalGameData()));
        }

        private static void ClickAbandon()
        {
            // Never run an action other than the one currently named on the button.
            if (AbandonAllowed(out var label) && (!_visual.abandonRunOrPartyButton.TryGetLabel(out _, out var text)
                || text.StringReference == label)) Click(_visual.abandonRunOrPartyButton);
            else RefreshAbandon();
        }

        // Native Set runs only on opening, and calling it again would reset the menu's focus.
        private static void RefreshAbandon() => Guard(() =>
        {
            if (!Usable || _abandon == null || _abandon.Destroyed) return;
            var native = _visual.abandonRunOrPartyButton;
            string previous = GameText.Label(native);
            bool allowed = AbandonAllowed(out var label);
            var state = allowed ? GameUIButton.StateType.Enabled : GameUIButton.StateType.Disabled;
            if (native.State != state) native.SetState(state);
            if (label != null && native.TryGetLabel(out _, out var text) && text.StringReference != label)
                text.StringReference = label;
            _abandon.Refresh();
            // The focused action now does something else.
            if (_abandon.HasFocus && UIManager.Instance?.ActiveRoot == _root && GameText.Label(native) != previous)
                _abandon.Announce();
        });

        [HarmonyPostfix, HarmonyPatch(typeof(PartySystem), "SetParty")]
        private static void PartyChanged() => ScreenLifecycle.Schedule(RefreshAbandon);

        internal static void Build(PauseScreenVisual visual)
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
            _abandon = list.Add(Item("abandon", visual.abandonRunOrPartyButton, ClickAbandon));
            _abandon.Enabled = new Dynamic<bool>(() => Usable && visual.abandonRunOrPartyButton.CanBeActivated()
                && AbandonAllowed(out _));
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
            ScreenLifecycle.Track(visual, _root, () =>
            {
                if (!Usable) _pending = false;
                // The party may have changed while Settings covered the menu.
                else RefreshAbandon();
            });
            UIManager.Instance.Add(_root);
        }


        internal static void Shutdown()
        {
            if (_root != null && !_root.Destroyed) _root.RemoveFromParent(destroy: true);
            _root = null;
            _abandon = null;
            _visual = null;
            _pending = false;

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
