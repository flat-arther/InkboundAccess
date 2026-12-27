using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using InkboundAccess.Audio;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using InkboundAccess.Screens;
using InkboundAccess.Speech;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace InkboundAccess
{
    public sealed class Plugin : IModModule
    {
        public const string Guid = PluginHost.ModGuid;
        public const string Name = PluginHost.ModName;
        public const string Version = PluginHost.ModVersion;

        internal static ManualLogSource Log;
        internal static Harmony Harmony;
        internal static string PluginDir;
        internal static AudioManager Audio;

        private static UIManager _ui;

        private readonly Ticker _ticker = new Ticker();

        void IModModule.Start(ManualLogSource log, string directory, ConfigFile config, object reloadState)
        {
            Log = ModLog.Start(log, config, Path.Combine(Paths.BepInExRootPath, "logs", "InkboundAccess"));
            Log.LogInfo($"[module] Starting {Version}, game {UnityEngine.Application.version}, reload={reloadState != null}, logging={ModLog.Level.Value}");
            SceneManager.sceneLoaded += SceneLoaded;
            SceneManager.sceneUnloaded += SceneUnloaded;
            PluginDir = directory;
            ScreenReader.Initialize(PluginDir);
            LocalizationManager.Initialize(PluginDir);
            GameIcons.ReportMissing = message => Log.LogWarning("[text-icons] " + message);
            try { GameIcons.Initialize(Path.Combine(PluginDir, "assets", "text-icons.json")); }
            catch (Exception e) { Log.LogError("[text-icons] " + e); }
            InitializeAudio();

            Harmony = new Harmony(Guid);
            Diagnostics.TutorialTestProfile.Initialize();
            InstallPatches();
            Diagnostics.TutorialTestProfile.VerifyPatches();

            ModInput.Start(Path.Combine(Paths.ConfigPath, "InkboundAccess", "InputBindings.json"));
            UI.NodeAdapter.Initialize();
            _ui = new UIManager();
            _ui.Start();
            GameViewScreen.Initialize(_ui);
            Exploration.Scanner.Initialize();
            Exploration.NavigationCursor.Initialize(config);
            Exploration.WallToneSystem.Initialize(config);
            Exploration.HazardAudioSystem.Initialize(config);
            Exploration.SonarSystem.Initialize(config);
            Events.GameEventLog.Initialize(config);
            ScreenReader.InitializeSettings(config);
            UI.UIPreferences.Initialize(config);
            ModSettingsScreen.Initialize(config);
            ModTutorialScreen.Initialize(config);
            WelcomeScreen.Initialize(config);
            ThanksScreen.Initialize(config);
            if (reloadState == null) UpdateScreen.Check();
            if (reloadState != null)
            {
                StartupAnnouncement.Skip();
                Diagnostics.ReloadState.Restore(reloadState);
            }

            ModLog.WatchSettings();
            Log.LogInfo($"{Name} {Version} loaded");
        }

        private static void SceneLoaded(Scene scene, LoadSceneMode mode)
            => Log.LogInfo($"[scene] Loaded {scene.name} ({mode})");

        private static void SceneUnloaded(Scene scene)
            => Log.LogInfo($"[scene] Unloaded {scene.name}");

        object IModModule.CaptureReloadState() => Diagnostics.ReloadState.Capture(Exploration.WorldModel.Application);

        void IModModule.Update() => _ticker.Update();
        void IModModule.LateUpdate() => _ticker.LateUpdate();
        void IModModule.Stop()
        {
            SceneManager.sceneLoaded -= SceneLoaded;
            SceneManager.sceneUnloaded -= SceneUnloaded;
            try { _ticker.Stop(); }
            finally
            {
                try
                {
                    Harmony?.UnpatchSelf();
                    Log?.LogInfo("[module] Stopped");
                }
                finally { ModLog.Stop(); }
            }
        }

        Dictionary<string, object> IModModule.Snapshot(bool includeTree) => Diagnostics.ModDiagnostics.Snapshot(includeTree);
        object IModModule.NativeFocus() => Diagnostics.ModDiagnostics.NativeFocus();
        object IModModule.InspectGui() => Diagnostics.ModDiagnostics.InspectGui();
        bool IModModule.IsKeyPressed(Key key) => ModInput.IsPressed(key);
        void IModModule.InjectKey(Key key, bool pressed) => ModInput.InjectTransition(key, pressed);
        bool IModModule.InjectText(string text)
        {
            var input = new CharInputEvent { Text = text };
            ModInput.CharInput.Throw(input);
            return input.Prevented;
        }

        private static void InitializeAudio()
        {
            try
            {
                Audio = new AudioManager();
                if (!Audio.Load(AudioSounds.All, Path.Combine(PluginDir, "assets", "audio"), out string error))
                    Log.LogError("[audio] " + error);
                Diagnostics.DebugTestMute.InitializeAudio();
                Log.LogInfo($"[audio] {Audio.LoadstarCueCount} Loadstar cues");
            }
            catch (Exception e)
            {
                Audio?.Dispose();
                Audio = null;
                Log.LogError("[audio] " + e);
            }
        }

        /// <summary>A broken screen adapter must not prevent input, UI and speech startup for every screen.</summary>
        private static void InstallPatches()
        {
            int patched = 0;
            foreach (var type in typeof(Plugin).Assembly.GetTypes())
            {
                if (!Attribute.IsDefined(type, typeof(HarmonyPatch))) continue;
                try { Harmony.CreateClassProcessor(type).Patch(); patched++; }
                catch (Exception e) { Log.LogError($"[patch:{type.FullName}] {e}"); }
            }
            Log.LogInfo($"[patch] Processed {patched} patch classes");
        }

        /// <summary>
        /// Called from the ticker when the module stops for reload or game shutdown.
        /// </summary>
        internal static void Shutdown()
        {
            Ticker.Run(Exploration.ScannerMovement.Clear, "travel-cancel");
            Ticker.Run(Exploration.TravelMesh.Shutdown, "travel-mesh-shutdown");
            Ticker.Run(Exploration.NavigationCamera.Shutdown, "camera-shutdown");
            Ticker.Run(() => _ui?.Destroy(), "ui-shutdown");
            Ticker.Run(ModInput.Shutdown, "input-shutdown");
            Ticker.Run(() => Audio?.Dispose(), "audio-shutdown");
            Ticker.Run(ScreenReader.Shutdown, "speech-shutdown");
            _ui = null;
            Audio = null;
            Exploration.WorldModel.Application = null;
            GameText.Localization = null;
        }
    }
}

