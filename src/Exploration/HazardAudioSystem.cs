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
using Point = InkboundAccess.Exploration.ZoneBoundary.Point;

namespace InkboundAccess.Exploration
{
    internal enum HazardAudioMode { Disabled, Pulse, Tones, Nearest }

    // Union guidance with serialized per-source transitions. All calls run on Unity's thread.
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
        private static readonly HazardTransitions Transitions = new HazardTransitions();
        private static readonly HashSet<string> Coverage = new HashSet<string>();
        // Friendly aura coverage at the listening point, and what has already sounded.
        private static readonly HashSet<string> AuraCoverage = new HashSet<string>(StringComparer.Ordinal);
        private static readonly SortedSet<string> AuraHeard = new SortedSet<string>(StringComparer.Ordinal);
        private static bool _auraKnown;
        private static WorldState _bedWorld;
        private static int _bedDamage;
        private static float _nextBedSample, _lastBedUpdate;
        private static ConfigEntry<bool> _enabled, _ground, _bed, _stackedTransitions;
        private static ConfigEntry<HazardAudioMode> _outsideMode, _insideMode;
        private static ConfigEntry<float> _range, _volume, _nearPeriod, _farPeriod, _bedVolume, _outsideGuidanceVolume, _insideGuidanceVolume,
            _exitPeriod, _roundGap, _transitionVolume;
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
            _bed = config.Bind("Hazard audio", "InsideBed", true, "Play a wide, low thrum inside danger, rising in pitch with estimated area damage, independently of guidance mode.");
            _stackedTransitions = config.Bind("Hazard audio", "StackedTransitions", true, "Play an entry/leave sound for each hazard entered or left, with pitch following the overlap count. Disable to hear a sound only when entering danger or leaving all hazards.");
            _transitionVolume = Number(config, "TransitionVolume", .5f, 0, 1);
            _range = config.Bind("Hazard audio", "Range", 15f, new ConfigDescription("Hazard detection and clearance range in meters. Exit surveys cover up to 15 meters.", new AcceptableValueRange<float>(.5f, 40)));
            _volume = config.Bind("Hazard audio", "Volume", 1f, new ConfigDescription("Overall hazard audio volume.", new AcceptableValueRange<float>(0, 1)));
            // Seed both relative levels from the former shared guidance level, then drop it.
            var legacyGuidance = config.Bind("Hazard audio", "GuidanceVolume", 1f, "Legacy shared guidance volume.");
            float guidance = Mathf.Clamp01(legacyGuidance.Value);
            config.Remove(legacyGuidance.Definition);
            _outsideGuidanceVolume = Number(config, "OutsideGuidanceVolume", 1, 0, 1);
            _insideGuidanceVolume = Number(config, "InsideGuidanceVolume", 1, 0, 1);
            // Only a changed legacy level needs carrying over; defaults stay at full for Reset settings.
            if (guidance != 1) _outsideGuidanceVolume.Value = _insideGuidanceVolume.Value = guidance;
            config.Save();
            _bedVolume = Number(config, "BedVolume", .4f, 0, 1);
            _exitPeriod = Number(config, "ExitPulsePeriod", .2f, .1f, 2);
            _roundGap = Number(config, "ExitRoundGap", .35f, 0, 3);
            _nearPeriod = config.Bind("Hazard audio", "NearPeriod", .2f, new ConfigDescription("Pulse interval near a danger boundary, in seconds.", new AcceptableValueRange<float>(.15f, 2)));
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

        // Describe only the sounds that are switched on. Previews follow the text about them.
        internal static List<Screens.TutorialRow> TutorialRows()
        {
            var rows = new List<Screens.TutorialRow>();
            var keys = new { hazardToggle = Screens.TutorialText.Binding("HazardAudioToggle") };
            void Text(string key) => rows.AddRange(Screens.TutorialRow.Text(Loc.T("tutorial.hazard." + key, keys)));
            void Sound(string id, Func<Screens.PreviewTone[]> tones) => rows.Add(Screens.TutorialRow.Sound(id, tones));
            void Cue(string id, string cue, Func<float> volume, float pitch = 1) =>
                Sound(id, () => new[] { new Screens.PreviewTone { Cue = cue, Volume = _volume.Value * volume(), Pitch = pitch } });
            // North, south, east, then west. Even the buzz finishes within its step at the low south pitch.
            void Pulses(string id, string cue) => Sound(id, () => Screens.SoundPreview.Sequence(.5f, Directions.Select((direction, i) =>
                new Screens.PreviewTone { Cue = cue, Volume = .7f * _volume.Value * _insideGuidanceVolume.Value, Pan = Pans[i],
                    Pitch = (float)Math.Pow(2, direction.Z) })));
            if (_enabled?.Value != true) { Text("off"); return rows; }

            if (_outsideMode.Value != HazardAudioMode.Disabled)
            {
                Text("outside." + _outsideMode.Value);
                if (_outsideMode.Value == HazardAudioMode.Tones)
                    Sound("Sizzles", () => Screens.SoundPreview.Sequence(.8f, Tones.Take(4).Select((cue, i) =>
                        new Screens.PreviewTone { Cue = cue, Volume = _volume.Value * _outsideGuidanceVolume.Value, Pan = Pans[i] })));
                else Cue("HazardZone", "HazardZone", () => _outsideGuidanceVolume.Value);
            }
            if (_bed.Value)
            {
                Text(_outsideMode.Value == HazardAudioMode.Tones ? "bed_sizzles" : "bed");
                Sound("Thrum", () => new[] { 4, 5 }.Select(i => new Screens.PreviewTone
                {
                    Cue = Tones[i], Volume = _volume.Value * _bedVolume.Value, Pan = i == 4 ? -.5f : .5f
                }).ToArray());
            }
            if (_insideMode.Value != HazardAudioMode.Disabled)
            {
                Text("inside." + _insideMode.Value);
                Pulses("Pulses", "HazardExitPointer");
                Text("inside.commit");
                Pulses("BuzzPulses", "HazardExitCommitWarning");
            }
            bool stacked = _stackedTransitions.Value;
            Text(stacked ? "transitions.stacked" : "transitions.combined");
            // When stacked, HazardTransitions raises the pitch one step for the first area.
            Cue("EnterArea", "HazardEnter", () => _transitionVolume.Value, stacked ? (float)Math.Pow(2, 1 / 6.0) : 1);
            Cue("LeaveArea", "HazardLeave", () => _transitionVolume.Value);
            Text("notes");
            return rows;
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
                    || WorldEngineHelper.GetTurnPhase(world, local) != TurnPhase.PlayerTurn
                    // Prediction can reach PlayerTurn while real turn setup is still being presented.
                    || !Combat.TurnStatus.PlayerTurnReady(world, local))
                { Reset(); return; }
                if (!world.GetCombatZoneDBRo().TryGetCombatStateRo(combatZone, out var combat)) { Reset(); return; }
                string context = world.GetWorldGenerationDBRo().GetStageGuid() + ":" + local.Handle + ":" + combatZone.Handle
                    + ":" + combat.GetTurnPhaseStateMachineRo().GetCurrentTurn()
                    + ":" + NavigationCursor.FollowCursor;
                if (context != _context) { Reset(); _context = context; }
                _active = true;
                if (Time.unscaledTime < _nextSample) { PlayTransition(); return; }
                _nextSample = Time.unscaledTime + SimUpdateRate.UpdateRate;
                var center = NavigationCursor.AudioCenter;
                var point = new Point(center.X.ToFloat(), center.Y.ToFloat());
                CollectField(world, local, center, Field, _stackedTransitions.Value ? Coverage : null);
                CollectFriendlyAuras(world, local, center);
                bool inside = Field.Contains(point);
                if ((!_known && inside) || (_known && inside != _inside))
                {
                    StopPulse(); Escape.Clear(); _cycle = 0; _nextSearch = _nextPulse = 0;
                    if (!_stackedTransitions.Value)
                    {
                        Plugin.Audio.Stop(inside ? "HazardLeave" : "HazardEnter");
                        string cue = inside ? "HazardEnter" : "HazardLeave";
                        Plugin.Audio.SetVolume(cue, _volume.Value * _transitionVolume.Value);
                        Plugin.Audio.Play(cue);
                    }
                }
                _known = true; _inside = inside;
                if (_stackedTransitions.Value) Transitions.Update(Coverage);
                PlayTransition();
                UpdateBed(inside, center, local);
                var mode = inside ? _insideMode.Value : _outsideMode.Value;
                using var navigation = mode == HazardAudioMode.Tones || (inside && (mode == HazardAudioMode.Pulse || mode == HazardAudioMode.Nearest))
                    ? new HazardNavigation(world, local, combatZone) : null;
                for (int i = 0; i < 4; i++)
                {
                    float gain = 0;
                    if (!inside && mode == HazardAudioMode.Tones)
                    {
                        float distance = (float)Field.ApproachDistance(point, Directions[i], _range.Value,
                            navigation.OnMesh, navigation.Link);
                        float t = Mathf.Clamp01(distance / _range.Value);
                        gain = (1 - t) * (1 - t);
                        gain *= _volume.Value * _outsideGuidanceVolume.Value;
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
                    Plugin.Audio.SetVolume("HazardZone", gain * _volume.Value * _outsideGuidanceVolume.Value);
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
            PlayPointer(delta, NeedsCommitWarning(point, exit.Destination, navigation));
            _cycle++;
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
            PlayPointer(_nearestExit - point, NeedsCommitWarning(point, _nearestExit, navigation));
        }

        private static bool NeedsCommitWarning(Point origin, Point destination, HazardNavigation navigation)
            => !navigation.AllowedAfterCommit(destination, origin)
                && !Field.TryClosestClear(origin, 15, p => navigation.AllowedAfterCommit(p, origin), out _);

        private static void PlayPointer(Point delta, bool commitWarning)
        {
            double length = ZoneBoundary.Length(delta);
            if (length < .001) return;
            string cue = commitWarning ? "HazardExitCommitWarning" : "HazardExitPointer";
            float pitch = (float)Math.Pow(2, delta.Z / length);
            // The warning's complete premixed buzzer must finish even at the low south pitch.
            _nextPulse = Time.unscaledTime + Math.Max(_exitPeriod.Value, commitWarning ? .22f / pitch + .025f : 0);
            Plugin.Audio.Stop(commitWarning ? "HazardExitPointer" : "HazardExitCommitWarning");
            Plugin.Audio.SetVolume(cue, .7f * _volume.Value * _insideGuidanceVolume.Value);
            _pulseActive = Plugin.Audio.Play(cue, new PlaybackOptions {
                Pan = (float)(delta.X / length), Pitch = pitch });
        }

        private static void PlayTransition()
        {
            // Let the original 150 ms cues and aura chimes finish rather than cutting off queued notes.
            if (Plugin.Audio.IsPlaying("HazardEnter") || Plugin.Audio.IsPlaying("HazardLeave")
                || Plugin.Audio.IsPlaying("AuraEnter") || Plugin.Audio.IsPlaying("AuraLeave")) return;
            if (_stackedTransitions.Value && Transitions.TryNext(Time.unscaledTime, out bool entering, out float pitch))
            {
                string cue = entering ? "HazardEnter" : "HazardLeave";
                Plugin.Audio.SetVolume(cue, _volume.Value * _transitionVolume.Value);
                Plugin.Audio.Play(cue, new PlaybackOptions { Pitch = pitch });
                return;
            }
            PlayAuraTransition();
        }

        private static void CollectFriendlyAuras(WorldState.IReadonly world, EntityHandle local, FixVec2 center)
        {
            AuraCoverage.Clear();
            // One identity per totem: its auras share one radius and should chime once.
            foreach (var aura in Combat.AuraZones.Collect(world, local))
                if (!aura.Hostile && Combat.AuraZones.Covers(aura, local, world, center))
                    AuraCoverage.Add("totem:" + aura.Owner.Handle);
            // A fresh context starts silent; only later crossings chime.
            if (!_auraKnown) { AuraHeard.Clear(); AuraHeard.UnionWith(AuraCoverage); _auraKnown = true; }
        }

        private static void PlayAuraTransition()
        {
            string changed = null;
            foreach (string key in AuraHeard)
                if (!AuraCoverage.Contains(key)) { changed = key; break; }
            bool entering = changed == null;
            if (entering)
                foreach (string key in AuraCoverage)
                    if (!AuraHeard.Contains(key)) { changed = key; break; }
            if (changed == null) return;
            if (entering) AuraHeard.Add(changed); else AuraHeard.Remove(changed);
            string cue = entering ? "AuraEnter" : "AuraLeave";
            Plugin.Audio.SetVolume(cue, _volume.Value * _transitionVolume.Value);
            Plugin.Audio.Play(cue);
        }

        // Shared by the audio and the Space readout, so both describe the same danger union.
        internal static void CollectField(WorldState.IReadonly world, EntityHandle local, FixVec2 position,
            HazardField field, HashSet<string> coverage, bool includeBandLayers = false)
        {
            field.Clear();
            coverage?.Clear();
            var point = new Point(position.X.ToFloat(), position.Y.ToFloat());
            int group = 0;
            void Close(int start, string key, Combat.ThreatZones.Zone threat = null)
            {
                for (int i = start; i < field.Shapes.Count; i++) field.Groups.Add(group);
                group++;
                for (int i = start; coverage != null && i < field.Shapes.Count; i++)
                    if (field.Shapes[i].Contains(point))
                    {
                        int band = threat == null ? 0 : Combat.ThreatZones.DamageBand(threat, world, local, position);
                        if (band == 0) coverage.Add(key);
                        else
                        {
                            int count = threat.Intent.Ability.GetTargetInfo().NumSegments;
                            for (int layer = band; layer <= count; layer++)
                                coverage.Add(Combat.ThreatZones.TransitionKey(threat, layer));
                        }
                        break;
                    }
            }
            foreach (var threat in Combat.ThreatZones.Collect(world, local))
                if (!threat.TeamWide && (!threat.Ground || _ground.Value))
                {
                    int start = field.Shapes.Count;
                    TelegraphBoundary.AddFootprint(world, threat.Owner, local,
                        threat.Intent.Ability.GetTargetInfo(), threat.Shape, field.Shapes);
                    // Expanded footprints can contain several shapes but remain one hazard.
                    Close(start, "threat:" + threat.Owner.Handle, threat);
                    if (includeBandLayers && field.Shapes.Count == start + 1)
                    {
                        Combat.ThreatZones.AddDamageBandLayers(threat, world, local, field.Shapes[start], field.Shapes);
                        for (int i = start + 1; i < field.Shapes.Count; i++) field.Groups.Add(group++);
                    }
                }
            foreach (var aura in Combat.AuraZones.Collect(world, local))
                if (aura.Hostile)
                {
                    int start = field.Shapes.Count;
                    HazardFootprint.Add(aura.Shape, world.GetUnitCombatDBRo().GetTargetingRadius(local).ToFloat(), field.Shapes);
                    Close(start, aura.Key);
                }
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
            Plugin.Audio.Stop("HazardZone"); Plugin.Audio.Stop("HazardExitPointer");
            Plugin.Audio.Stop("HazardExitCommitWarning"); _pulseActive = false;
        }

        internal static void Reset()
        {
            if (!_active) return;
            if (Plugin.Audio != null)
            {
                for (int i = 0; i < Tones.Length; i++) { Plugin.Audio.Stop(Tones[i]); Applied[i] = AppliedPitch[i] = -1; }
                StopPulse();
                Plugin.Audio.Stop("HazardEnter"); Plugin.Audio.Stop("HazardLeave");
                Plugin.Audio.Stop("AuraEnter"); Plugin.Audio.Stop("AuraLeave");
                Plugin.Audio.Stop("TeamThreat");
            }
            Field.Clear(); _known = false; _inside = false; _context = null;
            Coverage.Clear(); Transitions.Clear();
            AuraCoverage.Clear(); AuraHeard.Clear(); _auraKnown = false;
            Escape.Clear(); _cycle = 0; _nextSearch = 0; _hasNearestExit = false;
            Bed.Update(false, 0, 0); _bedWorld = null; _bedDamage = 0; _nextBedSample = _lastBedUpdate = 0;
            _active = false;
            _nextPulse = _nextSample = 0;
        }
    }
}
