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
        private static ConfigEntry<AudioLoopMode> _mode;
        private static ConfigEntry<float> _range, _volume;
        private static bool _looping, _failed;
        private static float _nextSample, _lastRange;
        private static bool _lastCursorMode;
        internal static bool CursorMode => NavigationCursor.FollowCursor;

        internal static void Initialize(ConfigFile config)
        {
            var previous = config.Bind("Wall tones", "Enabled", true);
            config.Remove(previous.Definition);
            _mode = config.Bind("Wall tones", "WallToneMode", AudioLoopMode.WhileMoving,
                "When to play wall tones. Choose Off, WhileMoving or Always.");
            if (!previous.Value) _mode.Value = AudioLoopMode.Off;
            else if (_mode.Value == AudioLoopMode.Inherit) _mode.Value = AudioLoopMode.WhileMoving;
            _range = config.Bind("Wall tones", "Range", 6.072f,
                new ConfigDescription("Detection range in meters.", new AcceptableValueRange<float>(.1f, 12.192f)));
            _volume = config.Bind("Wall tones", "Volume", .4f,
                new ConfigDescription("Wall tone volume.", new AcceptableValueRange<float>(0, 1)));
            ModInput.RegisterGameAction(new InputBinding
            {
                Id = "WallTonesToggle", Key = Key.X, Ctrl = true, Shift = true, Description = "walltones.action.toggle",
                When = e => WorldModel.Available,
                Action = e =>
                {
                    e.Prevent();
                    if (e.IsRepeat) return;
                    _mode.Value = _mode.Value.Next();
                    NavigationCursor.Announce(Loc.T("walltones.mode", new { mode = Loc.T("audio_loop." + _mode.Value) }));
                },
            });
        }

        internal static Screens.TutorialRow TutorialSound() => Screens.TutorialRow.Sound("WallTones",
            () => Screens.SoundPreview.Sequence(.8f, Sounds.Select((cue, i) =>
                new Screens.PreviewTone { Cue = cue, Volume = _volume.Value, Pan = Pans[i] })));

        internal static void Tick()
        {
            var audio = Plugin.Audio;
            if (audio == null || _failed) return;
            try
            {
                if (!NavigationCursor.Active || _mode.Value == AudioLoopMode.Off
                    || WorldModel.Application.CameraState.updateMode != CameraSystem.State.UpdateMode.Gameplay
                    || WorldModel.Application.Targeting.CinematicIsPlaying)
                { Mute(); return; }

                if (!NavigationCursor.AllowsLoop(_mode.Value))
                {
                    if (_looping)
                    {
                        foreach (var sound in Sounds) audio.SetLoopingIfPlaying(sound, false);
                        _looping = false;
                        _nextSample = 0;
                    }
                    return;
                }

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
                if (!_looping)
                {
                    for (int i = 0; i < Sounds.Length; i++)
                    {
                        audio.SetVolume(Sounds[i], Volumes[i]);
                        AppliedVolumes[i] = Volumes[i];
                        if (!audio.SetLoopingIfPlaying(Sounds[i], true))
                            audio.Play(Sounds[i], new PlaybackOptions { Loop = true, Pan = Pans[i] });
                    }
                    _looping = true;
                }
                else ApplyVolumes();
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
