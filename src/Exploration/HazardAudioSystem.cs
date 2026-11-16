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
using InputBinding = InkboundAccess.Input.InputBinding;
using Point = InkboundAccess.Exploration.ZoneBoundary.Point;

namespace InkboundAccess.Exploration
{
    internal enum HazardAudioMode { Disabled, Pulse, Tones, Nearest }

    // One union field, never a chorus of per-enemy hazard sounds. All calls run on Unity's thread.
    internal static class HazardAudioSystem
    {
        private sealed class InsideGuidanceModes : AcceptableValueBase
        {
            internal InsideGuidanceModes() : base(typeof(HazardAudioMode)) { }
            public override bool IsValid(object value)
                => value is HazardAudioMode mode && (mode == HazardAudioMode.Pulse || mode == HazardAudioMode.Nearest || mode == HazardAudioMode.Disabled);
            public override object Clamp(object value) => IsValid(value) ? value : HazardAudioMode.Nearest;
            public override string ToDescriptionString() => "# Acceptable values: Nearest, Pulse, Disabled";
        }

        private sealed class OutsideGuidanceModes : AcceptableValueBase
        {
            internal OutsideGuidanceModes() : base(typeof(HazardAudioMode)) { }
            public override bool IsValid(object value)
                => value is HazardAudioMode mode && (mode == HazardAudioMode.Pulse || mode == HazardAudioMode.Tones || mode == HazardAudioMode.Disabled);
            public override object Clamp(object value) => IsValid(value) ? value : HazardAudioMode.Tones;
            public override string ToDescriptionString() => "# Acceptable values: Pulse, Tones, Disabled";
        }

        private static readonly HazardField Field = new HazardField();
        private static readonly Point[] Directions = { new Point(0, 1), new Point(0, -1), new Point(1, 0), new Point(-1, 0) };
        private static readonly string[] Tones = { "HazardNorth", "HazardSouth", "HazardEast", "HazardWest",
            "HazardBedLeft", "HazardBedRight" };
        private static readonly float[] Pans = { 0, 0, 1, -1 };
        private static readonly float[] Applied = new float[6];
        private static readonly float[] AppliedPitch = new float[6];
        private static readonly HazardExitSearch Escape = new HazardExitSearch();
        private static readonly HazardBed Bed = new HazardBed();
        private static WorldState _bedWorld;
        private static int _bedDamage;
        private static float _nextBedSample, _lastBedUpdate;
        private static ConfigEntry<bool> _enabled, _ground, _bed;
        private static ConfigEntry<HazardAudioMode> _outsideMode, _insideMode;
        private static ConfigEntry<float> _range, _volume, _nearPeriod, _farPeriod, _bedVolume, _guidanceVolume,
            _exitPeriod, _roundGap;
        private static bool _known, _inside, _failed, _active, _pulseActive;
        private static int _cycle;
        private static string _context;
        private static float _nextSample, _nextPulse, _nextSearch;
        private static Point _searchOrigin;
        private static Point _nearestExit;
        private static bool _hasNearestExit;

        internal static void Initialize(ConfigFile config)
        {
            _enabled = config.Bind("Hazard audio", "Enabled", true, "Enable hazard guidance, the inside bed and entry/leave cues.");
            _ground = config.Bind("Hazard audio", "GroundHazards", true, "Include visible ground gunk and combat blight with enemy telegraphs.");
            _outsideMode = config.Bind("Hazard audio", "OutsideMode", HazardAudioMode.Tones,
                new ConfigDescription("Outside danger: directional sizzles, a danger-boundary pulse, or disabled.",
                    new OutsideGuidanceModes()));
            _insideMode = config.Bind("Hazard audio", "InsideMode", HazardAudioMode.Nearest,
                new ConfigDescription("Inside danger: nearest clear point, four-area sweep, or disabled. Legacy tone selections use nearest clear point.",
                    new InsideGuidanceModes()));
            _bed = config.Bind("Hazard audio", "InsideBed", true, "Play a wide sizzle inside danger, rising in pitch with estimated area damage, independently of guidance mode.");
            _range = config.Bind("Hazard audio", "Range", 10f, new ConfigDescription("Hazard detection and clearance range in meters. Exit surveys cover up to 15 meters.", new AcceptableValueRange<float>(.5f, 40)));
            _volume = config.Bind("Hazard audio", "Volume", 1f, new ConfigDescription("Overall hazard audio volume.", new AcceptableValueRange<float>(0, 1)));
            _guidanceVolume = Number(config, "GuidanceVolume", 1, 0, 1);
            _bedVolume = Number(config, "BedVolume", 1, 0, 1);
            _exitPeriod = Number(config, "ExitPulsePeriod", .2f, .1f, 2);
            _roundGap = Number(config, "ExitRoundGap", .35f, 0, 3);
            _nearPeriod = config.Bind("Hazard audio", "NearPeriod", .3f, new ConfigDescription("Pulse interval near a danger boundary, in seconds.", new AcceptableValueRange<float>(.15f, 2)));
            _farPeriod = config.Bind("Hazard audio", "FarPeriod", 1.2f, new ConfigDescription("Pulse interval at maximum range, in seconds.", new AcceptableValueRange<float>(.15f, 4)));
            config.SettingChanged += (s, e) => { if (e.ChangedSetting.Definition.Section == "Hazard audio") Reset(); };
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

        private static ConfigEntry<float> Number(ConfigFile config, string key, float value, float min, float max)
            => config.Bind("Hazard audio", key, value, new ConfigDescription(key, new AcceptableValueRange<float>(min, max)));

        internal static string TutorialDescription()
        {
            if (_enabled?.Value != true) return Loc.T("tutorial.hazard.disabled");
            return Message.Join("\n",
                Message.Raw(Loc.T("tutorial.hazard.outside." + _outsideMode.Value)),
                Message.Raw(Loc.T("tutorial.hazard.inside." + _insideMode.Value)),
                Message.Raw(Loc.T(_bed.Value ? "tutorial.hazard.bed" : "tutorial.hazard.no_bed"))).Resolve();
        }

        internal static void Tick()
        {
            if (Plugin.Audio == null || _failed) return;
            try
            {
                if (!_enabled.Value || !Plugin.Audio.IsTagEnabled("hazard") || !NavigationCursor.Active || !NavigationCursor.InitializedForWorld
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
                    StopPulse(); Escape.Clear(); _cycle = 0; _nextSearch = _nextPulse = 0;
                    Plugin.Audio.Stop(inside ? "HazardLeave" : "HazardEnter");
                    string cue = inside ? "HazardEnter" : "HazardLeave";
                    Plugin.Audio.SetVolume(cue, _volume.Value);
                    Plugin.Audio.Play(cue);
                }
                _known = true; _inside = inside;
                UpdateBed(inside, center, local);
                var mode = inside ? _insideMode.Value : _outsideMode.Value;
                using var navigation = mode == HazardAudioMode.Tones || (inside && (mode == HazardAudioMode.Pulse || mode == HazardAudioMode.Nearest))
                    ? new HazardNavigation(world, local, combatZone) : null;
                for (int i = 0; i < 4; i++)
                {
                    float gain = 0;
                    if (!inside && mode == HazardAudioMode.Tones)
                    {
                        int direction = i;
                        float distance = Approach(point, Directions[direction], navigation);
                        float t = Mathf.Clamp01(distance / _range.Value);
                        gain = (1 - t) * (1 - t);
                        gain *= _volume.Value * _guidanceVolume.Value * (direction < 2 ? .70710677f : 1);
                    }
                    SetLoop(i, gain, Pans[i]);
                }
                if (inside && mode == HazardAudioMode.Nearest)
                { PulseNearest(point, navigation); return; }
                if (mode != HazardAudioMode.Pulse) { StopPulse(); return; }
                if (inside)
                    PulseExits(point, navigation);
                else
                {
                    if (!Field.TryNearest(point, out var edge, out double distance) || distance > _range.Value)
                    { StopPulse(); _nextPulse = 0; return; }
                    if (Time.unscaledTime < _nextPulse) return;
                    double u = Math.Log(1 + distance) / Math.Log(1 + _range.Value);
                    _nextPulse = Time.unscaledTime + Mathf.Lerp(_nearPeriod.Value, Math.Max(_nearPeriod.Value, _farPeriod.Value), (float)u);
                    float gain = (float)(1 / (1 + distance / 3));
                    Plugin.Audio.SetVolume("HazardZone", gain * _volume.Value * _guidanceVolume.Value);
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

        private static float Approach(Point origin, Point direction, HazardNavigation navigation)
        {
            // Grimdark's three narrow approach lanes. The nearest marked boundary wins;
            // a lane cannot warn through a wall. Outside warnings ignore movement allowance.
            double best = _range.Value;
            var side = new Point(-direction.Z, direction.X);
            for (int lane = -1; lane <= 1; lane++)
            {
                var start = origin + side * (lane * .5);
                if (!navigation.OnMesh(start) || !navigation.Link(origin, start)) continue;
                double distance = Field.EntryDistance(start, direction, best);
                if (distance >= best) continue;
                var end = start + direction * distance;
                if (navigation.OnMesh(end) && navigation.Link(start, end)) best = distance;
            }
            return (float)best;
        }

        private static void PulseExits(Point point, HazardNavigation navigation)
        {
            // Never play stale guidance after movement. Periodic stationary surveys also catch
            // source, geometry, lock and collision changes without holding native references.
            bool moved = ZoneBoundary.Length(point - _searchOrigin) > .05;
            if (Time.unscaledTime >= _nextSearch || (moved && Time.unscaledTime >= _nextPulse))
            {
                Escape.Update(Field, point, 15, navigation.Allowed);
                _searchOrigin = point; _nextSearch = Time.unscaledTime + .25f;
                if (_cycle >= Escape.Exits.Count) _cycle = 0;
            }
            if (Escape.Exits.Count == 0) { StopPulse(); return; }
            if (Time.unscaledTime < _nextPulse) return;
            var exit = Escape.Exits[_cycle];
            if (Field.Contains(exit.Destination) || !navigation.Allowed(exit.Destination))
            { StopPulse(); _nextSearch = 0; return; }
            var delta = exit.Destination - point;
            PlayPointer(delta);
            _cycle++;
            _nextPulse = Time.unscaledTime + _exitPeriod.Value;
            if (_cycle >= Escape.Exits.Count) { _cycle = 0; _nextPulse += _roundGap.Value; }
        }

        private static void PulseNearest(Point point, HazardNavigation navigation)
        {
            bool moved = ZoneBoundary.Length(point - _searchOrigin) > .05;
            if (Time.unscaledTime >= _nextSearch || (moved && Time.unscaledTime >= _nextPulse))
            {
                _hasNearestExit = Field.TryClosestClear(point, 15, navigation.Allowed, out _nearestExit);
                _searchOrigin = point; _nextSearch = Time.unscaledTime + .25f;
            }
            if (!_hasNearestExit) { StopPulse(); return; }
            if (Time.unscaledTime < _nextPulse) return;
            if (Field.Contains(_nearestExit) || !navigation.Allowed(_nearestExit))
            { StopPulse(); _nextSearch = 0; return; }
            PlayPointer(_nearestExit - point);
            _nextPulse = Time.unscaledTime + _exitPeriod.Value;
        }

        private static void PlayPointer(Point delta)
        {
            double length = ZoneBoundary.Length(delta);
            if (length < .001) return;
            Plugin.Audio.SetVolume("HazardExitPointer", .7f * _volume.Value * _guidanceVolume.Value);
            _pulseActive = Plugin.Audio.Play("HazardExitPointer", new PlaybackOptions {
                Pan = (float)(delta.X / length), Pitch = (float)Math.Pow(2, delta.Z / length) });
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

        private static void UpdateBed(bool inside, FixVec2 center, EntityHandle local)
        {
            bool active = inside && _bed.Value && _volume.Value > 0 && _bedVolume.Value > 0;
            float now = Time.unscaledTime;
            if (active && now >= _nextBedSample)
            {
                // No turn simulation or changes to the real player. Reuse only this independent copy.
                if (_bedWorld == null) _bedWorld = new WorldState();
                WorldModel.Application.WorldClient.GetPredictedWorldStateCopy(_bedWorld);
                _bedWorld.GetWorldBoardDB().SetEntityPosition(local, center);
                long damage = 0;
                foreach (var threat in Combat.ThreatZones.Collect(_bedWorld, local))
                    if (!threat.TeamWide && (!threat.Ground || _ground.Value)
                        && Combat.ThreatZones.Covers(threat, _bedWorld, local, center))
                        damage += Combat.CursorZones.EstimateDamage(threat.Intent, _bedWorld, local);
                _bedDamage = (int)Math.Min(int.MaxValue, damage);
                _nextBedSample = now + .1f;
            }
            if (!active) { _bedWorld = null; _bedDamage = 0; _nextBedSample = 0; }
            float pitch = Bed.Update(active, _bedDamage, _lastBedUpdate > 0 ? now - _lastBedUpdate : 0);
            _lastBedUpdate = now;
            float volume = active ? _volume.Value * _bedVolume.Value : 0;
            SetLoop(4, volume, -.5f, pitch);
            SetLoop(5, volume, .5f, pitch);
        }

        internal static void PlayTeamWarning()
        {
            if (Plugin.Audio == null || !_enabled.Value) return;
            Plugin.Audio.SetVolume("TeamThreat", _volume.Value);
            Plugin.Audio.Play("TeamThreat");
        }

        private static void SetLoop(int i, float volume, float pan, float pitch = 1)
        {
            if (Applied[i] != volume) { Plugin.Audio.SetVolume(Tones[i], volume); Applied[i] = volume; }
            if (volume > 0 && !Plugin.Audio.IsPlaying(Tones[i]))
                Plugin.Audio.Play(Tones[i], new PlaybackOptions { Loop = true, Pan = pan, Pitch = pitch });
            else if (AppliedPitch[i] != pitch)
                Plugin.Audio.SetPitch(Tones[i], pitch);
            AppliedPitch[i] = pitch;
        }

        private static void StopPulse()
        {
            if (!_pulseActive) return;
            Plugin.Audio.Stop("HazardZone"); Plugin.Audio.Stop("HazardExitPointer"); _pulseActive = false;
        }

        internal static void Reset()
        {
            if (!_active) return;
            if (Plugin.Audio != null)
            {
                for (int i = 0; i < Tones.Length; i++) { Plugin.Audio.Stop(Tones[i]); Applied[i] = AppliedPitch[i] = -1; }
                StopPulse();
                Plugin.Audio.Stop("HazardEnter"); Plugin.Audio.Stop("HazardLeave");
                Plugin.Audio.Stop("TeamThreat");
            }
            Field.Shapes.Clear(); _known = false; _inside = false; _context = null;
            Escape.Clear(); _cycle = 0; _nextSearch = 0; _hasNearestExit = false;
            Bed.Update(false, 0, 0); _bedWorld = null; _bedDamage = 0; _nextBedSample = _lastBedUpdate = 0;
            _active = false;
            _nextPulse = _nextSample = 0;
        }
    }
}
