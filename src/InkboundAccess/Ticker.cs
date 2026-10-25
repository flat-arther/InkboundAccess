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
        public static Ticker Create()
        {
            var go = new GameObject("InkboundAccess.Ticker") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(go);
            return go.AddComponent<Ticker>();
        }

        private void Update()
        {
            Run(Diagnostics.DebugBridge.Update, "debug-input");
            Run(LocalizationManager.Tick, "locale");
            Run(Exploration.Scanner.Tick, "scanner");
            Run(Exploration.NavigationCursor.Tick, "navigation");
            Run(Exploration.WallToneSystem.Tick, "walltones");
            if (Plugin.Audio != null) Run(Plugin.Audio.Tick, "audio");
            Run(ModInput.Tick, "input");
        }

        private void LateUpdate()
        {
            var manager = UIManager.Instance;
            if (manager == null) return;
            Run(Screens.NpcDialogueScreen.Tick, "conversation");
            // End this frame's completions, then open the next frame: work deferred during frame N runs at the
            // end of frame N + 1.
            Run(manager.EndTick, "ui");
            manager.BeginTick();
            Run(Diagnostics.DebugBridge.Tick, "debug");
        }

        private void OnApplicationQuit() => Plugin.Shutdown();

        private static void Run(Action action, string name)
        {
            try { action(); }
            catch (Exception e) { Plugin.Log.LogError($"[tick:{name}] {e}"); }
        }
    }
}
