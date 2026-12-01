using System;
using System.IO;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using InkboundAccess.Audio;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using InkboundAccess.Screens;
using InkboundAccess.Speech;
using InkboundAccess.UI;

namespace InkboundAccess
{
    [BepInPlugin(Guid, Name, Version)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "inkbound.access";
        public const string Name = "Inkbound Access";
        public const string Version = "0.3.0";

        internal static ManualLogSource Log;
        internal static Harmony Harmony;
        internal static string PluginDir;
        internal static AudioManager Audio;

        private static UIManager _ui;

        private void Awake()
        {
            Log = Logger;
            PluginDir = Path.GetDirectoryName(Info.Location);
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
            _ui = new UIManager();
            _ui.Start();
            GameViewScreen.Initialize(_ui);
            Exploration.Scanner.Initialize();
            Exploration.NavigationCursor.Initialize(Config);
            Exploration.WallToneSystem.Initialize(Config);
            Exploration.HazardAudioSystem.Initialize(Config);
            Exploration.SonarSystem.Initialize(Config);
            Events.GameEventLog.Initialize(Config);
            ScreenReader.InitializeSettings(Config);
            UIPreferences.Initialize(Config);
            ModSettingsScreen.Initialize(Config);
            ModTutorialScreen.Initialize(Config);
            WelcomeScreen.Initialize(Config);
            Ticker.Create();
            Diagnostics.DebugBridge.Start();

            Log.LogInfo($"{Name} {Version} loaded");
        }

        private static void InitializeAudio()
        {
            try
            {
                Audio = new AudioManager();
                if (!Audio.Load(AudioSounds.All, Path.Combine(PluginDir, "assets", "audio"), out string error))
                    Log.LogError("[audio] " + error);
                Diagnostics.DebugTestMute.InitializeAudio();
                Log.LogInfo("[audio] miniaudio initialized");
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
            foreach (var type in typeof(Plugin).Assembly.GetTypes())
            {
                if (!Attribute.IsDefined(type, typeof(HarmonyPatch))) continue;
                try { Harmony.CreateClassProcessor(type).Patch(); }
                catch (Exception e) { Log.LogError($"[patch:{type.FullName}] {e}"); }
            }
        }

        /// <summary>
        /// Called from the ticker on quit. Not tied to this component's OnDestroy: some Unity games destroy the
        /// BepInEx manager object early, which must not shut the mod down.
        /// </summary>
        internal static void Shutdown()
        {
            Diagnostics.DebugBridge.Shutdown();
            Exploration.NavigationCamera.Shutdown();
            _ui?.Destroy();
            ModInput.Shutdown();
            Audio?.Dispose();
            ScreenReader.Shutdown();
        }
    }
}

