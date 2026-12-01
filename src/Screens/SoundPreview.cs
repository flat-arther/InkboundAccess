using System;
using InkboundAccess.Audio;
using InkboundAccess.UI;
using UnityEngine;

namespace InkboundAccess.Screens
{
    internal sealed class PreviewTone
    {
        internal string Cue;
        internal float Volume = 1, Pan, Pitch = 1;
    }

    // Previews for Mod Settings, the Audio glossary and tutorials. They use their own voices, so live
    // cues and their volumes don't change. A new preview replaces the last one.
    internal static class SoundPreview
    {
        private const string Voice = "sound-preview:";
        private const float TutorialSeconds = 1.5f;
        // Tutorial previews follow the player's volumes, but can always be heard.
        private const float TutorialMinimum = .2f;
        private static int _voices;
        private static float _end;
        private static Func<bool> _active;

        /// <summary>Stops after the given time, when the game loses focus or when active returns false.</summary>
        internal static void Play(float seconds, Func<bool> active, params PreviewTone[] tones)
        {
            Stop();
            if (Plugin.Audio == null || Diagnostics.DebugTestMute.Muted) return;
            _active = active;
            _end = Time.unscaledTime + seconds;
            foreach (var tone in tones)
                // Voices are panned by position. The range is long enough that distance doesn't lower the volume.
                Plugin.Audio.PlayVoiceAt(Voice + _voices++, tone.Cue, new Vector3(tone.Pan * Plugin.Audio.PanDistance, 0, 0),
                    tone.Volume, new PlaybackOptions { Listener = Vector3.zero, Pitch = tone.Pitch, MaxDistance = float.MaxValue });
        }

        /// <summary>Plays until the current screen closes or is covered.</summary>
        internal static void PlayTutorial(PreviewTone[] tones)
        {
            var root = UIManager.Instance?.ActiveRoot;
            foreach (var tone in tones) tone.Volume = Math.Max(TutorialMinimum, tone.Volume);
            Play(TutorialSeconds, () => UIManager.Instance?.ActiveRoot == root, tones);
        }

        internal static void Tick()
        {
            if (_voices > 0 && (Time.unscaledTime >= _end || !Application.isFocused || !_active())) Stop();
        }

        internal static void Stop()
        {
            while (_voices > 0) Plugin.Audio?.ReleaseVoice(Voice + --_voices);
            _active = null;
        }
    }
}
