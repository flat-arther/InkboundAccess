using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using FixedPointy;
using InkboundAccess.Audio;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using ShinyShoe;
using ShinyShoe.Ares;
using UnityEngine;
using UnityEngine.InputSystem;
using InputBinding = InkboundAccess.Input.InputBinding;

namespace InkboundAccess.Exploration
{
    // WotR's single-bank tones. Predict movement at the character; trace geometry at the cursor.
    // Directions match the navigation cursor's fixed world compass; pans stay in ear space.
    internal static class WallToneSystem
    {
        private static readonly string[] Sounds = { "WallNorth", "WallSouth", "WallEast", "WallWest" };
        // The shipped Unity assembly strips unused direction accessors such as Vector2.left.
        private static readonly Vector2[] Directions = { new Vector2(0, 1), new Vector2(0, -1), new Vector2(1, 0), new Vector2(-1, 0) };
        private static readonly float[] Pans = { 0, 0, 1, -1 };
        private static readonly float[] Volumes = new float[4];
        private static readonly float[] AppliedVolumes = new float[4];
        internal static readonly float[] Distances = new float[4];
        private static ConfigEntry<bool> _enabled;
        private static ConfigEntry<float> _range, _volume;
        private static bool _playing, _failed;
        private static float _nextSample, _lastRange;
        private static bool _lastCursorMode;
        internal static bool CursorMode => NavigationCursor.FollowCursor;

        internal static void Initialize(ConfigFile config)
        {
            _enabled = config.Bind("Wall tones", "Enabled", true, "Sound movement clearance at the character, or boundaries at the navigation cursor.");
            _range = config.Bind("Wall tones", "Range", 4.572f,
                new ConfigDescription("Detection range in meters (WotR default: 15 feet).", new AcceptableValueRange<float>(.1f, 12.192f)));
            _volume = config.Bind("Wall tones", "Volume", .6f,
                new ConfigDescription("Wall tone volume.", new AcceptableValueRange<float>(0, 1)));
            ModInput.RegisterGameAction(new InputBinding
            {
                Id = "WallTonesToggle", Key = Key.F1, Ctrl = true, Description = "walltones.action.toggle",
                When = e => WorldModel.Available,
                Action = e =>
                {
                    e.Prevent();
                    if (e.IsRepeat) return;
                    _enabled.Value = !_enabled.Value;
                    NavigationCursor.Announce(Loc.T(_enabled.Value ? "walltones.on" : "walltones.off"));
                },
            });
        }

        internal static IEnumerable<Screens.TutorialRow> TutorialSounds() => Sounds.Select((cue, i) =>
            Screens.TutorialRow.Sound(cue, Loc.T("tutorial.sound." + cue),
                () => new[] { new Screens.PreviewTone { Cue = cue, Volume = _volume.Value, Pan = Pans[i] } }));

        internal static void Tick()
        {
            var audio = Plugin.Audio;
            if (audio == null || _failed) return;
            try
            {
                if (!_enabled.Value || !NavigationCursor.Active
                    || WorldModel.Application.CameraState.updateMode != CameraSystem.State.UpdateMode.Gameplay
                    || WorldModel.Application.Targeting.CinematicIsPlaying)
                { Mute(); return; }

                var center = NavigationCursor.AudioCenter;
                float range = _range.Value;
                bool cursorMode = CursorMode;
                if (Time.unscaledTime >= _nextSample || cursorMode != _lastCursorMode || range != _lastRange)
                {
                    _nextSample = Time.unscaledTime + SimUpdateRate.UpdateRate;
                    _lastCursorMode = cursorMode;
                    _lastRange = range;
                    for (int i = 0; i < Sounds.Length; i++)
                    {
                        var direction = Directions[i];
                        var fixedDirection = new FixVec2(direction.x.ToFix(), direction.y.ToFix());
                        Distances[i] = cursorMode ? CursorDistance(center, fixedDirection, range)
                            : MovementPrediction.Measure(center, fixedDirection, range);
                    }
                }
                for (int i = 0; i < Sounds.Length; i++)
                {
                    float t = Mathf.Clamp01(1 - Distances[i] / range);
                    // The shared backend supplies equal-power gains for every direction.
                    Volumes[i] = t * t * _volume.Value;
                }
                if (!_playing)
                {
                    for (int i = 0; i < Sounds.Length; i++)
                    {
                        audio.SetVolume(Sounds[i], 0);
                        audio.Play(Sounds[i], new PlaybackOptions { Loop = true, Pan = Pans[i] });
                    }
                    _playing = true;
                }
                ApplyVolumes();
            }
            catch (Exception e)
            {
                // Fail silent once instead of leaking a stuck tone or logging each frame.
                _failed = true;
                audio.StopTag("walltones");
                Plugin.Log.LogError($"[walltones] {e}");
            }
        }

        private static void Mute()
        {
            _nextSample = 0;
            if (!_playing) return;
            Array.Clear(Volumes, 0, Volumes.Length);
            ApplyVolumes();
        }

        internal static float CursorDistance(FixVec2 origin, FixVec2 direction, float range)
        {
            var navigation = WorldModel.Application.GetWorldClientRo().GetNavigationRo();
            if (!navigation.GetClosestPointOnNavMesh(origin, range.ToFix(), out var nearest)) return range;
            float offMesh = (nearest - origin).GetMagnitude().ToFloat();
            if (offMesh > .01f) return offMesh;
            var hit = new RaycastResult();
            // Game RaycastResult.Distance is squared; use the actual hit position.
            return navigation.Raycast(nearest, origin + direction * range.ToFix(), ref hit) && hit.Hit
                ? (hit.Position - origin).GetMagnitude().ToFloat() : range;
        }

        private static void ApplyVolumes()
        {
            for (int i = 0; i < Sounds.Length; i++)
            {
                // Stationary gameplay and muted menus need no audio-worker commands.
                if (Volumes[i] == AppliedVolumes[i]) continue;
                Plugin.Audio.SetVolume(Sounds[i], Volumes[i]);
                AppliedVolumes[i] = Volumes[i];
            }
        }
    }
}
