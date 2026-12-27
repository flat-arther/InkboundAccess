using System;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using InkboundAccess.UI;

namespace InkboundAccess
{
    /// <summary>
    /// Drives the mod's per-frame loops. Keyboard events reach the UI manager earlier, while the Input System
    /// processes them before Update; repeats and locale changes run in Update; deferred UI work runs in
    /// LateUpdate, after the game's own updates have settled.
    /// </summary>
    internal sealed class Ticker
    {
        private bool _shuttingDown;

        internal void Update()
        {
            if (_shuttingDown) return;
            Speech.ScreenReader.SetGameFocused(UnityEngine.Application.isFocused);
            Run(Speech.ScreenReader.Tick, "speech-detection");
            Run(StartupAnnouncement.Tick, "startup-announcement");
            Run(Screens.ModSettingsScreen.Tick, "mod-settings");
            Run(Screens.SoundPreview.Tick, "sound-preview");
            Run(Screens.CreditsScreen.Tick, "credits");
            Run(Exploration.Scanner.Tick, "scanner");
            Run(Exploration.NavigationCursor.Tick, "navigation");
            Run(Exploration.WallToneSystem.Tick, "walltones");
            Run(Exploration.HazardAudioSystem.Tick, "hazard-audio");
            Run(Exploration.SonarSystem.Tick, "sonar");
            if (Plugin.Audio != null) Run(Plugin.Audio.Tick, "audio");
            Run(ModInput.Tick, "input");
        }

        internal void LateUpdate()
        {
            if (_shuttingDown) return;
            var manager = UIManager.Instance;
            if (manager == null) return;
            Run(Screens.ScreenSceneCleanup.Tick, "screen-scene-cleanup");
            Run(Combat.CharacterZones.Tick, "character-zones");
            Run(Combat.BindingPreview.Tick, "binding-preview");
            Run(Combat.IncomingThreats.Tick, "incoming-threats");
            Run(Combat.ThreatWarnings.Tick, "threat-warnings");
            Run(Screens.DraftSubmission.Tick, "draft-submit");
            Run(Screens.EquipmentHud.Tick, "equipment-hud");
            Run(Screens.ScreenLifecycle.Tick, "screen-lifecycle");
            Run(Screens.StartupNotice.Tick, "startup-notice");
            Run(Screens.ModTutorialScreen.Tick, "tutorial");
            Run(Events.GameEventLog.Tick, "events-log");
            // End this frame's completions, then open the next frame: work deferred during frame N runs at the
            // end of frame N + 1.
            Run(manager.EndTick, "ui");
            manager.BeginTick();
            ModLog.FlushPending();
        }

        internal void Stop()
        {
            if (_shuttingDown) return;
            _shuttingDown = true;
            Run(Screens.ModTutorialScreen.Shutdown, "tutorial-shutdown");
            Run(Screens.TutorialExplanations.Close, "explanation-shutdown");
            Run(Screens.ScreenSceneCleanup.Shutdown, "screen-scene-cleanup-shutdown");
            Run(Screens.DraftSubmission.Shutdown, "draft-submit-shutdown");
            Run(Exploration.HazardAudioSystem.Reset, "hazard-audio-shutdown");
            Run(Combat.CharacterZones.Reset, "character-zones-shutdown");
            Run(Exploration.SonarSystem.Reset, "sonar-shutdown");
            Run(Screens.CodeRedeemScreen.Shutdown, "redeem-shutdown");
            Run(Screens.RunStartScreen.Shutdown, "run-start-shutdown");
            Run(Screens.RunConfigScreen.Shutdown, "run-config-shutdown");
            Run(Screens.DailyChallengeDetailsScreen.Shutdown, "daily-challenge-shutdown");
            Run(Screens.PauseScreen.Shutdown, "pause-shutdown");
            Run(Screens.DesyncDialogScreen.Shutdown, "desync-shutdown");
            Run(Screens.LoginQueueScreen.Shutdown, "login-queue-shutdown");
            Run(Screens.StartupNotice.Shutdown, "startup-notice-shutdown");
            Run(Screens.ThanksScreen.Shutdown, "thanks-shutdown");
            Run(Screens.UpdateScreen.Shutdown, "update-shutdown");
            Run(Screens.LoadingNotice.Shutdown, "loading-notice-shutdown");
            Run(Screens.FeedbackScreen.Shutdown, "feedback-shutdown");
            Run(Screens.LogbookScreen.Shutdown, "logbook-shutdown");
            Run(Screens.KeywordCatalog.Shutdown, "keyword-catalog-shutdown");
            Run(Screens.StatDetailsScreen.Shutdown, "stats-shutdown");
            Run(Screens.TrinketsScreen.Shutdown, "trinkets-shutdown");
            Run(Screens.PartyMenus.Shutdown, "party-menus-shutdown");
            Run(Screens.ChatScreen.Shutdown, "chat-shutdown");
            Run(Screens.EmoteScreen.Shutdown, "emotes-shutdown");
            Run(Screens.CosmeticsScreen.Shutdown, "cosmetics-shutdown");
            Run(Screens.StoreScreen.Shutdown, "store-shutdown");
            Run(Screens.HudMenu.Shutdown, "hud-menu-shutdown");
            Run(Screens.NotificationScreens.Shutdown, "notifications-shutdown");
            Run(LocalizationManager.Shutdown, "locale-shutdown");
            Run(Screens.ScreenLifecycle.Shutdown, "screen-lifecycle-shutdown");
            Plugin.Shutdown();
        }

        internal static void Run(Action action, string name)
        {
            long start = ModLog.Debugging && (name == "screen-lifecycle" || name == "ui" || name == "events-log")
                ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
            try { action(); }
            catch (Exception e) { Plugin.Log.LogError($"[tick:{name}] {e}"); }
            if (start != 0)
            {
                long elapsed = System.Diagnostics.Stopwatch.GetTimestamp() - start;
                if (elapsed >= System.Diagnostics.Stopwatch.Frequency / 20)
                    Plugin.Log.LogDebug($"[performance] {name} took {elapsed * 1000 / System.Diagnostics.Stopwatch.Frequency} ms");
            }
        }
    }
}
