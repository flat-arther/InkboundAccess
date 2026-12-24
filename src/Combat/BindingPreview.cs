using InkboundAccess.Exploration;
using System;
using System.Collections.Generic;
using System.Linq;
using InkboundAccess.Buffers;
using FixedPointy;
using HarmonyLib;
using InkboundAccess.Localization;
using InkboundAccess.Screens;
using ShinyShoe;
using ShinyShoe.Ares;
using UnityEngine;
using Data = ShinyShoe.Ares.SharedSOs;
using Outcome = InkboundAccess.Combat.PreviewOutcome;

namespace InkboundAccess.Combat
{
    // Copies completed native simulations; no parallel damage model or retained mutable world data.
    [HarmonyPatch]
    internal static class BindingPreview
    {
        private static readonly PreviewReadout Readout = new PreviewReadout();
        private static readonly BindingReadState Pending = new BindingReadState();
        private static string _lastPosition, _lastDistance, _lastAngle, _lastValidity;
        private static float _nextRead;
        private static readonly BindingSimulation Simulation = new BindingSimulation();
        private static readonly HashSet<int> ImmuneTargets = new HashSet<int>();
        private static BindingAim _immuneAim;
        private static string _announcedAbility;
        private static bool _firstPreview;
        private static AimCoordinates? _walkBaseline;
        private static bool _walkPending;

        private readonly struct AimCoordinates
        {
            internal readonly bool Polar;
            private readonly FixVec2 _delta;
            private readonly double _zeroHeading;

            internal AimCoordinates(FixVec2 delta, double heading, bool polar)
            {
                _delta = delta;
                _zeroHeading = polar && delta == FixVec2.Zero ? heading : 0;
                Polar = polar;
            }

            internal string ReadWalkChanges(AimCoordinates before)
            {
                if (_delta == before._delta && _zeroHeading == before._zeroHeading) return null;
                if (!Polar)
                {
                    _lastPosition = PositionReadout.Describe(_delta);
                    return _lastPosition == PositionReadout.Describe(before._delta) ? null : _lastPosition;
                }
                before.ReadPolar(out var distance, out var angle);
                ReadPolar(out _lastDistance, out _lastAngle);
                return Join(_lastDistance != distance ? _lastDistance : null, _lastAngle != angle ? _lastAngle : null);
            }

            internal void ReadPolar(out string distance, out string angle)
            {
                distance = Loc.T("binding.polar_distance", new { distance = Spatial.Meters(_delta.GetMagnitude().ToFloat()) });
                double heading = _delta == FixVec2.Zero ? _zeroHeading : Math.Atan2(_delta.X.ToFloat(), _delta.Y.ToFloat());
                int bearing = (int)Math.Round(heading * 180 / Math.PI + 360) % 360;
                angle = Loc.T("binding.polar_angle", new
                {
                    bearing, direction = PositionReadout.Direction(Math.Sin(heading), Math.Cos(heading)),
                });
            }
        }

        [HarmonyPostfix, HarmonyPatch(typeof(TargetingSystem), "HandleAbilityActivateEvent")]
        private static void Activated()
        {
            _announcedAbility = null; Pending.PreviewAim = null; _immuneAim = null; Invalidate();
            try { if (NavigationCursor.Aiming) NavigationCursor.FocusForReview(); }
            catch (Exception error) { Plugin.Log.LogError("[buffers:binding-activated] " + error); }
        }

        [HarmonyPostfix, HarmonyPatch(typeof(CombatPreviewSystem), "UpdateTargetingState")]
        private static void RefreshAim(CombatPreviewSystem.Components comps)
        {
            try
            {
                var targeting = comps.targetingSystemRo;
                if (!targeting.GetIsTargeting()) { _immuneAim = null; ImmuneTargets.Clear(); Invalidate(); return; }
                if (NavigationCursor.CursorSettled
                    && (_immuneAim == null || !_immuneAim.Matches(targeting, comps.predictedWorldStateRo)))
                {
                    ImmuneTargets.Clear();
                    foreach (var handle in FindImmuneTargets(targeting.GetEntityHandle(), targeting.GetTargetInfo(),
                        targeting.GetPointerPos(), comps.predictedWorldStateRo, comps.assetLibrary)) ImmuneTargets.Add(handle.Handle);
                    _immuneAim = new BindingAim(targeting, comps.predictedWorldStateRo);
                    if (ModLog.Tracing) ModLog.Trace($"[combat] Settled aim valid={targeting.TargetIsValid}, immune={ImmuneTargets.Count}");
                }
                if (!targeting.TargetIsValid) { Invalidate(); return; }
                if (Simulation.Aim != null && Simulation.Aim.Matches(targeting, comps.predictedWorldStateRo)) return;
                // Do not restart the native debounce timer on every cursor frame: that starves held-arrow previews.
                comps.combatPrediction.TriggerAbilitySimulationUpdate = true;
            }
            catch (Exception e) { Invalidate(); Plugin.Log.LogError($"[binding:refresh] {e}"); }
        }

        [HarmonyPostfix, HarmonyPatch(typeof(CombatPreviewSystem), "TriggerAbilityUpdate")]
        private static void NativeDirty() { _immuneAim = null; Invalidate(); }

        internal static IEnumerable<EntityHandle> FindImmuneTargets(EntityHandle player, Data.TargetInfo.IReadonly info,
            FixVec2 pointer, WorldState.IReadonly world, ShinyShoe.SharedDataLoader.AssetLibrary assets)
        {
            var units = world.GetUnitCombatDBRo();
            var definitions = world.GetScriptableObjectDBRo();
            // Units invulnerable by definition (bombs, gunk) can never become targets; only
            // temporary invulnerability such as boss phase transitions is worth reporting.
            var immune = units.GetUnitsOnTeam(Team.Enemy).Where(unit => units.GetInvulnerable(unit)
                && !units.GetIsDead(unit) && !units.IsPreSpawned(unit) && !units.GetIsDespawned(unit)
                && !units.GetIsUnitSuspended(unit) && UnitCombatDBHelper.GetUnitIsVisible(unit, units)
                && !(CombatEngineHelper.TryGetUnitData(unit, definitions, assets, out var data, expectedToFind: false)
                    && data.GetInvulnerable())).ToList();
            if (immune.Count == 0) return Array.Empty<EntityHandle>();
            // Informational coverage only. Native selection runs in an independent copy;
            // immune units never become valid cast targets or simulated damage recipients.
            var copy = world.CopyTo(new WorldState());
            foreach (var unit in immune)
            {
                copy.GetUnitCombatDB().SetInvulnerable(unit, false);
                copy.GetUnitCombatDB().SetStat(unit, "frNtAO1z", 0);
            }
            var probe = new TargetingSystem.State { EntityHandle = player, TargetInfo = info };
            TargetingSystem.FindAndAddTargets(probe, pointer, copy, copy.GetWorldBoardDBRo());
            return immune.Where(unit => probe.GetTargetUnitHandles().Any(target => target == unit)
                || probe.GetTargetUnitsAffectedByAurasHandles().Any(target => target == unit)).ToArray();
        }

        private static void Invalidate() => Simulation.Clear();

        [HarmonyPostfix, HarmonyPatch(typeof(CombatPreviewSystem), "UpdateTargetingSimulation")]
        private static void Capture(CombatPreviewSystem.Components comps)
        {
            try { Simulation.Capture(comps); }
            catch (Exception e) { Invalidate(); Plugin.Log.LogError($"[binding:capture] {e}"); }
        }

        internal static bool Ready => WorldModel.Available && NavigationCursor.Aiming
            && WorldModel.Application.Targeting.GetPointerPos() == NavigationCursor.Position
            && WorldModel.Application.Targeting.TargetIsValid && Simulation.Aim != null
            && Simulation.Aim.Matches(WorldModel.Application.Targeting, NavigationCursor.World);

        internal static string CastWarning => Ready ? Simulation.Warning : null;

        internal static bool TryCastWarning(out string warning)
        {
            warning = CastWarning;
            if (Ready) return true;
            var app = WorldModel.Application;
            bool disabled = !app.CombatPreviewState.SimulationIsEnabled;
            foreach (var mutator in NavigationCursor.World.GetWorldGenerationDBRo().GetStageMutatorsGuids())
                if (mutator == "3h18v2kY") disabled = true;
            if (!disabled) return false;
            // Native preview exclusions must not make every binding unusable. Still require
            // confirmation on harmful ground, without claiming an unavailable damage estimate.
            var hazards = new List<Message>();
            foreach (var zone in ThreatZones.Collect(NavigationCursor.World, NavigationCursor.Player))
                if (zone.Ground && zone.Intent.Hits)
                    hazards.Add(Message.Raw(IncomingThreats.SourceName(zone.Owner, NavigationCursor.World)));
            if (hazards.Count > 0) warning = Message.Join("\n", hazards.ToArray()).Resolve();
            return true;
        }

        internal static Func<bool> CaptureAim()
        {
            var stamp = new BindingAim(WorldModel.Application.Targeting, NavigationCursor.World);
            return () => WorldModel.Available && NavigationCursor.Aiming
                && stamp.Matches(WorldModel.Application.Targeting, NavigationCursor.World);
        }

        private static Outcome CurrentOutcome(int id)
        {
            if (GameBufferSources.InvulnerableEnemy(new EntityHandle(id), NavigationCursor.World))
                return new Outcome { Immune = true };
            if (Ready && Simulation.Outcomes.TryGetValue(id, out var result)) return result;
            var units = NavigationCursor.World.GetUnitCombatDBRo();
            var handle = new EntityHandle(id);
            if (!units.GetHasEntity(handle)
                || BlightHelper.IsGroundGunk(handle, NavigationCursor.World, WorldModel.Application.AssetLibrary)) return null;
            var health = UnitCombatDBHelper.GetHpEnergyShieldStats(handle, units);
            return new Outcome { Hp = health.hp, MaxHp = health.maxHp, Shield = health.energyShield,
                PercentHealth = GameBufferSources.UsePercentHealth(handle, NavigationCursor.Player, NavigationCursor.World),
                Immune = units.GetInvulnerable(handle) };
        }

        internal static string Individual(int id)
        {
            if (!Ready) return null;
            var result = CurrentOutcome(id);
            return result == null ? null : result.Describe(true);
        }

        internal static string HoverHealth(int id, bool detailed)
        {
            var units = NavigationCursor.World.GetUnitCombatDBRo();
            var handle = new EntityHandle(id);
            if (!units.GetHasEntity(handle)) return null;
            if (GameBufferSources.InvulnerableEnemy(handle, NavigationCursor.World)) return Loc.T("preview.immune");
            var health = UnitCombatDBHelper.GetHpEnergyShieldStats(handle, units);
            var parts = new List<Message>();
            if (units.GetInvulnerable(handle)) parts.Add(Message.Localized(Loc.Table, "preview.immune"));
            if (health.maxHp > 0) parts.Add(HealthReadout.Current(health.hp, health.maxHp,
                GameBufferSources.UsePercentHealth(handle, NavigationCursor.Player, NavigationCursor.World), detailed));
            if (health.energyShield > 0) parts.Add(Message.Localized(Loc.Table, "binding.shield", new { amount = health.energyShield }));
            return Message.Join("\n", parts.ToArray()).Resolve();
        }

        internal static string HoverPreview(int id, bool detailed, bool includeOutcome = true)
        {
            if (GameBufferSources.InvulnerableEnemy(new EntityHandle(id), NavigationCursor.World)) return null;
            if (!includeOutcome || !Ready || !Simulation.Outcomes.TryGetValue(id, out var result)) return null;
            return result.Describe(detailed);
        }

        internal static string Append(string text, int id) => Message.Join("\n", Message.Raw(text),
            Message.Raw(HoverHealth(id, true)), Message.Raw(HoverPreview(id, true))).Resolve();

        internal static void RequestRead(string scannerReadout = null, string scannerIndex = null, int? scannerTargetId = null)
        {
            Pending.Requested = true;
            Pending.ScannerReadout = scannerReadout;
            Pending.ScannerIndex = scannerIndex;
            Pending.ScannerTargetId = scannerTargetId;
        }

        internal static void SilenceCursorRelocation(bool reset = false)
        {
            if (reset) { Readout.Reset(); ResetPosition(); _announcedAbility = null; }
            Invalidate();
            Pending.SpokenRevision = NavigationCursor.CursorRevision;
            Pending.OutcomeRevision = -1;
            Pending.ClearDetails();
            Pending.PreviewAim = null;
            Pending.ClearScanner();
        }
        internal static bool CursorReadPending => Pending.Requested || Pending.SpokenRevision != NavigationCursor.CursorRevision
            || Pending.OutcomeRevision == NavigationCursor.CursorRevision;

        internal static void RequestPreview(bool detailed = false)
        {
            if (!NavigationCursor.Aiming)
            {
                NavigationCursor.Announce(Loc.T("preview.no_binding"));
                return;
            }
            Pending.PreviewAim = new BindingAim(WorldModel.Application.Targeting, NavigationCursor.World);
            Pending.RequestedPreviewDetailed = detailed;
        }

        internal static string PositionText()
        {
            string distance = _lastDistance, angle = _lastAngle;
            try { return CursorPositionLine(true, out _); }
            finally { _lastDistance = distance; _lastAngle = angle; }
        }

        internal static void Tick()
        {
            if (!WorldModel.Available)
            {
                _immuneAim = null; ImmuneTargets.Clear();
                Invalidate(); _announcedAbility = null; Pending.Requested = false; Pending.PreviewAim = null;
                Readout.Reset(); ResetPosition();
                Pending.SpokenRevision = Pending.OutcomeRevision = -1;
                CursorZones.Reset();
                return;
            }
            if (!NavigationCursor.Active) { ResetWalkReadout(); return; }
            var app = WorldModel.Application;
            var targeting = app.Targeting;
            GameText.Localization = app.GetLocalizationRo();
            bool aiming = NavigationCursor.Aiming;
            string ability = aiming ? targeting.AbilityHandle + ":" + targeting.AbilityId + ":" + targeting.CurrentTargetInfoIsMutated
                + ":" + NavigationCursor.World.GetUnitCombatDBRo().GetDynamicTargetingIndex(NavigationCursor.Player) : null;
            if (_announcedAbility != ability)
            {
                _announcedAbility = ability;
                Readout.Reset(); ResetPosition();
                _firstPreview = aiming;
                Pending.SpokenRevision = NavigationCursor.CursorRevision;
                Pending.OutcomeRevision = aiming ? NavigationCursor.CursorRevision : -1;
                if (aiming) NavigationCursor.Announce(Describe());
            }
            if (!aiming) Invalidate();
            var aimPosition = aiming ? new AimCoordinates(NavigationCursor.Position - NavigationCursor.DistanceOrigin,
                NavigationCursor.PolarHeading, NavigationCursor.PolarMode) : default;
            bool walking = aiming && NavigationCursor.World.GetWorldBoardDBRo().GetEntityIsMoving(NavigationCursor.Player);
            if (aiming)
            {
                // Preserve the last resting coordinates while the native board reports movement.
                if (!_walkBaseline.HasValue || _walkBaseline.Value.Polar != aimPosition.Polar)
                    _walkBaseline = aimPosition;
                _walkPending |= walking;
                if (!_walkPending) _walkBaseline = aimPosition;
            }
            bool walkStopped = aiming && _walkPending && !walking;
            if (!NavigationCursor.CursorSettled) return;
            if (aiming && targeting.GetPointerPos() != NavigationCursor.Position) return;
            bool moved = Pending.SpokenRevision != NavigationCursor.CursorRevision;
            bool repeat = Pending.Requested;
            if (moved && !repeat) { Pending.ClearScanner(); }
            bool previewRepeat = Pending.PreviewAim != null && aiming
                && Pending.PreviewAim.Matches(targeting, NavigationCursor.World);
            if (moved && Pending.OutcomeRevision != NavigationCursor.CursorRevision)
            {
                Pending.ClearDetails();
            }
            if (!moved && !repeat && !previewRepeat && !walkStopped && Time.unscaledTime < _nextRead) return;
            Pending.PreviewAim = null;
            if (previewRepeat) Pending.PreviewDetailed = Pending.RequestedPreviewDetailed;
            _nextRead = Time.unscaledTime + .15f;
            Pending.SpokenRevision = NavigationCursor.CursorRevision;
            string position = null;
            bool hasCoordinates = false;
            if (walkStopped && !repeat)
            {
                position = aimPosition.ReadWalkChanges(_walkBaseline.Value);
                hasCoordinates = !string.IsNullOrWhiteSpace(position);
                NavigationCursor.ConsumePolarReadout();
            }
            else if (moved || repeat)
            {
                position = CursorPositionLine(repeat, out hasCoordinates);
                if (!repeat && !NavigationCursor.PolarMode && !NavigationCursor.CursorPositionReadRequired
                    && position == _lastPosition) position = null;
                else if (!NavigationCursor.PolarMode) _lastPosition = position;
                NavigationCursor.ConsumePolarReadout();
                if (walking) _walkBaseline = aimPosition;
            }
            if (walkStopped)
            {
                _walkBaseline = aimPosition;
                _walkPending = false;
            }
            Pending.Requested = false;
            // Orientation is independent of simulation readiness and always queues first.
            bool scannerBrowsing = Pending.ScannerReadout != null;
            if (scannerBrowsing && !aiming) NavigationCursor.Announce(Pending.ScannerReadout);
            else
            {
                if (hasCoordinates && position != null) NavigationCursor.PlayCursorStep();
                NavigationCursor.Announce(position);
            }
            string validity = aiming && !targeting.TargetIsValid
                ? BindingAvailability.Failure(targeting.AbilityHandle) ?? TargetFailure() : null;
            string validityReadout = null;
            if (repeat || previewRepeat || validity != _lastValidity)
                validityReadout = validity;
            _lastValidity = validity;
            string targets = null;
            // The readout behind the spoken targets text; its names need no separate hover readout.
            PreviewReadout spoken = null;
            // Preserve explicit inspection of zones as well as targets while the native preview runs.
            bool fullInspection = repeat || Pending.HoverDetailed;
            bool contentRepeat = repeat || previewRepeat || Pending.OutcomeDetailed;
            bool detailedHover = repeat || (Ready && Pending.HoverDetailed);
            if (aiming && targeting.TargetIsValid)
            {
                if (Ready)
                {
                    spoken = Readout;
                    targets = Targets(contentRepeat);
                    if (Pending.PreviewDetailed)
                    {
                        // Detailed inspection must not replace the automatic short-outcome baseline.
                        spoken = new PreviewReadout();
                        targets = spoken.Read(TargetResults(true, detailed: true), true);
                    }
                    Pending.PreviewDetailed = false;
                    Pending.OutcomeRevision = -1;
                    Pending.OutcomeDetailed = false;
                    _firstPreview = false;
                }
                else
                {
                    Pending.OutcomeRevision = NavigationCursor.CursorRevision;
                    Pending.OutcomeDetailed |= repeat || previewRepeat;
                    if (!app.CombatPreviewState.SimulationIsEnabled
                        || NavigationCursor.World.GetWorldGenerationDBRo().GetStageMutatorsGuids().Any(id => id == "3h18v2kY"))
                    {
                        spoken = Readout;
                        targets = UnavailableTargets(contentRepeat);
                        Pending.PreviewDetailed = false;
                        Pending.OutcomeRevision = -1;
                        Pending.OutcomeDetailed = false;
                    }
                    else
                    {
                        // Do not let hazards/object details get ahead of the matching outgoing results.
                        // A later revision clears these requests before any delayed content is read.
                        Pending.HoverDetailed |= repeat;
                        return;
                    }
                }
            }
            else if (aiming)
            {
                targets = Readout.Read(TargetResults(false)
                    .Where(target => ImmuneTargets.Contains(target.Id)).ToList(), contentRepeat);
                if (Pending.PreviewDetailed)
                    targets = new PreviewReadout().Read(TargetResults(false, detailed: true)
                        .Where(target => ImmuneTargets.Contains(target.Id)).ToList(), true);
                Pending.OutcomeRevision = -1;
                Pending.ClearDetails();
            }
            string zones = (NavigationCursor.Inspecting && NavigationCursor.Position != NavigationCursor.PlayerPosition) || fullInspection
                ? CursorZones.Read(false, force: moved || fullInspection) : null;
            string hover = moved || fullInspection || NavigationCursor.Inspecting
                ? NavigationCursor.HoveredObjectText(detailedHover, named: spoken?.Named) : null;
            bool scannerFallback = scannerBrowsing && aiming
                && (!targeting.TargetIsValid || !Pending.ScannerTargetId.HasValue || spoken?.Named.Contains(Pending.ScannerTargetId.Value) != true);
            if (scannerBrowsing && (!aiming || scannerFallback) && NavigationCursor.Hit()?.Id == Pending.ScannerTargetId) hover = null;
            Pending.HoverDetailed = false;
            NavigationCursor.Announce(Message.Join("\n", Message.Raw(targets),
                Message.Raw(validityReadout), Message.Raw(zones), Message.Raw(scannerFallback ? Pending.ScannerReadout : null), Message.Raw(hover),
                Message.Raw(aiming && !scannerFallback ? Pending.ScannerIndex : null)).Resolve());
            Pending.ClearScanner();
        }

        private static void ResetPosition()
        {
            ResetWalkReadout();
            _lastPosition = _lastDistance = _lastAngle = _lastValidity = null;
            Pending.ClearDetails();
            Pending.ClearScanner();
        }

        internal static void ResetWalkReadout()
        {
            _walkBaseline = null;
            _walkPending = false;
        }

        private static string CursorPositionLine(bool detailed, out bool hasCoordinates)
        {
            bool aiming = NavigationCursor.Aiming;
            var delta = NavigationCursor.Position - NavigationCursor.DistanceOrigin;
            var position = NavigationCursor.PolarMode
                ? PolarPositionLine(detailed || _firstPreview, forceRepeat: detailed)
                : PositionReadout.Describe(delta);
            hasCoordinates = !string.IsNullOrWhiteSpace(position);
            return Message.Join("\n", Message.Raw(position),
                aiming ? Message.MaybeRaw(BindingEdge.Readout(detailed)) : null,
                !aiming && MovementAnchor.OutOfRange(NavigationCursor.World, NavigationCursor.Player, NavigationCursor.Position)
                    ? Message.Raw(Loc.T("nav.not_enough_movement")) : null).Resolve();
        }

        private static string PolarPositionLine(bool full, bool forceRepeat = false)
        {
            var origin = NavigationCursor.DistanceOrigin;
            var delta = NavigationCursor.Position - origin;
            // Turning around a remote caster can change both coordinates relative to the character.
            int changed = full || NavigationCursor.PolarReadout == 0 || origin != NavigationCursor.CastingOrigin
                ? 3 : NavigationCursor.PolarReadout;
            new AimCoordinates(delta, NavigationCursor.PolarHeading, polar: true).ReadPolar(out var distance, out var angle);
            bool repeat = Pending.Requested || forceRepeat;
            string readDistance = (changed & 1) != 0 && (repeat || distance != _lastDistance) ? distance : null;
            string readAngle = (changed & 2) != 0 && (repeat || angle != _lastAngle) ? angle : null;
            _lastDistance = distance; _lastAngle = angle;
            return Join(readDistance, readAngle);
        }

        internal static string Describe()
        {
            var app = WorldModel.Application;
            var targeting = app.Targeting;
            AbilityDBHelper.TryGetAbilityInUse(NavigationCursor.Player, targeting.AbilityHandle,
                NavigationCursor.World.GetAbilityDBRo(), app.AssetLibrary, out var data);
            var info = targeting.GetTargetInfo();
            bool critical = NavigationCursor.World.GetAbilityDBRo().TryGetAbilityInUseWillCrit(NavigationCursor.Player,
                targeting.AbilityHandle, out var charged) && charged;
            // A casting totem is named in the shape line itself.
            var parts = new List<string> { GameText.BindingName(GameText.Key(data.NameKey), critical), Shape(info) };
            if (info.TryGetRequiredStatusEffect(out var status))
                parts.Add(Loc.T("binding.requires", new { name = GameText.Key(status.NameKey) }));
            if (info.SecondaryTargetAbility != null)
                parts.Add(AdditionalShape(info));
            return Message.Join("\n", parts.Select(part => Message.Raw(part)).ToArray()).Resolve();
        }

        private static string AdditionalShape(Data.TargetInfo.IReadonly info)
        {
            // Match TargetingSystem.FindAndAddTargets and TargetSelector.FindTargetPosition: the follow-up
            // is positioned at the first unit a projectile or selection hits, otherwise at the first
            // shape's end point. Follow-on lines and projectiles continue past that point.
            var extra = info.SecondaryTargetAbility.GetTargetInfo();
            var extraMode = extra.GetRangeMode();
            bool past = extraMode == RangeMode.SecondarySkillshot || extraMode == RangeMode.SecondaryStraightLine;
            string anchor;
            switch (info.GetRangeMode())
            {
                case RangeMode.SkillShot: anchor = "impact"; break;
                case RangeMode.SelectUnit: anchor = "target"; break;
                case RangeMode.StraightLine:
                case RangeMode.StraightLineVariableRange: anchor = "line_end"; break;
                case RangeMode.RadialDistance: anchor = "cursor"; break;
                case RangeMode.SelfImmediate:
                case RangeMode.TeamImmediate: anchor = past ? null : "caster"; break;
                case RangeMode.TotemRadialDistance: anchor = past ? null : "totem"; break;
                default: anchor = null; break;
            }
            string shape = Shape(extra, followUp: true);
            // A totem-aura secondary only previews where the moved totem's aura will sit; the cast
            // applies nothing there (TargetingSystem.FindAndAddTargets fills the aura highlight set).
            if (extra.IsTotemAura && (extra.TryGetCastFromTotemType(out var totem) || info.TryGetCastFromTotemType(out totem)))
                return Loc.T(anchor == "line_end" ? "binding.totem_aura_line_end" : "binding.totem_aura",
                    new { totem = WorldObjectNames.Totem(totem), shape });
            string key = anchor == null ? "binding.additional" : "binding." + (past ? "past_" : "at_") + anchor;
            return Loc.T(key, new { shape });
        }

        private static string Shape(Data.TargetInfo.IReadonly info, bool followUp = false) => ShapeFor(info,
            NavigationCursor.World.GetUnitCombatDBRo().GetDynamicTargetingIndex(NavigationCursor.Player), own: true, followUp: followUp);

        internal static string ShapeFor(Data.TargetInfo.IReadonly info, int dynamicIndex, bool own = false, bool followUp = false)
        {
            return WorldModel.Available
                ? ShapeForOwner(info, dynamicIndex, NavigationCursor.World, NavigationCursor.Player, WorldModel.Application.Targeting.GetPointerPos(), own, followUp)
                : ShapeForOwner(info, dynamicIndex, null, default, default, own, followUp);
        }

        internal static string ShapeForOwner(Data.TargetInfo.IReadonly info, int dynamicIndex, WorldState.IReadonly world,
            EntityHandle owner, FixVec2 target, bool own = false, bool followUp = false)
        {
            var zone = ZoneShapeText.Targeting(info, dynamicIndex, world: world, owner: owner, target: target, own: own, followUp: followUp);
            if (zone != null) return zone;
            string origin = own && !followUp ? ZoneShapeText.Origin(info) : null;
            var culture = System.Globalization.CultureInfo.CurrentCulture;
            double min = info.GetRangeRo().GetMinRange().ToFloat();
            string range = info.GetRangeRo().GetMaxRange().ToFloat().ToString("0.#", culture);
            string minimum = min.ToString("0.#", culture);
            string length = (info.GetRangeRo().GetMaxRange().ToFloat() - min).ToString("0.#", culture);
            // Alignment is relative to the caster, so it only names allies/enemies for the player's own bindings.
            var alignment = info.GetTeamAlignment();
            string kind = Loc.T("binding.kind." + (!own ? "unit" : alignment == TeamAlignment.Friendly ? "ally"
                : alignment == TeamAlignment.Opponent ? "enemy" : "unit"));
            var args = new
            {
                range, length, min = minimum, kind, origin, bounces = info.NumBounces, bounceRange = Spatial.Meters(info.BounceDistance.ToFloat()),
            };
            var parts = new List<Message>();
            bool span = min > 0;
            switch (info.GetRangeMode())
            {
                case RangeMode.SelectUnit:
                    // Selection range is measured from the caster.
                    parts.Add(Text(info.GetDoesIgnoreRange() ? "binding.shape.unit_unlimited"
                        : (span ? "binding.shape.unit_span" : "binding.shape.unit") + (own ? "_you" : ""), args));
                    span = false; break;
                case RangeMode.Bounce_PlayerOnly:
                case RangeMode.Spread_PlayerOnly:
                {
                    // The first projectile is fixed length; a minimum range leaves a gap before it.
                    string kindKey = info.GetRangeMode() == RangeMode.Bounce_PlayerOnly ? "bounce" : "spread";
                    parts.Add(Text("binding.shape." + kindKey + (origin != null ? "_from" : ""), args));
                    ZoneShapeText.AddGap(parts, min);
                    parts.Add(Text("binding.shape." + kindKey + "s", args));
                    span = false; break;
                }
                case RangeMode.SelfImmediate: parts.Add(Text("binding.shape.self", args)); break;
                case RangeMode.TeamImmediate: parts.Add(Text("binding.shape.team", args)); break;
                case RangeMode.DirectUnit:
                    parts.Add(Text("binding.shape.direct" + (own ? "_you" : "_caster") + (span ? "_span" : ""), args));
                    span = false; break;
                case RangeMode.DirectUnitIgnoreRange: parts.Add(Text("binding.shape.every", args)); break;
                case RangeMode.PathDistance: parts.Add(Text("binding.shape.path", args)); break;
                default: parts.Add(Text("binding.shape.none", args)); break;
            }
            if (span) parts.Add(Text("zone.minimum", args));
            return Message.Join("\n", parts.ToArray()).Resolve();
        }

        private static Message Text(string key, object args) => Message.Raw(Loc.T(key, args));

        internal static string TargetFailure()
        {
            var app = WorldModel.Application;
            GameText.Localization = app.GetLocalizationRo();
            var targeting = app.Targeting;
            var world = NavigationCursor.World;
            var info = targeting.GetTargetInfo();
            var player = NavigationCursor.Player;
            var totems = world.GetTotemDBRo();
            if (!TotemHelper.TryGetCasterOrTotemEntityHandle(info, player, totems, out var caster) || caster.IsInvalid)
                return info.TryGetCastFromTotemType(out var missing)
                    ? Loc.T("binding.totem_missing", new { name = WorldObjectNames.Totem(missing) })
                    : Loc.T("binding.origin_missing");
            if (info.GetRangeMode().IsTotemTypeSupported() && info.TryGetCastFromTotemType(out var totem)
                && !TotemHelper.CanUseTotem(player, caster, totems, world.GetUnitCombatDBRo(), world.GetCombatZoneDBRo()))
                return Loc.T("binding.totem_unavailable", new { name = WorldObjectNames.Totem(totem) });
            var pointer = targeting.GetPointerPos();
            var effective = TargetSelector.FindTargetPosition(player, info, pointer, world, world.GetWorldBoardDBRo(), totems);
            if (!TargetSelector.IsValid(player, info, pointer, world) || !TargetSelector.IsValid(player, info, effective, world))
            {
                if (info.GetRangeMode() == RangeMode.RadialDistance)
                {
                    var origin = world.GetWorldBoardDBRo().GetEntityPosition(caster);
                    var distance = (pointer - origin).GetMagnitude();
                    if (distance > info.GetRangeRo().GetMaxRange()) return Loc.T("binding.too_far");
                    if (distance < info.GetRangeRo().GetMinRange()) return Loc.T("binding.too_close");
                }
                if (info.RequiresTarget || info.GetRangeMode() == RangeMode.SelectUnit || info.TryGetRequiredStatusEffect(out var _))
                    return info.GetInvalidTargetNotif(app.GetLocalizationRo());
                return Loc.T("binding.invalid");
            }
            if (AbilityDBHelper.TryGetAbilityInUse(player, targeting.AbilityHandle, world.GetAbilityDBRo(), app.AssetLibrary, out var data)
                && data.GetCheckTargetPositionValidity()
                && !app.GetWorldClientRo().GetNavigationRo().GetClosestPointOnNavMesh(effective, Fix.Zero, out var unused))
                return Loc.T("binding.unwalkable_target");
            return Loc.T("binding.invalid");
        }

        private static List<PreviewReadout.Target> TargetResults(bool available, bool detailed = false)
        {
            var targeting = WorldModel.Application.Targeting;
            var ids = new HashSet<int>(targeting.GetTargetUnitHandles().Select(h => h.Handle));
            foreach (var handle in targeting.GetTargetUnitsAffectedByAurasHandles()) ids.Add(handle.Handle);
            var nativeIds = new HashSet<int>(ids);
            // Units only inside a moved totem's aura are highlighted natively but receive nothing
            // from the cast itself (the engine never applies a totem-aura secondary).
            var auraOnly = new HashSet<int>(targeting.GetTargetUnitsAffectedByAurasHandles().Select(h => h.Handle));
            auraOnly.ExceptWith(targeting.GetTargetUnitHandles().Select(h => h.Handle));
            // Native selection covers the binding's whole alignment; drop units no unlocked action applies to.
            ids.RemoveWhere(id => !auraOnly.Contains(id) && !BindingTargets.ActionReaches(new EntityHandle(id)));
            nativeIds.IntersectWith(ids);
            if (_immuneAim != null && _immuneAim.Matches(targeting, NavigationCursor.World)) ids.UnionWith(ImmuneTargets);
            if (available) foreach (int id in Simulation.Outcomes.Keys) ids.Add(id);
            var world = NavigationCursor.World;
            var board = world.GetWorldBoardDBRo();
            var units = world.GetUnitCombatDBRo();
            var player = NavigationCursor.Player;
            var info = targeting.GetTargetInfo();
            var impact = targeting.GetPointerPos();
            int? primary = null;
            if (targeting.TargetIsValid)
            {
                impact = TargetSelector.FindTargetPosition(player, info, impact, world, board, world.GetTotemDBRo());
                // FindAndAddTargets merges the secondary area into the same set.
                // Recover the unit it used as the centre before that expansion.
                var mode = info.GetRangeMode();
                if (mode == RangeMode.SelectUnit || mode == RangeMode.SkillShot
                    || mode == RangeMode.Bounce_PlayerOnly || mode == RangeMode.Spread_PlayerOnly)
                {
                    var direct = new List<EntityHandle>();
                    TargetSelector.Select(player, Team.Friendly, info, false, impact, world, direct);
                    if (direct.Count > 0)
                    {
                        var hit = direct[0];
                        primary = hit.Handle;
                        impact = board.GetEntityPosition(hit);
                    }
                }
            }
            var result = new List<PreviewReadout.Target>();
            foreach (var item in WorldModel.Collect(out var unused).OrderBy(i => i.Id))
            {
                if (item.IsZone || item.In("combat.ground") || item.In("combat.blight")) continue;
                if (!ids.Contains(item.Id)) continue;
                AddTargetResult(item.Id, item.Name);
            }
            int local = player.Handle;
            if (ids.Contains(local) && !result.Any(t => t.Id == local))
                AddTargetResult(local, Loc.T("binding.you"));
            return result;

            void AddTargetResult(int id, string name)
            {
                bool nativeTarget = nativeIds.Contains(id);
                bool aura = auraOnly.Contains(id);
                var outcome = CurrentOutcome(id) ?? new Outcome();
                if (available && outcome.Consequences.Count > 0)
                {
                    result.Add(new PreviewReadout.Target { Id = id, Key = "reaction:" + id,
                        Name = name, Membership = false, Priority = -1, Result = outcome.DescribeConsequences(detailed) });
                    if (!nativeTarget && !outcome.HasBindingEffect) return;
                }
                if (available && primary.HasValue && id != primary && !aura && !outcome.Immune
                    && !outcome.HasBindingEffect && !outcome.Kills && !outcome.Despawns && !outcome.ShieldChanged) return;
                var target = new PreviewReadout.Target { Id = id, Name = name,
                    Result = available || (outcome.Immune && ImmuneTargets.Contains(id))
                        ? outcome.Describe(detailed, includeConsequences: false, empty: aura ? "preview.in_aura" : "preview.affects")
                        : Loc.T(aura ? "preview.in_aura" : "preview.unavailable") };
                var handle = new EntityHandle(id);
                bool friendly = id == player.Handle || units.GetHasEntity(handle) && units.GetTeam(handle).HasFlag(Team.Friendly);
                float distance = board.GetHasEntity(handle)
                    ? (board.GetEntityPosition(handle) - impact).ToVector2().sqrMagnitude : float.MaxValue;
                target.SetBindingOrder(id == primary, nativeTarget, friendly, outcome.Immune, distance);
                result.Add(target);
            }
        }

        private static string Targets(bool detailed) => Readout.Read(TargetResults(true), detailed);
        private static string UnavailableTargets(bool detailed) => Readout.Read(TargetResults(false), detailed);

        private static string Join(string first, string second) => Message.Join("\n", Message.Raw(first), Message.Raw(second)).Resolve();
    }
}
