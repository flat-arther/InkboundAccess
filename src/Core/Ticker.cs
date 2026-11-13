using System;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using InkboundAccess.UI;
using UnityEngine;

namespace InkboundAccess
{
    /// <summary>
    /// Drives the mod's per-frame loops. Keyboard events reach the UI manager earlier, while the Input System
    /// processes them before Update; repeats and locale changes run in Update; deferred UI work runs in
    /// LateUpdate, after the game's own updates have settled.
    /// </summary>
    internal sealed class Ticker : MonoBehaviour
    {
        private bool _shuttingDown;

        public static Ticker Create()
        {
            var go = new GameObject("InkboundAccess.Ticker") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(go);
            return go.AddComponent<Ticker>();
        }

        private void Update()
        {
            if (_shuttingDown) return;
            Speech.ScreenReader.SetGameFocused(Application.isFocused);
            Run(Diagnostics.DebugBridge.Update, "debug-input");
            Run(LocalizationManager.Tick, "locale");
            Run(Speech.ScreenReader.Tick, "speech-detection");
            Run(StartupAnnouncement.Tick, "startup-announcement");
            Run(Screens.ModSettingsScreen.Tick, "mod-settings");
            Run(Exploration.Scanner.Tick, "scanner");
            Run(Exploration.NavigationCursor.Tick, "navigation");
            Run(Exploration.WallToneSystem.Tick, "walltones");
            Run(Exploration.HazardAudioSystem.Tick, "hazard-audio");
            Run(Exploration.SonarSystem.Tick, "sonar");
            if (Plugin.Audio != null) Run(Plugin.Audio.Tick, "audio");
            Run(ModInput.Tick, "input");
        }

        private void LateUpdate()
        {
            if (_shuttingDown) return;
            var manager = UIManager.Instance;
            if (manager == null) return;
            Run(Screens.ScreenSceneCleanup.Tick, "screen-scene-cleanup");
            Run(Combat.BindingPreview.Tick, "binding-preview");
            Run(Combat.IncomingThreats.Tick, "incoming-threats");
            Run(Combat.ThreatWarnings.Tick, "threat-warnings");
            Run(Screens.NpcDialogueScreen.Tick, "conversation");
            Run(Screens.PauseScreen.Tick, "pause");
            Run(Screens.DesyncDialogScreen.Tick, "desync");
            Run(Screens.LoginQueueScreen.Tick, "login-queue");
            Run(Screens.FeedbackScreen.Tick, "feedback");
            Run(Screens.CodeRedeemScreen.Tick, "redeem");
            Run(Screens.RunStartScreen.Tick, "run-start");
            Run(Screens.RunConfigScreen.Tick, "run-config");
            Run(Screens.DailyChallengeDetailsScreen.Tick, "daily-challenge");
            Run(Screens.SeaBreachScreen.Tick, "sea-breach");
            Run(Screens.EndRunScreen.Tick, "end-run");
            Run(Screens.LogbookScreen.Tick, "logbook");
            Run(Screens.StatDetailsScreen.Tick, "stats");
            Run(Screens.TrinketsScreen.Tick, "trinkets");
            Run(Screens.UpgradeDraftScreen.Tick, "upgrade-draft");
            Run(Screens.BindingSwapScreen.Tick, "binding-swap");
            Run(Screens.EquipmentSwapScreen.Tick, "equipment-swap");
            Run(Screens.DraftSubmission.Tick, "draft-submit");
            Run(Screens.EquipmentHud.Tick, "equipment-hud");
            Run(Screens.PartyHud.Tick, "party-hud");
            Run(Screens.PartyMenus.Tick, "party-menus");
            Run(Screens.ChatScreen.Tick, "chat");
            Run(Screens.HudMenu.Tick, "hud-menu");
            Run(Screens.EmoteScreen.Tick, "emotes");
            Run(Screens.CosmeticsScreen.Tick, "cosmetics");
            Run(Screens.StoreScreen.Tick, "store");
            Run(Screens.NotificationScreens.Tick, "notifications");
            Run(Screens.StartupNotice.Tick, "startup-notice");
            Run(Screens.ModTutorialScreen.Tick, "tutorial");
            Run(Events.GameEventLog.Tick, "events-log");
            Run(() => manager.ReviewBuffers?.Tick(), "review-buffers");
            // End this frame's completions, then open the next frame: work deferred during frame N runs at the
            // end of frame N + 1.
            Run(manager.EndTick, "ui");
            manager.BeginTick();
            Run(Diagnostics.DebugBridge.Tick, "debug");
        }

        private void OnApplicationQuit()
        {
            if (_shuttingDown) return;
            _shuttingDown = true;
            Run(Screens.ModTutorialScreen.Shutdown, "tutorial-shutdown");
            Run(Screens.TutorialExplanations.Close, "explanation-shutdown");
            Run(Screens.ScreenSceneCleanup.Shutdown, "screen-scene-cleanup-shutdown");
            Run(Screens.DraftSubmission.Shutdown, "draft-submit-shutdown");
            Run(Exploration.HazardAudioSystem.Reset, "hazard-audio-shutdown");
            Run(Exploration.SonarSystem.Reset, "sonar-shutdown");
            Run(Screens.CodeRedeemScreen.Shutdown, "redeem-shutdown");
            Run(Screens.RunStartScreen.Shutdown, "run-start-shutdown");
            Run(Screens.RunConfigScreen.Shutdown, "run-config-shutdown");
            Run(Screens.DailyChallengeDetailsScreen.Shutdown, "daily-challenge-shutdown");
            Run(Screens.PauseScreen.Shutdown, "pause-shutdown");
            Run(Screens.DesyncDialogScreen.Shutdown, "desync-shutdown");
            Run(Screens.LoginQueueScreen.Shutdown, "login-queue-shutdown");
            Run(Screens.StartupNotice.Shutdown, "startup-notice-shutdown");
            Run(Screens.FeedbackScreen.Shutdown, "feedback-shutdown");
            Run(Screens.LogbookScreen.Shutdown, "logbook-shutdown");
            Run(Screens.StatDetailsScreen.Shutdown, "stats-shutdown");
            Run(Screens.TrinketsScreen.Shutdown, "trinkets-shutdown");
            Run(Screens.PartyMenus.Shutdown, "party-menus-shutdown");
            Run(Screens.ChatScreen.Shutdown, "chat-shutdown");
            Run(Screens.EmoteScreen.Shutdown, "emotes-shutdown");
            Run(Screens.CosmeticsScreen.Shutdown, "cosmetics-shutdown");
            Run(Screens.StoreScreen.Shutdown, "store-shutdown");
            Run(Screens.HudMenu.Shutdown, "hud-menu-shutdown");
            Run(Screens.NotificationScreens.Shutdown, "notifications-shutdown");
            Plugin.Shutdown();
        }

        private static void Run(Action action, string name)
        {
            try { action(); }
            catch (Exception e) { Plugin.Log.LogError($"[tick:{name}] {e}"); }
        }
    }
}
