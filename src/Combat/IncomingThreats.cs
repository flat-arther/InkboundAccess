using InkboundAccess.Exploration;
using System;
using System.Collections.Generic;
using FixedPointy;
using HarmonyLib;
using InkboundAccess.Localization;
using InkboundAccess.Screens;
using ShinyShoe;
using ShinyShoe.Ares;
using ShinyShoe.Ares.WorldHandle;
using UnityEngine;
using Data = ShinyShoe.Ares.SharedSOs;

namespace InkboundAccess.Combat
{
    // Requests a new native end-turn simulation for each read. Never reuses a previous forecast.
    [HarmonyPatch]
    internal static class IncomingThreats
    {
        internal sealed class Intent
        {
            internal EntityHandle Owner;
            internal Data.AbilityData Ability;
            internal bool Direct, Hits;
            internal int Damage;
        }

        internal sealed class DamageSource
        {
            internal int Owner, Damage, HpLoss, ShieldLoss;
            internal string Name, Effect, EffectId, Kind, Shape, DamageType;
        }

        private static bool _requested, _details, _automatic, _waitingSpoken;
        private static float _requestedAt, _retryAt;
        private static int _failures;
        private static string _turnIdentity, _requestIdentity, _result, _waitReason;
        private static int _captureFrame;
        private static FixVec2 _capturePosition;

        private static string Identity(WorldState.IReadonly world, int playerId)
        {
            var player = new EntityHandle(playerId);
            var zone = world.GetUnitCombatDBRo().GetCombatZoneEntityHandle(player);
            if (!world.GetCombatZoneDBRo().TryGetCombatStateRo(zone, out var combat)) return null;
            return string.Join(":", world.GetWorldGenerationDBRo().GetStageGuid(), player.Handle, zone.Handle,
                combat.GetTurnPhaseStateMachineRo().GetCurrentTurn());
        }

        internal static void Request(bool details, bool automatic = false)
        {
            _result = null;
            _requested = true;
            _details = details;
            _automatic = automatic;
            _requestIdentity = WorldModel.Available ? Identity(NavigationCursor.World, NavigationCursor.Player.Handle) : null;
            _requestedAt = Time.unscaledTime;
            _waitingSpoken = false;
            _failures = 0; _retryAt = 0; _waitReason = null;
        }

        internal static void Tick()
        {
            if (!WorldModel.Available || !NavigationCursor.InCombat)
            {
                _turnIdentity = _result = null;
                if (_requested && !_automatic && NavigationCursor.Active)
                    NavigationCursor.Announce(Loc.T("incoming.not_combat"));
                _requested = false;
                return;
            }
            var world = NavigationCursor.World;
            var player = NavigationCursor.Player;
            var zone = world.GetUnitCombatDBRo().GetCombatZoneEntityHandle(player);
            if (!world.GetCombatZoneDBRo().TryGetCombatStateRo(zone, out var combat)) return;
            var turns = combat.GetTurnPhaseStateMachineRo();
            bool playerTurn = turns.GetCurrentTurnPhase() == TurnPhase.PlayerTurn;
            string identity = Identity(world, player.Handle);
            if (_requested && _requestIdentity != identity) { _requested = false; _result = null; }
            if (playerTurn && identity != _turnIdentity)
            {
                // The real turn-start Events entry must precede its independent forecast.
                if (!TurnStatus.PlayerTurnReady(world, player)) return;
                _turnIdentity = identity;
                if (!_requested) Request(false, automatic: true);
            }
            if (!_requested) return;
            if (!NavigationCursor.Active)
            {
                // Recompute after a menu/focus pause instead of delivering an old result.
                _result = null; _requestedAt = Time.unscaledTime;
                return;
            }
            if (!playerTurn || world.GetUnitCombatDBRo().GetHasEndedTurnState(player))
            {
                if (!_automatic) NavigationCursor.Announce(Loc.T("binding.not_your_turn"));
                _requested = false; _result = null;
                return;
            }
            if (_automatic && (!NavigationCursor.InitializedForWorld || !NavigationCursor.CursorSettled || BindingPreview.CursorReadPending))
            {
                _result = null;
                return;
            }
            string disabled = DisabledReason(world, WorldModel.Application.AssetLibrary.GetOrLoadGlobalGameData().CombatSimulationIsEnabled);
            if (disabled != null || _failures >= 3)
            {
                Wait(disabled ?? "simulation-failed-three-times");
                NavigationCursor.Announce(Message.Join("\n", Message.Raw(Loc.T(disabled != null ? "incoming.disabled" : "incoming.unavailable")),
                    Message.Raw(IncomingSpawns.Total(world, player))).Resolve());
                _requested = false; _result = null;
                return;
            }
            if (_result != null && _captureFrame == Time.frameCount && _capturePosition == NavigationCursor.PlayerPosition)
            {
                NavigationCursor.Announce(_result);
                _requested = false; _result = null;
            }
            else if (!_automatic && !_waitingSpoken && Time.unscaledTime - _requestedAt >= 3)
            {
                NavigationCursor.Announce(Loc.T("incoming.updating"));
                _waitingSpoken = true;
            }
            else if (_result != null) _result = null;
        }

        // Called after the native system has processed turn-sync events and refreshed CanSimulate.
        [HarmonyPrefix, HarmonyPatch(typeof(CombatPreviewSystem), "UpdateSimulation")]
        private static void Schedule(CombatPreviewSystem.Components comps, out bool __state)
        {
            __state = false;
            try
            {
                if (!_requested || !NavigationCursor.Active || !NavigationCursor.InitializedForWorld
                    || (_automatic && (!NavigationCursor.CursorSettled || BindingPreview.CursorReadPending))) return;
                var local = comps.networkRo.LocalEntityHandleInWorld;
                if (_requestIdentity != Identity(comps.predictedWorldStateRo, local.Handle)) return;
                var prediction = comps.combatPrediction;
                if (!prediction.SimulationIsEnabled || !prediction.CanSimulate || !prediction.IsInCombat || !prediction.IsPlayerTurn)
                { Wait("native-not-ready: enabled=" + prediction.SimulationIsEnabled + " canSimulate=" + prediction.CanSimulate
                    + " inCombat=" + prediction.IsInCombat + " playerTurn=" + prediction.IsPlayerTurn); return; }
                if (Time.unscaledTime < _retryAt || _failures >= 3) return;
                // Reassert a consumed/lost request. Preserve the native throttle clock.
                prediction.TriggerTurnPhaseSimulationUpdate = true;
                if (prediction.TriggerStopwatch.Elapsed.Milliseconds < prediction.MaxSimulationFrequencyMs)
                { Wait("native-throttle"); return; }
                // Give this one requested turn forecast a slot even if aiming continuously dirties
                // the binding simulation. Restore its queued work after the native call, even on failure.
                __state = prediction.TriggerAbilitySimulationUpdate;
                prediction.TriggerAbilitySimulationUpdate = false;
                Wait("simulating");
            }
            catch (Exception e) { Plugin.Log.LogError($"[incoming:schedule] {e}"); }
        }

        [HarmonyFinalizer, HarmonyPatch(typeof(CombatPreviewSystem), "UpdateSimulation")]
        private static void RestoreBindingPreview(CombatPreviewSystem.Components comps, bool __state, Exception __exception)
        {
            try
            {
                if (__state) comps.combatPrediction.TriggerAbilitySimulationUpdate = true;
                if (__exception != null && _requested) Failed(__exception);
            }
            catch (Exception e) { Plugin.Log.LogError($"[incoming:restore] {e}"); }
        }

        private static string DisabledReason(WorldState.IReadonly world, bool enabled)
        {
            if (!enabled) return "game-configuration-disabled";
            // Same stage-mutator exclusion used by CombatPreviewSystem.Update.
            foreach (var id in world.GetWorldGenerationDBRo().GetStageMutatorsGuids())
                if (id == "3h18v2kY") return "stage-mutator-disabled";
            return null;
        }

        private static void Wait(string reason)
        {
            if (_waitReason == reason) return;
            _waitReason = reason;
            Plugin.Log.LogDebug("[incoming:wait] " + _requestIdentity + " " + reason);
        }

        private static void Failed(Exception error)
        {
            _result = null; _failures++; _retryAt = Time.unscaledTime + 1;
            Plugin.Log.LogError($"[incoming:retry {_failures}/3] {_requestIdentity} {error}");
        }

        [HarmonyPostfix, HarmonyPatch(typeof(CombatPreviewSystem), "UpdateAdvanceTurnPhaseSimulation")]
        private static void Capture(CombatPreviewSystem.Components comps)
        {
            if (!_requested || _requestIdentity != Identity(comps.predictedWorldStateRo, comps.networkRo.LocalEntityHandleInWorld.Handle)) return;
            try
            {
                var local = comps.networkRo.LocalEntityHandleInWorld;
                GameText.Localization = WorldModel.Application.GetLocalizationRo();
                _result = Format(comps.predictedWorldStateRo, comps.combatPrediction.SimulatedTurnWorldStateCopy,
                    comps.combatPrediction.TurnPhaseSimulatedWorldStateChanges, local, comps.assetLibrary, _details);
                _captureFrame = Time.frameCount;
                _capturePosition = comps.predictedWorldStateRo.GetWorldBoardDBRo().GetEntityPosition(local);
                _failures = 0;
            }
            catch (Exception e) { Failed(e); }
        }

        internal static Intent GetIntent(EntityHandle owner, WorldState.IReadonly world, ShinyShoe.SharedDataLoader.AssetLibrary library,
            EntityHandle local, bool includeUnshown = false)
        {
            var units = world.GetUnitCombatDBRo();
            if (!units.GetHasEntity(owner) || units.GetIsDead(owner) || units.IsPreSpawned(owner)
                || units.GetIsDespawned(owner) || units.GetIsUnitSuspended(owner)) return null;
            var intents = world.GetAIActionIntentDBRo();
            var state = intents.GetAIActionIntentState(owner);
            if (state == null) return null;
            var result = new Intent { Owner = owner, Direct = intents.IntentIsDirectAttack(owner) };
            string id;
            if (result.Direct && state.TryGetDirectAttackIntentState(out var direct, out var unused))
            {
                if (!includeUnshown && direct.ActionIntent == AIActionIntentType.None) return null;
                id = direct.AbilityDataId;
                result.Hits = AIIntentUISystemHelper.HasPredictedDirectTargetInRange(world.GetWorldBoardDBRo(), units,
                    owner, local, AIActionTimingType.OnNextTurnDirectAttack, direct.MaxAbilityDistance.ToFloat());
            }
            else if (state.TryGetRegularIntentState(out var regular, out var unused2))
            {
                // The native area renderer accepts None as well as AlwaysOn/ShowOnHover.
                // In particular, bombs set None when spawned mid-turn. Presentation metadata
                // is not a reliable test for whether a regular intent has a ground warning.
                id = regular.AbilityDataId;
                if (!library.TryGetData<Data.AbilityData>(id, out var area, false)) return null;
                var mode = area.GetTargetInfo().GetRangeMode();
                result.Direct = mode == RangeMode.DirectUnit || mode == RangeMode.DirectUnitIgnoreRange || mode == RangeMode.SelectUnit;
                result.Hits = AIIntentUISystemHelper.HasPredictedTargetInRange(world, owner, local, area.GetTargetInfo(), regular.TargetPos);
            }
            else return null;
            if (!library.TryGetData<Data.AbilityData>(id, out result.Ability, false)) return null;
            AIIntentUISystemHelper.CalculatePredictedDamageFromAbility(owner, local, result.Ability,
                Handle<AbilityInUse>.Invalid, false, DamagePreviewType.AbilityData, world, library,
                out var baseDamage, out result.Damage, out var ignoresShields);
            return result;
        }

        // The same estimate shown by the game's intent UI, independent of the selected binding simulation.
        internal static string Individual(int id)
        {
            if (!NavigationCursor.InCombat) return null;
            try
            {
                var app = WorldModel.Application;
                var world = NavigationCursor.World;
                var owner = new EntityHandle(id);
                var units = world.GetUnitCombatDBRo();
                if (!units.GetHasEntity(owner) || !units.GetTeam(owner).HasFlag(Team.Enemy)) return null;
                if (InkboundAccess.Buffers.GameBufferSources.InvulnerableEnemy(owner, world)) return Loc.T("preview.immune");
                if (!app.AppViewersDB.TryGetViewer<IDataViewerEntityGeneral>(owner, out var viewer) || !WorldModel.IsVisible(viewer)) return null;
                GameText.Localization = app.GetLocalizationRo();
                var intent = GetIntent(owner, world, app.AssetLibrary, NavigationCursor.Player);
                return intent == null ? Loc.T("incoming.no_intent") : IntentLine(intent, world);
            }
            catch (Exception e) { Plugin.Log.LogError($"[incoming:individual] {e}"); return Loc.T("incoming.unavailable"); }
        }

        internal static string Compact(int id)
        {
            if (!NavigationCursor.InCombat) return null;
            try
            {
                var app = WorldModel.Application;
                var world = NavigationCursor.World;
                var owner = new EntityHandle(id);
                var units = world.GetUnitCombatDBRo();
                if (!units.GetHasEntity(owner) || !units.GetTeam(owner).HasFlag(Team.Enemy)
                    || !app.AppViewersDB.TryGetViewer<IDataViewerEntityGeneral>(owner, out var viewer)
                    || !WorldModel.IsVisible(viewer)) return null;
                GameText.Localization = app.GetLocalizationRo();
                return EnemyIntentReadout.Read(owner, world);
            }
            catch (Exception error) { Plugin.Log.LogError($"[incoming:compact] {error}"); return null; }
        }

        private static string IntentLine(Intent intent, WorldState.IReadonly world)
        {
            string ability = GameText.Key(intent.Ability.NameKey);
            if (string.IsNullOrWhiteSpace(ability)) ability = Loc.T("incoming.attack");
            return Loc.T("incoming.intent", new
            {
                kind = Loc.T(intent.Direct ? "incoming.direct"
                    : intent.Ability.GetTargetInfo().GetRangeMode() == RangeMode.TeamImmediate ? "threat.team_wide" : "incoming.zone"),
                ability,
                shape = BindingPreview.ShapeFor(intent.Ability.GetTargetInfo(), world.GetUnitCombatDBRo().GetDynamicTargetingIndex(intent.Owner)),
                damage = Math.Max(0, intent.Damage),
                exposure = Loc.T(intent.Hits ? "incoming.hits_you" : "incoming.misses_you"),
            });
        }

        internal static List<DamageSource> Sources(WorldState.IReadonly current, WorldStateChanges.IReadonly changes,
            EntityHandle local, ShinyShoe.SharedDataLoader.AssetLibrary library)
        {
            var result = new List<DamageSource>();
            foreach (var change in changes.WorldStateChangesListRo)
            {
                if (!(change is WorldStateChangeDamageUnit hit) || hit.TargetUnitHandle != local || hit.WasDodged) continue;
                string kind = "other";
                var intent = GetIntent(hit.SourceEntityHandle, current, library, local, includeUnshown: true);
                // Status ticks remain separate even when their source also has an attack intent.
                if (hit.StatusEffectData == null && intent != null) kind = intent.Direct ? "direct"
                    : intent.Ability.GetTargetInfo().GetRangeMode() == RangeMode.TeamImmediate ? "team" : "zone";
                string effect = GameText.Key(hit.StatusEffectData?.NameKey ?? hit.AbilityData?.NameKey);
                if (string.IsNullOrWhiteSpace(effect)) effect = Loc.T(intent == null ? "incoming.unknown_effect" : "incoming.attack");
                string effectId = hit.StatusEffectData != null ? "status:" + hit.StatusEffectData.Guid
                    : hit.AbilityData != null ? "ability:" + hit.AbilityData.Guid : "action:" + hit.ActionData?.Guid;
                string damageType = null;
                if (hit.ActionData != null && ActionHelper.TryGetDamageTagName(hit.ActionData.GetActionTags(),
                    library.GetOrLoadGlobalGameData(), out string typeKey)) damageType = GameText.Key(typeKey);
                var source = result.Find(s => s.Owner == hit.SourceEntityHandle.Handle && s.EffectId == effectId
                    && s.Kind == kind && s.DamageType == damageType);
                if (source == null)
                {
                    source = new DamageSource { Owner = hit.SourceEntityHandle.Handle, Kind = kind, Effect = effect, EffectId = effectId,
                        Name = SourceName(hit.SourceEntityHandle, current), DamageType = damageType,
                        Shape = ShortShape((hit.AbilityData ?? intent?.Ability)?.GetTargetInfo()) };
                    result.Add(source);
                }
                source.Damage += Math.Max(0, hit.DamageAmount);
                source.HpLoss += Math.Max(0, hit.PreviousHpEnergyShield.hp - hit.HpEnergyShield.hp);
                source.ShieldLoss += Math.Max(0, hit.PreviousHpEnergyShield.energyShield - hit.HpEnergyShield.energyShield);
            }
            return result;
        }

        internal static string SourceName(EntityHandle owner, WorldState.IReadonly world)
        {
            if (owner == NavigationCursor.Player) return Loc.T("binding.you");
            return UnitNames.Get(owner, world, WorldModel.Application.AssetLibrary, "incoming.unknown_source");
        }

        internal static string Format(WorldState.IReadonly current, WorldState.IReadonly simulated, WorldStateChanges.IReadonly changes,
            EntityHandle local, ShinyShoe.SharedDataLoader.AssetLibrary library, bool details)
        {
            var sources = Sources(current, changes, local, library);
            var parts = new List<string>();
            int hpLoss = 0, shieldLoss = 0;
            foreach (var source in sources) { hpLoss += source.HpLoss; shieldLoss += source.ShieldLoss; }
            bool any = false;
            foreach (string kind in new[] { "direct", "zone", "team", "other" })
            {
                var group = sources.FindAll(s => s.Kind == kind && (s.Damage > 0 || s.HpLoss > 0 || s.ShieldLoss > 0));
                if (group.Count == 0) continue;
                any = true;
                var entries = new List<string>();
                var owners = new HashSet<int>();
                foreach (var source in group)
                {
                    if (details)
                    {
                        string name = kind == "zone" ? Loc.T("incoming.area_source", new { shape = source.Shape, name = source.Name })
                            : kind == "other" ? Loc.T("incoming.effect_source", new { effect = source.Effect, name = source.Name }) : source.Name;
                        entries.Add(Loc.T("incoming.for_damage", new { name, damage = DamageText(new List<DamageSource> { source }) }));
                    }
                    else if (owners.Add(source.Owner)) entries.Add(source.Name);
                }
                string text = details ? string.Join(", ", entries)
                    : Loc.T("incoming.for_damage", new { name = string.Join(", ", entries), damage = DamageText(group) });
                parts.Add(Loc.T("incoming.compact_group", new { kind = Loc.T("incoming." + kind + "_plural"), text }));
            }
            if (!any) parts.Add(Loc.T("incoming.none"));
            foreach (var source in TriggeredEffects.Statuses(current, simulated, changes, local))
                parts.Add(Loc.T(source.Chance < 100 ? "preview.external_status_chance" : "threat.status_source", new { name = SourceName(source.Owner,
                    current.GetUnitCombatDBRo().GetHasEntity(source.Owner) ? current : simulated),
                    effect = GameText.Key(source.Status.NameKey), stacks = source.Stacks, chance = source.Chance }));
            if (!details)
            {
                if (shieldLoss > 0) parts.Add(Loc.T("incoming.shield_loss", new { amount = shieldLoss }));
                if (hpLoss > 0) parts.Add(Loc.T("incoming.health_loss", new { amount = hpLoss }));
            }
            var afterUnits = simulated.GetUnitCombatDBRo();
            if (afterUnits.GetHasEntity(local))
            {
                var after = UnitCombatDBHelper.GetHpEnergyShieldStats(local, afterUnits);
                if (after.hp <= 0 || afterUnits.GetIsDead(local) || afterUnits.GetIsNearDeath(local)) parts.Add(Loc.T("incoming.lethal"));
            }
            return Message.Join("\n", Message.Raw(string.Join(". ", parts)), Message.Raw(IncomingSpawns.Total(current, local))).Resolve();
        }

        internal static string DamageText(List<DamageSource> sources)
        {
            var types = new List<string>();
            foreach (var source in sources)
                if (!types.Contains(source.DamageType ?? "")) types.Add(source.DamageType ?? "");
            var amounts = new List<string>();
            foreach (string type in types)
            {
                int damage = 0;
                foreach (var source in sources)
                    if ((source.DamageType ?? "") == type) damage += source.Damage;
                amounts.Add(Loc.T(string.IsNullOrWhiteSpace(type) ? "incoming.damage" : "incoming.typed_damage", new { damage, type }));
            }
            return string.Join(", ", amounts);
        }

        internal static string ShortShape(Data.TargetInfo.IReadonly info) => ZoneShapeText.HazardName(info);
    }
}
