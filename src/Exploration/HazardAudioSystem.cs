using System;
using BepInEx.Configuration;
using FixedPointy;
using InkboundAccess.Audio;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using ShinyShoe;
using ShinyShoe.Ares;
using UnityEngine;
using UnityEngine.InputSystem;
using Data = ShinyShoe.Ares.SharedSOs;
using InputBinding = InkboundAccess.Input.InputBinding;
using Point = InkboundAccess.Exploration.ZoneBoundary.Point;

namespace InkboundAccess.Exploration
{
    // One union field, never a chorus of per-enemy hazard sounds. All calls run on Unity's thread.
    internal static class HazardAudioSystem
    {
        private static readonly HazardField Field = new HazardField();
        private static readonly Point[] Directions = { new Point(0, 1), new Point(0, -1), new Point(1, 0), new Point(-1, 0) };
        private static readonly string[] Tones = { "HazardNorth", "HazardSouth", "HazardEast", "HazardWest" };
        private static readonly float[] Pans = { 0, 0, 1, -1 };
        private static readonly float[] Applied = { -1, -1, -1, -1 };
        private static ConfigEntry<bool> _enabled, _ground;
        private static ConfigEntry<float> _range, _volume, _nearPeriod, _farPeriod;
        private static bool _loops, _known, _inside, _failed, _active, _pulseActive;
        private static string _context;
        private static float _nextSample, _nextPulse;

        internal static void Initialize(ConfigFile config)
        {
            _enabled = config.Bind("Hazard audio", "Enabled", true, "Pulse on clear ground; directional clearance tones inside marked danger.");
            _ground = config.Bind("Hazard audio", "GroundHazards", true, "Include visible ground gunk and combat blight with enemy telegraphs.");
            _range = config.Bind("Hazard audio", "Range", 12f, new ConfigDescription("Hazard detection and clearance range in meters.", new AcceptableValueRange<float>(.5f, 40)));
            _volume = config.Bind("Hazard audio", "Volume", .6f, new ConfigDescription("Hazard audio volume.", new AcceptableValueRange<float>(0, 1)));
            _nearPeriod = config.Bind("Hazard audio", "NearPeriod", .3f, new ConfigDescription("Pulse interval near a danger boundary, in seconds.", new AcceptableValueRange<float>(.15f, 2)));
            _farPeriod = config.Bind("Hazard audio", "FarPeriod", 1.2f, new ConfigDescription("Pulse interval at maximum range, in seconds.", new AcceptableValueRange<float>(.15f, 4)));
            ModInput.RegisterGameAction(new InputBinding
            {
                Id = "HazardAudioToggle", Key = Key.F2, Ctrl = true, Description = "hazard_audio.action.toggle",
                When = e => WorldModel.Available,
                Action = e =>
                {
                    e.Prevent();
                    if (e.IsRepeat) return;
                    _enabled.Value = !_enabled.Value;
                    NavigationCursor.Announce(Loc.T(_enabled.Value ? "hazard_audio.on" : "hazard_audio.off"));
                },
            });
        }

        internal static void Tick()
        {
            if (Plugin.Audio == null || _failed) return;
            try
            {
                if (!_enabled.Value || !NavigationCursor.Active || !NavigationCursor.InitializedForWorld
                    || !NavigationCursor.InCombat || WorldModel.Application.Targeting.CinematicIsPlaying
                    || WorldModel.Application.CameraState.updateMode != CameraSystem.State.UpdateMode.Gameplay)
                { Reset(); return; }
                var world = NavigationCursor.World;
                var local = NavigationCursor.Player;
                var units = world.GetUnitCombatDBRo();
                var combatZone = units.GetCombatZoneEntityHandle(local);
                if (units.GetIsDead(local) || units.GetHasEndedTurnState(local)
                    || WorldEngineHelper.GetTurnPhase(world, local) != TurnPhase.PlayerTurn)
                { Reset(); return; }
                if (!world.GetCombatZoneDBRo().TryGetCombatStateRo(combatZone, out var combat)) { Reset(); return; }
                string context = world.GetWorldGenerationDBRo().GetStageGuid() + ":" + local.Handle + ":" + combatZone.Handle
                    + ":" + combat.GetTurnPhaseStateMachineRo().GetCurrentTurn()
                    + ":" + NavigationCursor.FollowCursor;
                if (context != _context) { Reset(); _context = context; }
                _active = true;
                if (Time.unscaledTime < _nextSample) return;
                _nextSample = Time.unscaledTime + SimUpdateRate.UpdateRate;
                Collect(world, local, combatZone);
                var center = NavigationCursor.AudioCenter;
                var point = new Point(center.X.ToFloat(), center.Y.ToFloat());
                bool inside = Field.Contains(point);
                if ((!_known && inside) || (_known && inside != _inside))
                {
                    Plugin.Audio.Stop(inside ? "HazardLeave" : "HazardEnter");
                    string cue = inside ? "HazardEnter" : "HazardLeave";
                    Plugin.Audio.SetVolume(cue, _volume.Value);
                    Plugin.Audio.Play(cue);
                }
                _known = true; _inside = inside;
                if (inside)
                {
                    StopPulse();
                    _nextPulse = 0;
                    StartTones();
                    for (int i = 0; i < Tones.Length; i++)
                    {
                        float distance = (float)Field.ExitDistance(point, Directions[i], _range.Value);
                        // Quiet toward nearby clear ground, stronger where danger extends farther.
                        // Small floor preserves the inside indication right beside an edge.
                        float t = Mathf.Clamp01(distance / _range.Value);
                        SetTone(i, (.08f + .92f * t * t) * _volume.Value * (i < 2 ? .70710677f : 1));
                    }
                }
                else
                {
                    MuteTones();
                    if (!Field.TryNearest(point, out var edge, out double distance) || distance > _range.Value)
                    { StopPulse(); _nextPulse = 0; return; }
                    if (Time.unscaledTime < _nextPulse) return;
                    double u = Math.Log(1 + distance) / Math.Log(1 + _range.Value);
                    _nextPulse = Time.unscaledTime + Mathf.Lerp(_nearPeriod.Value, Math.Max(_nearPeriod.Value, _farPeriod.Value), (float)u);
                    float gain = (float)(1 / (1 + distance / 3));
                    Plugin.Audio.SetVolume("HazardZone", gain * _volume.Value);
                    _pulseActive = Plugin.Audio.PlayAt("HazardZone", new Vector3((float)edge.X, 0, (float)edge.Z),
                        new PlaybackOptions { MaxDistance = _range.Value * 2 });
                }
            }
            catch (Exception e)
            {
                Reset();
                _failed = true;
                Plugin.Log.LogError($"[hazard-audio] {e}");
            }
        }

        private static void Collect(WorldState.IReadonly world, EntityHandle local, EntityHandle zone)
        {
            Field.Shapes.Clear();
            foreach (var threat in Combat.ThreatZones.Collect(world, local))
                if (!threat.TeamWide && (!threat.Ground || _ground.Value))
                    TelegraphBoundary.AddFootprint(world, threat.Owner, local,
                        threat.Intent.Ability.GetTargetInfo(), threat.Shape, Field.Shapes);
            foreach (var aura in Combat.AuraZones.Collect(world, local))
                if (aura.Hostile) HazardFootprint.Add(aura.Shape, world.GetUnitCombatDBRo().GetTargetingRadius(local).ToFloat(), Field.Shapes);
        }

        internal static void PlayTeamWarning()
        {
            if (Plugin.Audio == null || !_enabled.Value) return;
            Plugin.Audio.SetVolume("TeamThreat", _volume.Value);
            Plugin.Audio.Play("TeamThreat");
        }

        private static void StartTones()
        {
            if (_loops) return;
            for (int i = 0; i < Tones.Length; i++)
            {
                Plugin.Audio.SetVolume(Tones[i], 0); Applied[i] = 0;
                // Sizzle texture distinguishes hazards from walls at the bank's original pitch.
                Plugin.Audio.Play(Tones[i], new PlaybackOptions { Loop = true, Pan = Pans[i] });
            }
            _loops = true;
        }

        private static void SetTone(int i, float volume)
        {
            if (Applied[i] == volume) return;
            Plugin.Audio.SetVolume(Tones[i], volume); Applied[i] = volume;
        }

        private static void MuteTones()
        { if (_loops) for (int i = 0; i < Tones.Length; i++) SetTone(i, 0); }

        private static void StopPulse()
        {
            if (!_pulseActive) return;
            Plugin.Audio.Stop("HazardZone"); _pulseActive = false;
        }

        internal static void Reset()
        {
            if (!_active) return;
            if (Plugin.Audio != null)
            {
                MuteTones();
                StopPulse();
                Plugin.Audio.Stop("HazardEnter"); Plugin.Audio.Stop("HazardLeave");
                Plugin.Audio.Stop("TeamThreat");
            }
            Field.Shapes.Clear(); _known = false; _inside = false; _context = null;
            _active = false;
            _nextPulse = _nextSample = 0;
        }
    }
}
