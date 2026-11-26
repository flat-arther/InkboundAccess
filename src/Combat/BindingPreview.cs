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
using StatusOutcome = InkboundAccess.Combat.PreviewStatus;

namespace InkboundAccess.Combat
{
    // Copies completed native simulations; no parallel damage model or retained mutable world data.
    [HarmonyPatch]
    internal static class BindingPreview
    {
        private static readonly PreviewReadout Readout = new PreviewReadout();
        private static string _lastPosition, _lastDistance, _lastAngle, _lastValidity;
        private static float _nextRead;
        private static bool _pendingHoverDetailed;
        private static readonly Dictionary<int, Outcome> Outcomes = new Dictionary<int, Outcome>();
        private static readonly HashSet<int> ImmuneTargets = new HashSet<int>();
        private static AimStamp _immuneAim;
        private static AimStamp _simulationAim;
        private static string _announcedAbility;
        private static int _spokenRevision = -1, _pendingOutcomeRevision = -1;
        private static bool _readRequested;
        private static string _scannerReadout, _scannerIndex;
        private static int? _scannerTargetId;
        private static AimStamp _previewRequested;
        private static bool _pendingPreviewDetailed;
        private static bool _previewDetailed;
        private static bool _pendingOutcomeDetailed;
        private static bool _firstPreview;
        private static string _castWarning;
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
                    _lastPosition = PositionReadout.Describe(_delta, gridAiming: true);
                    return _lastPosition == PositionReadout.Describe(before._delta, gridAiming: true) ? null : _lastPosition;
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
        private static void Activated() { _announcedAbility = null; _previewRequested = null; _immuneAim = null; Invalidate(); }

        private sealed class AimStamp
        {
            private readonly int _ability, _player, _index;
            private readonly string _id, _stage;
            private readonly int _turn;
            private readonly EntityHandle _zone;
            private readonly EntityHandle _caster;
            private readonly FixVec2 _pointer, _origin;
            private readonly Data.TargetInfo.IReadonly _info;

            internal AimStamp(TargetingSystem.State.IReadonly targeting, WorldState.IReadonly world)
            {
                var player = targeting.GetEntityHandle();
                _ability = targeting.AbilityHandle.RawInt;
                _player = player.Handle;
                _id = targeting.AbilityId;
                _stage = world.GetWorldGenerationDBRo().GetStageGuid();
                _zone = world.GetUnitCombatDBRo().GetCombatZoneEntityHandle(player);
                _turn = world.GetCombatZoneDBRo().TryGetCombatStateRo(_zone, out var combat)
                    ? combat.GetTurnPhaseStateMachineRo().GetCurrentTurn() : -1;
                _info = targeting.GetTargetInfo();
                TotemHelper.TryGetCasterOrTotemEntityHandle(_info, player, world.GetTotemDBRo(), out _caster);
                _pointer = targeting.GetPointerPos();
                _origin = _caster.IsValid ? world.GetWorldBoardDBRo().GetEntityPosition(_caster) : FixVec2.Zero;
                _index = world.GetUnitCombatDBRo().GetDynamicTargetingIndex(player);
            }

            internal bool Matches(TargetingSystem.State.IReadonly targeting, WorldState.IReadonly world)
            {
                if (_ability != targeting.AbilityHandle.RawInt || _id != targeting.AbilityId
                    || _player != targeting.GetEntityHandle().Handle || _pointer != targeting.GetPointerPos()
                    || !ReferenceEquals(_info, targeting.GetTargetInfo())
                    || _stage != world.GetWorldGenerationDBRo().GetStageGuid()) return false;
                if (_zone != world.GetUnitCombatDBRo().GetCombatZoneEntityHandle(targeting.GetEntityHandle())
                    || !world.GetCombatZoneDBRo().TryGetCombatStateRo(_zone, out var combat)
                    || combat.GetTurnPhaseStateMachineRo().GetCurrentTurn() != _turn) return false;
                TotemHelper.TryGetCasterOrTotemEntityHandle(_info, targeting.GetEntityHandle(), world.GetTotemDBRo(), out var caster);
                return caster == _caster && (caster.IsInvalid || _origin == world.GetWorldBoardDBRo().GetEntityPosition(caster))
                    && _index == world.GetUnitCombatDBRo().GetDynamicTargetingIndex(targeting.GetEntityHandle());
            }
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
                        targeting.GetPointerPos(), comps.predictedWorldStateRo)) ImmuneTargets.Add(handle.Handle);
                    _immuneAim = new AimStamp(targeting, comps.predictedWorldStateRo);
                }
                if (!targeting.TargetIsValid) { Invalidate(); return; }
                if (_simulationAim != null && _simulationAim.Matches(targeting, comps.predictedWorldStateRo)) return;
                // Do not restart the native debounce timer on every cursor frame: that starves held-arrow previews.
                comps.combatPrediction.TriggerAbilitySimulationUpdate = true;
            }
            catch (Exception e) { Invalidate(); Plugin.Log.LogError($"[binding:refresh] {e}"); }
        }

        [HarmonyPostfix, HarmonyPatch(typeof(CombatPreviewSystem), "TriggerAbilityUpdate")]
        private static void NativeDirty() { _immuneAim = null; Invalidate(); }

        internal static IEnumerable<EntityHandle> FindImmuneTargets(EntityHandle player, Data.TargetInfo.IReadonly info,
            FixVec2 pointer, WorldState.IReadonly world)
        {
            var units = world.GetUnitCombatDBRo();
            var definitions = world.GetScriptableObjectDBRo();
            var assets = WorldModel.Application.AssetLibrary;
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

        private static void Invalidate()
        {
            _simulationAim = null;
            _castWarning = null;
            Outcomes.Clear();
        }

        [HarmonyPostfix, HarmonyPatch(typeof(CombatPreviewSystem), "UpdateTargetingSimulation")]
        private static void Capture(CombatPreviewSystem.Components comps)
        {
            try
            {
                Invalidate();
                if (!comps.targetingSystemRo.GetIsTargeting() || !comps.targetingSystemRo.TargetIsValid) return;
                GameText.Localization = WorldModel.Application.GetLocalizationRo();
                var predicted = comps.combatPrediction.SimulatedAbilityWorldStateCopy.GetUnitCombatDBRo();
                var current = comps.predictedWorldStateRo.GetUnitCombatDBRo();
                var damage = new Dictionary<int, int>();
                var effects = new Dictionary<int, Outcome>();
                var local = comps.targetingSystemRo.GetEntityHandle();
                var randomChanges = ChanceStatusPreview.RandomChanges(comps.combatPrediction.AbilitySimulatedWorldStateChanges);
                bool finishesCombat = comps.combatPrediction.AbilitySimulatedWorldStateChanges.WorldStateChangesListRo
                    .Any(change => change is WorldStateChangeCombatFinishedStartSequence);
                var warningTargets = new List<PreviewReadout.Target>();
                foreach (var recipient in GameBufferSources.Party(comps.predictedWorldStateRo))
                {
                    var reaction = new Outcome();
                    foreach (var source in IncomingThreats.Sources(comps.predictedWorldStateRo,
                        comps.combatPrediction.AbilitySimulatedWorldStateChanges, recipient, comps.assetLibrary))
                    {
                        if (source.Owner == local.Handle || (source.Damage <= 0 && source.HpLoss <= 0 && source.ShieldLoss <= 0)) continue;
                        string key = source.Kind == "other" ? "preview.retaliation" : "preview.external_damage";
                        if (!string.IsNullOrWhiteSpace(source.DamageType)) key += "_typed";
                        reaction.Consequences[source.Owner + ":" + source.EffectId + ":" + source.DamageType] =
                            Loc.T(key, new { amount = source.Damage, type = source.DamageType, name = source.Name, effect = source.Effect });
                    }
                    foreach (var source in TriggeredEffects.Statuses(comps.predictedWorldStateRo,
                        comps.combatPrediction.SimulatedAbilityWorldStateCopy,
                        comps.combatPrediction.AbilitySimulatedWorldStateChanges, recipient))
                        reaction.Consequences[source.Owner.Handle + ":status:" + source.Status.Guid + ":" + source.Chance] =
                            Loc.T(source.Chance < 100 ? "preview.external_status_chance" : "preview.external_status", new
                            { name = IncomingThreats.SourceName(source.Owner, current.GetHasEntity(source.Owner)
                                ? comps.predictedWorldStateRo : comps.combatPrediction.SimulatedAbilityWorldStateCopy),
                                effect = GameText.Key(source.Status.NameKey), amount = source.Stacks, chance = source.Chance });
                    if (reaction.Consequences.Count == 0) continue;
                    reaction.Kills = NewlyDefeated(recipient, current, predicted);
                    effects[recipient.Handle] = reaction;
                    warningTargets.Add(new PreviewReadout.Target { Id = recipient.Handle,
                        Name = GameBufferSources.PartyName(recipient, comps.predictedWorldStateRo), Result = reaction.Describe() });
                }
                _castWarning = warningTargets.Count == 0 ? null : new PreviewReadout().Read(warningTargets, true);
                foreach (var change in comps.combatPrediction.AbilitySimulatedWorldStateChanges.WorldStateChangesListRo)
                {
                    if (change is WorldStateChangeCombatFinishedStartSequence) break;
                    if (change is WorldStateChangeHealUnit heal)
                    {
                        var healing = Result(effects, heal.UnitEntityHandle.Handle);
                        healing.HealingAttempt = true;
                        healing.Healing += heal.HealAmount;
                    }
                    else if (change is WorldStateChangeAddEnergyShieldToUnit shield)
                        Result(effects, shield.UnitEntityHandle.Handle).ShieldGain += shield.AddEnergyShield;
                    else if (change is WorldStateChangeUnitAddStatusEffectStacks gain)
                    {
                        randomChanges.TryGetValue(change, out int chance);
                        // Party reactions are attributed separately from outgoing binding effects.
                        if (!ExternalPartyEffect(gain.TargetUnitEntityHandle, gain.CasterUnitEntityHandle, local,
                            comps.predictedWorldStateRo, comps.combatPrediction.SimulatedAbilityWorldStateCopy))
                            CaptureStatus(effects, gain.TargetUnitEntityHandle.Handle, gain.CasterUnitEntityHandle.Handle,
                                gain.StatusEffectData, gain.StacksAdded, false, current, chance == 0 ? 100 : chance);
                    }
                    else if (change is WorldStateChangeUnitRemoveStatusEffectStacks loss)
                    {
                        randomChanges.TryGetValue(change, out int chance);
                        // Ending the encounter retires Weaver's combat statuses before the
                        // formal finish event too. These are not another target of the cast.
                        if (!finishesCombat || loss.TargetUnitEntityHandle != local)
                            CaptureStatus(effects, loss.TargetUnitEntityHandle.Handle, loss.CasterUnitEntityHandle.Handle,
                                loss.StatusEffectData, loss.StacksRemoved, true, current, chance == 0 ? 100 : chance);
                    }
                    if (!(change is WorldStateChangeDamageUnit hit)) continue;
                    if (current.GetTeam(hit.TargetUnitHandle) == Team.Friendly && hit.SourceEntityHandle != local) continue;
                    var result = Result(effects, hit.TargetUnitHandle.Handle);
                    if (hit.WasDodged) { result.Dodges = true; continue; }
                    damage.TryGetValue(hit.TargetUnitHandle.Handle, out int amount);
                    damage[hit.TargetUnitHandle.Handle] = amount + Math.Max(0, hit.DamageAmount);
                }
                foreach (var candidate in ChanceStatusPreview.Read(comps.combatPrediction.SimulatedAbilityWorldStateCopy))
                {
                    if (ExternalPartyEffect(new EntityHandle(candidate.Target), new EntityHandle(candidate.Source), local,
                        comps.predictedWorldStateRo, comps.combatPrediction.SimulatedAbilityWorldStateCopy)) continue;
                    Result(effects, candidate.Target).Effects[candidate.Id + ":chance:" + candidate.Effect.Removed + ":" + candidate.Effect.Chance]
                        = candidate.Effect;
                }
                foreach (var handle in current.GetUnits())
                {
                    if (!predicted.GetHasEntity(handle) || current.GetIsDead(handle)) continue;
                    // Blight pools and Creeping Blight are native units the simulation hits, not targets.
                    if (BlightHelper.IsGroundGunk(handle, comps.predictedWorldStateRo, WorldModel.Application.AssetLibrary)) continue;
                    var before = UnitCombatDBHelper.GetHpEnergyShieldStats(handle, current);
                    var after = UnitCombatDBHelper.GetHpEnergyShieldStats(handle, predicted);
                    bool despawns = predicted.GetIsDespawned(handle);
                    bool kills = !despawns && NewlyDefeated(handle, current, predicted);
                    damage.TryGetValue(handle.Handle, out int damageAmount);
                    bool hitTarget = damage.ContainsKey(handle.Handle);
                    effects.TryGetValue(handle.Handle, out var result);
                    // Keep attributed reactions alongside actual self-healing/shield/status results.
                    if (handle == local && !hitTarget && result == null) continue;
                    if (before == after && !kills && !despawns && !hitTarget && result == null) continue;
                    result = result ?? new Outcome();
                    result.Damage = damageAmount;
                    result.Hp = Math.Max(0, after.hp);
                    result.MaxHp = after.maxHp;
                    result.PercentHealth = GameBufferSources.UsePercentHealth(handle, local, comps.predictedWorldStateRo);
                    result.Shield = Math.Max(0, after.energyShield);
                    result.ShieldChanged = before.energyShield != after.energyShield;
                    result.Hit = hitTarget;
                    result.Kills = kills;
                    result.Despawns = despawns;
                    result.Immune = current.GetInvulnerable(handle);
                    Outcomes[handle.Handle] = result;
                }
                _simulationAim = new AimStamp(comps.targetingSystemRo, comps.predictedWorldStateRo);
            }
            catch (Exception e) { Invalidate(); Plugin.Log.LogError($"[binding:capture] {e}"); }
        }

        internal static bool NewlyDefeated(EntityHandle handle, UnitCombatDB.IReadonly current, UnitCombatDB.IReadonly predicted)
        {
            return !current.GetIsDead(handle) && !current.GetIsNearDeath(handle)
                && UnitCombatDBHelper.GetHpEnergyShieldStats(handle, current).hp > 0
                && (predicted.GetIsDead(handle) || predicted.GetIsNearDeath(handle)
                    || UnitCombatDBHelper.GetHpEnergyShieldStats(handle, predicted).hp <= 0);
        }

        private static bool ExternalPartyEffect(EntityHandle target, EntityHandle source, EntityHandle caster,
            WorldState.IReadonly current, WorldState.IReadonly predicted) => source != caster
            && current.GetUnitCombatDBRo().GetTeam(target) == Team.Friendly
            && TriggeredEffects.ExternalHostile(source, target, current, predicted);

        internal static bool Ready => WorldModel.Available && NavigationCursor.Aiming
            && WorldModel.Application.Targeting.GetPointerPos() == NavigationCursor.Position
            && WorldModel.Application.Targeting.TargetIsValid && _simulationAim != null
            && _simulationAim.Matches(WorldModel.Application.Targeting, NavigationCursor.World);

        internal static string CastWarning => Ready ? _castWarning : null;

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
            var stamp = new AimStamp(WorldModel.Application.Targeting, NavigationCursor.World);
            return () => WorldModel.Available && NavigationCursor.Aiming
                && stamp.Matches(WorldModel.Application.Targeting, NavigationCursor.World);
        }

        private static Outcome Result(Dictionary<int, Outcome> results, int id)
        {
            if (!results.TryGetValue(id, out var result)) results[id] = result = new Outcome();
            return result;
        }

        private static void CaptureStatus(Dictionary<int, Outcome> results, int targetId, int casterId,
            Data.StatusEffectData data, int amount, bool removed, UnitCombatDB.IReadonly units, int chance = 100)
        {
            var target = new EntityHandle(targetId);
            if (data == null || amount <= 0 || !units.GetHasEntity(target)) return;
            // The local aspect counter (Psionic Charge, Heat) is hidden natively but shown on the aspect icon.
            bool counter = target == NavigationCursor.Player
                && GameBufferSources.AspectCounter(target, data, NavigationCursor.World, WorldModel.Application.AssetLibrary);
            if (!counter && (data.HideNotification || !GameBufferSources.StatusVisible(data.GetVisualizeInUILocation(),
                units.GetTeam(target) == Team.Friendly, casterId == NavigationCursor.Player.Handle))) return;
            var result = Result(results, targetId);
            string key = chance < 100 ? data.Guid + ":chance:" + removed + ":" + chance : data.Guid + (removed ? ":loss" : ":gain");
            if (!result.Effects.TryGetValue(key, out var effect))
            {
                effect = new StatusOutcome { Name = GameText.Key(data.NameKey), Removed = removed, Chance = chance };
                result.Effects.Add(key, effect);
            }
            effect.Amount += amount;
        }

        private static string OutcomeText(Outcome outcome, bool detailed = false) => outcome.Describe(detailed);

        private static Outcome CurrentOutcome(int id)
        {
            if (GameBufferSources.InvulnerableEnemy(new EntityHandle(id), NavigationCursor.World))
                return new Outcome { Immune = true };
            if (Ready && Outcomes.TryGetValue(id, out var result)) return result;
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
            return result == null ? null : Details(result, true);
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
            if (!includeOutcome || !Ready || !Outcomes.TryGetValue(id, out var result)) return null;
            return Details(result, detailed);
        }

        private static string Details(Outcome result, bool detailed)
        {
            return OutcomeText(result, detailed);
        }

        internal static string AppendHovered(string text, int id, bool detailed, bool includeOutcome = true)
        {
            if (GameBufferSources.InvulnerableEnemy(new EntityHandle(id), NavigationCursor.World))
                return Message.Join("\n", Message.Raw(text), Message.Raw(Loc.T("preview.immune"))).Resolve();
            string intent = detailed ? IncomingThreats.Individual(id) : null;
            return Message.Join("\n", Message.Raw(text), Message.Raw(HoverHealth(id, detailed)),
                Message.Raw(HoverPreview(id, detailed, includeOutcome)), Message.Raw(intent)).Resolve();
        }

        internal static string Append(string text, int id) => Message.Join("\n", Message.Raw(text),
            Message.Raw(HoverHealth(id, true)), Message.Raw(HoverPreview(id, true))).Resolve();

        internal static void RequestRead(string scannerReadout = null, string scannerIndex = null, int? scannerTargetId = null)
        {
            _readRequested = true;
            _scannerReadout = scannerReadout;
            _scannerIndex = scannerIndex;
            _scannerTargetId = scannerTargetId;
        }

        internal static bool IncludesTarget(int id)
        {
            var targeting = WorldModel.Application.Targeting;
            return (Ready && Outcomes.ContainsKey(id))
                || (_immuneAim != null && _immuneAim.Matches(targeting, NavigationCursor.World) && ImmuneTargets.Contains(id))
                || targeting.GetTargetUnitHandles().Any(handle => handle.Handle == id)
                || targeting.GetTargetUnitsAffectedByAurasHandles().Any(handle => handle.Handle == id);
        }
        internal static void SilenceCursorRelocation(bool reset = false)
        {
            if (reset) { Readout.Reset(); ResetPosition(); _announcedAbility = null; }
            Invalidate();
            _spokenRevision = NavigationCursor.CursorRevision;
            _pendingOutcomeRevision = -1;
            _pendingOutcomeDetailed = _pendingHoverDetailed = false;
            _pendingPreviewDetailed = false;
            _previewRequested = null;
            _scannerReadout = _scannerIndex = null;
            _scannerTargetId = null;
        }
        internal static bool CursorReadPending => _readRequested || _spokenRevision != NavigationCursor.CursorRevision
            || _pendingOutcomeRevision == NavigationCursor.CursorRevision;

        internal static void RequestPreview(bool detailed = false)
        {
            if (!NavigationCursor.Aiming)
            {
                NavigationCursor.Announce(Loc.T("preview.no_binding"));
                return;
            }
            _previewRequested = new AimStamp(WorldModel.Application.Targeting, NavigationCursor.World);
            _previewDetailed = detailed;
        }

        internal static string PositionText()
        {
            string distance = _lastDistance, angle = _lastAngle;
            try { return CursorPositionLine(detailed: true); }
            finally { _lastDistance = distance; _lastAngle = angle; }
        }

        internal static void Tick()
        {
            if (!WorldModel.Available)
            {
                _immuneAim = null; ImmuneTargets.Clear();
                Invalidate(); _announcedAbility = null; _readRequested = false; _previewRequested = null;
                Readout.Reset(); ResetPosition();
                _spokenRevision = _pendingOutcomeRevision = -1;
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
                _spokenRevision = NavigationCursor.CursorRevision;
                _pendingOutcomeRevision = aiming ? NavigationCursor.CursorRevision : -1;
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
            bool moved = _spokenRevision != NavigationCursor.CursorRevision;
            bool repeat = _readRequested;
            if (moved && !repeat) { _scannerReadout = _scannerIndex = null; _scannerTargetId = null; }
            bool previewRepeat = _previewRequested != null && aiming
                && _previewRequested.Matches(targeting, NavigationCursor.World);
            if (moved && _pendingOutcomeRevision != NavigationCursor.CursorRevision)
            {
                _pendingOutcomeDetailed = _pendingHoverDetailed = false;
                _pendingPreviewDetailed = false;
            }
            if (!moved && !repeat && !previewRepeat && !walkStopped && Time.unscaledTime < _nextRead) return;
            _previewRequested = null;
            if (previewRepeat) _pendingPreviewDetailed = _previewDetailed;
            _nextRead = Time.unscaledTime + .15f;
            _spokenRevision = NavigationCursor.CursorRevision;
            string position = null;
            if (walkStopped && !repeat)
            {
                position = aimPosition.ReadWalkChanges(_walkBaseline.Value);
                NavigationCursor.ConsumePolarReadout();
            }
            else if (moved || repeat)
            {
                position = CursorPositionLine(detailed: repeat);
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
            _readRequested = false;
            // Orientation is independent of simulation readiness and always queues first.
            bool scannerBrowsing = _scannerReadout != null;
            NavigationCursor.Announce(scannerBrowsing && !aiming ? _scannerReadout : position);
            string validity = aiming && !targeting.TargetIsValid
                ? BindingAvailability.Failure(targeting.AbilityHandle) ?? TargetFailure() : null;
            string validityReadout = null;
            if (repeat || previewRepeat || validity != _lastValidity)
                validityReadout = validity;
            _lastValidity = validity;
            string targets = null;
            // Preserve explicit inspection of zones as well as targets while the native preview runs.
            bool fullInspection = repeat || _pendingHoverDetailed;
            bool contentRepeat = repeat || previewRepeat || _pendingOutcomeDetailed;
            bool detailedHover = repeat || (Ready && _pendingHoverDetailed);
            if (aiming && targeting.TargetIsValid)
            {
                if (Ready)
                {
                    targets = Targets(contentRepeat);
                    if (_pendingPreviewDetailed) targets = FullTargets();
                    _pendingPreviewDetailed = false;
                    _pendingOutcomeRevision = -1;
                    _pendingOutcomeDetailed = false;
                    _firstPreview = false;
                }
                else
                {
                    _pendingOutcomeRevision = NavigationCursor.CursorRevision;
                    _pendingOutcomeDetailed |= repeat || previewRepeat;
                    if (!app.CombatPreviewState.SimulationIsEnabled
                        || NavigationCursor.World.GetWorldGenerationDBRo().GetStageMutatorsGuids().Any(id => id == "3h18v2kY"))
                    {
                        targets = UnavailableTargets(contentRepeat);
                        _pendingPreviewDetailed = false;
                        _pendingOutcomeRevision = -1;
                        _pendingOutcomeDetailed = false;
                    }
                    else
                    {
                        // Do not let hazards/object details get ahead of the matching outgoing results.
                        // A later revision clears these requests before any delayed content is read.
                        _pendingHoverDetailed |= repeat;
                        return;
                    }
                }
            }
            else if (aiming)
            {
                targets = Readout.Read(TargetResults(false)
                    .Where(target => ImmuneTargets.Contains(target.Id)).ToList(), contentRepeat);
                if (_pendingPreviewDetailed)
                    targets = new PreviewReadout().Read(TargetResults(false, detailed: true)
                        .Where(target => ImmuneTargets.Contains(target.Id)).ToList(), true);
                _pendingOutcomeRevision = -1;
                _pendingOutcomeDetailed = _pendingHoverDetailed = false;
                _pendingPreviewDetailed = false;
            }
            string zones = (NavigationCursor.Inspecting && NavigationCursor.Position != NavigationCursor.PlayerPosition) || fullInspection
                ? CursorZones.Read(false, force: moved || fullInspection) : null;
            string hover = moved || fullInspection || NavigationCursor.Inspecting
                ? NavigationCursor.HoveredObjectText(detailedHover, groupedPreview: aiming && targeting.TargetIsValid) : null;
            bool scannerFallback = scannerBrowsing && aiming
                && (!targeting.TargetIsValid || !_scannerTargetId.HasValue || !IncludesTarget(_scannerTargetId.Value));
            if (scannerBrowsing && (!aiming || scannerFallback) && NavigationCursor.Hit()?.Id == _scannerTargetId) hover = null;
            _pendingHoverDetailed = false;
            NavigationCursor.Announce(Message.Join("\n", Message.Raw(targets),
                Message.Raw(validityReadout), Message.Raw(zones), Message.Raw(scannerFallback ? _scannerReadout : null), Message.Raw(hover),
                Message.Raw(aiming && !scannerFallback ? _scannerIndex : null)).Resolve());
            _scannerReadout = _scannerIndex = null;
            _scannerTargetId = null;
        }

        private static void ResetPosition()
        {
            ResetWalkReadout();
            _lastPosition = _lastDistance = _lastAngle = _lastValidity = null;
            _pendingOutcomeDetailed = _pendingHoverDetailed = false;
            _pendingPreviewDetailed = false;
            _scannerReadout = _scannerIndex = null;
            _scannerTargetId = null;
        }

        internal static void ResetWalkReadout()
        {
            _walkBaseline = null;
            _walkPending = false;
        }

        private static string CursorPositionLine(bool detailed)
        {
            bool gridAiming = NavigationCursor.Aiming;
            var delta = NavigationCursor.Position - NavigationCursor.DistanceOrigin;
            var position = NavigationCursor.PolarMode
                ? PolarPositionLine(detailed || _firstPreview, forceRepeat: detailed)
                : PositionReadout.Describe(delta, gridAiming);
            return Message.Join("\n", Message.Raw(position),
                gridAiming ? Message.MaybeRaw(BindingEdge.Readout(detailed)) : null,
                !gridAiming && MovementAnchor.OutOfRange(NavigationCursor.World, NavigationCursor.Player, NavigationCursor.Position)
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
            bool repeat = _readRequested || forceRepeat;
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
            if (available) foreach (int id in Outcomes.Keys) ids.Add(id);
            var result = new List<PreviewReadout.Target>();
            foreach (var item in WorldModel.Collect(out var unused).OrderBy(i => i.Id))
            {
                if (item.IsZone || item.In("combat.ground") || item.In("combat.blight")) continue;
                if (!ids.Contains(item.Id)) continue;
                AddTargetResult(result, item.Id, item.Name, available, detailed, nativeIds.Contains(item.Id), auraOnly.Contains(item.Id));
            }
            int local = NavigationCursor.Player.Handle;
            if (ids.Contains(local) && !result.Any(t => t.Id == local))
                AddTargetResult(result, local, Loc.T("binding.you"), available, detailed, nativeIds.Contains(local), auraOnly.Contains(local));
            return result;
        }

        private static void AddTargetResult(List<PreviewReadout.Target> targets, int id, string name,
            bool available, bool detailed, bool nativeTarget, bool auraOnly)
        {
            var outcome = CurrentOutcome(id) ?? new Outcome();
            if (available && outcome.Consequences.Count > 0)
            {
                targets.Add(new PreviewReadout.Target { Id = id, Key = "reaction:" + id,
                    Name = name, Membership = false, Priority = -1, Result = outcome.DescribeConsequences(detailed) });
                if (!nativeTarget && !outcome.HasBindingEffect) return;
            }
            targets.Add(new PreviewReadout.Target { Id = id, Name = name, Priority = outcome.Immune ? 1 : 0,
                Result = available || (outcome.Immune && ImmuneTargets.Contains(id))
                    ? outcome.Describe(detailed, includeConsequences: false, empty: auraOnly ? "preview.in_aura" : "preview.affects")
                    : Loc.T(auraOnly ? "preview.in_aura" : "preview.unavailable") });
        }

        private static string Targets(bool detailed) => Readout.Read(TargetResults(true), detailed);
        private static string FullTargets()
        {
            // Detailed inspection must not replace the automatic short-outcome baseline.
            return new PreviewReadout().Read(TargetResults(true, detailed: true), true);
        }
        private static string UnavailableTargets(bool detailed) => Readout.Read(TargetResults(false), detailed);

        private static string Join(string first, string second) => Message.Join("\n", Message.Raw(first), Message.Raw(second)).Resolve();
    }
}
