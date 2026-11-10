using System.IO;
using BepInEx;
using HarmonyLib;
using ShinyShoe;

namespace InkboundAccess.Diagnostics
{
    // Opt-in background test mute, established before startup speech and native audio.
    // Does not change or save the player's audio preferences.
    [HarmonyPatch]
    internal static class DebugTestMute
    {
        internal static bool Muted = File.Exists(Path.Combine(Paths.ConfigPath, "InkboundAccess", "devserver.muted"));
        private static float _audioVolume = 1f;

        internal static void InitializeAudio()
        {
            if (!Muted || Plugin.Audio == null) return;
            _audioVolume = Plugin.Audio.MasterVolume;
            Plugin.Audio.MasterVolume = 0;
        }

        internal static void SetMuted(bool muted)
        {
            if (muted == Muted) return;
            if (Plugin.Audio != null)
            {
                if (muted) { _audioVolume = Plugin.Audio.MasterVolume; Plugin.Audio.MasterVolume = 0; }
                else Plugin.Audio.MasterVolume = _audioVolume;
            }
            Muted = muted;
        }

        internal static void SetAudioVolume(float volume)
        {
            if (Muted) _audioVolume = volume;
            else if (Plugin.Audio != null) Plugin.Audio.MasterVolume = volume;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(PreferencesSystem.State), nameof(PreferencesSystem.State.GlobalVolume), MethodType.Getter)]
        private static void Volume(ref float __result)
        {
            if (Muted) __result = 0;
        }
    }
}
