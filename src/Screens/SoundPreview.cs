using System;
using System.Collections.Generic;
using System.Linq;
using InkboundAccess.Audio;
using InkboundAccess.Localization;
using InkboundAccess.UI;
using UnityEngine;

namespace InkboundAccess.Screens
{
    internal sealed class PreviewTone
    {
        internal string Cue;
        internal float Volume = 1, Pan, Pitch = 1;
        // Seconds after the preview begins. Each new start time cuts off the tones before it.
        internal float Start, Seconds = 1.5f;
    }

    // Previews for Mod Settings, the Audio glossary and tutorials. They use their own voices, so live
    // cues and their volumes don't change. A new preview replaces the last one.
    internal static class SoundPreview
    {
        internal static string Name(SoundDefinition sound)
        {
            // Resolve the same native interaction names as the scanner when available.
            string key = sound.Id switch
            {
                "LootFishingSpot" => "InteractableData_interactableName-LDX6WaVW-a752f0860de2c2c4d9d15e199e04f4e6",
                "LootFish" => "mLGulyIb-693fce06fe107c040bed7caca5a197c4",
                "LootPotionStand" => "InteractableData_interactableName-KEvrvvKH-1fa90e71bb48d0641bf4eb2b507d5d44",
                "LootGlyphs" => "InteractableData_interactableName-tkNnEHz6-dc9a79bc917bae041be841d596464e6c",
                "LootKwillings" => "InteractableData_interactableName-Ynnl0hqx-90795700de1c0cb44a0be8211ce6352b",
                _ => null
            };
            string native = GameText.Key(key);
            return string.IsNullOrEmpty(native) ? Loc.T(sound.Name) : native;
        }

        private const string Voice = "sound-preview:";
        // Tutorial previews follow the player's volumes, but can always be heard.
        private const float TutorialMinimum = .2f;
        private static readonly Queue<PreviewTone> Pending = new Queue<PreviewTone>();
        private static int _voices;
        private static float _start, _end;
        private static Func<bool> _active;

        /// <summary>Stops after the given time, when the game loses focus or when active returns false.</summary>
        internal static void Play(float seconds, Func<bool> active, params PreviewTone[] tones)
        {
            Stop();
            if (Plugin.Audio == null || Diagnostics.DebugTestMute.Muted) return;
            _active = active;
            _start = Time.unscaledTime;
            _end = _start + seconds;
            foreach (var tone in tones) Pending.Enqueue(tone);
            PlayDue();
        }

        /// <summary>Sets the tones to play one after another.</summary>
        internal static PreviewTone[] Sequence(float step, IEnumerable<PreviewTone> tones) => tones.Select((tone, i) =>
        {
            tone.Start = i * step;
            tone.Seconds = step;
            return tone;
        }).ToArray();

        private static void PlayDue()
        {
            if (Pending.Count == 0 || Time.unscaledTime - _start < Pending.Peek().Start) return;
            ReleaseVoices();
            float start = Pending.Peek().Start;
            while (Pending.Count > 0 && Pending.Peek().Start == start)
            {
                var tone = Pending.Dequeue();
                // Voices are panned by position. The range is long enough that distance doesn't lower the volume.
                Plugin.Audio.PlayVoiceAt(Voice + _voices++, tone.Cue, new Vector3(tone.Pan * Plugin.Audio.PanDistance, 0, 0),
                    tone.Volume, new PlaybackOptions { Preview = true, Listener = Vector3.zero, Pitch = tone.Pitch, MaxDistance = float.MaxValue });
            }
        }

        /// <summary>Plays until the current screen closes or is covered.</summary>
        internal static void PlayTutorial(PreviewTone[] tones)
        {
            var root = UIManager.Instance?.ActiveRoot;
            foreach (var tone in tones) tone.Volume = Math.Max(TutorialMinimum, tone.Volume);
            Play(tones.Max(tone => tone.Start + tone.Seconds), () => UIManager.Instance?.ActiveRoot == root, tones);
        }

        internal static void Tick()
        {
            if (_active == null) return;
            if (Time.unscaledTime >= _end || !Application.isFocused || !_active()) Stop();
            else PlayDue();
        }

        internal static void Stop()
        {
            Pending.Clear();
            _active = null;
            ReleaseVoices();
        }

        private static void ReleaseVoices()
        {
            while (_voices > 0) Plugin.Audio?.ReleaseVoice(Voice + --_voices);
        }
    }
}
