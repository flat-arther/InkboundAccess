using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using ShinyShoe;
using ShinyShoe.Ares;
using ShinyShoe.Ares.WorldHandle;
using ShinyShoe.Ares.SharedSOs.ActionNodes;
using ShinyShoe.Ares.SharedSOs.SetupNodes;
using ShinyShoe.SharedDataLoader;
using InkboundAccess.Buffers;
using InkboundAccess.Screens;
using Data = ShinyShoe.Ares.SharedSOs;

namespace InkboundAccess.Combat
{
    // Read potential status applications at eligible native proc attempts, including
    // failed rolls. Never change the simulation's RNG, result, assets or world.
    [HarmonyPatch]
    internal static class ChanceStatusPreview
    {
        internal sealed class Candidate
        {
            internal int Target, Source;
            internal string Id;
            internal Data.StatusEffectData Status;
            internal PreviewStatus Effect;
        }
        private static readonly ConditionalWeakTable<WorldState.IReadonly, List<Candidate>> Candidates
            = new ConditionalWeakTable<WorldState.IReadonly, List<Candidate>>();
        private static readonly ConditionalWeakTable<WorldState.IReadonly, List<(int Target, CombatOutcome Result)>> Extras
            = new ConditionalWeakTable<WorldState.IReadonly, List<(int, CombatOutcome)>>();

        internal static IEnumerable<(int Target, CombatOutcome Result)> OtherResults(WorldState.IReadonly world)
            => Extras.TryGetValue(world, out var values) ? values : Enumerable.Empty<(int, CombatOutcome)>();
        [ThreadStatic] private static bool _checking;
        [ThreadStatic] private static WorldState.IReadonly _active;
        [ThreadStatic] private static bool _suppressed;
        private static int? _passingSeed;

        internal static List<Candidate> Read(WorldState.IReadonly world) =>
            Candidates.TryGetValue(world, out var list) ? list : new List<Candidate>();

        internal static void Begin(WorldState.IReadonly world)
        {
            Candidates.Remove(world);
            Candidates.Add(world, new List<Candidate>());
            Extras.Remove(world);
            Extras.Add(world, new List<(int, CombatOutcome)>());
            _active = world;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(CombatPreviewSystem), "UpdateTargetingSimulation")]
        private static void BeginAbility(CombatPreviewSystem.State combatPrediction) => Begin(combatPrediction.SimulatedAbilityWorldStateCopy);

        [HarmonyPrefix, HarmonyPatch(typeof(CombatPreviewSystem), "UpdateAdvanceTurnPhaseSimulation")]
        private static void BeginTurn(CombatPreviewSystem.State combatPrediction) => Begin(combatPrediction.SimulatedTurnWorldStateCopy);

        [HarmonyFinalizer, HarmonyPatch(typeof(CombatPreviewSystem), "UpdateTargetingSimulation")]
        private static void EndAbility() { _active = null; }

        [HarmonyFinalizer, HarmonyPatch(typeof(CombatPreviewSystem), "UpdateAdvanceTurnPhaseSimulation")]
        private static void EndTurn() { _active = null; }

        [HarmonyPrefix, HarmonyPatch(typeof(CombatEngineHelper), "ProcStatusEffect")]
        private static void Suppress(bool suppressActionStackResolve, out bool __state)
        { __state = _suppressed; _suppressed |= suppressActionStackResolve; }

        [HarmonyFinalizer, HarmonyPatch(typeof(CombatEngineHelper), "ProcStatusEffect")]
        private static void Restore(bool __state) { _suppressed = __state; }

        private static RNG PassingRoll()
        {
            if (!_passingSeed.HasValue)
            {
                int seed = 0;
                while (new RNG(seed).Range(0, 100) != 0) seed++;
                _passingSeed = seed;
            }
            return new RNG(_passingSeed.Value);
        }

        [HarmonyPostfix, HarmonyPatch(typeof(CombatEngineHelper), "CheckProcShouldFire")]
        private static void Observe(EntityHandle attachedUnitHandle, Data.StatusEffectData statusEffectData,
            ProcType procType, Data.StatusEffectData.ProcEffect procEffect, int procEffectIndex,
            StatusEffectState statusEffectState, IReadOnlyList<Data.ActionTagData> matchingTags,
            Data.StatusEffectData triggeredByStatusEffect, Data.WorldGen.Chunk triggeredByChunkUnlock,
            Data.StageBookData triggeredByBookSelected, WorldState.IReadonly worldStateRo,
            AssetLibrary assetLibrary, WorldEngine worldEngine, Data.PlayerRecordVariableData playerRecordVariableData,
            bool allowPlayerProcOnNearDeadUnits, bool __result)
        {
            if (_checking || _suppressed || !ReferenceEquals(_active, worldStateRo) || !worldEngine.IsDoingCombatPreview
                || procEffect.ChanceToProc <= 0 || procEffect.ChanceToProc >= 100) return;
            try
            {
                _checking = true;
                // Reuse every native eligibility gate with an independent passing roll.
                // This check is read-only; the original simulation keeps its actual roll.
                bool eligible = __result || CombatEngineHelper.CheckProcShouldFire(attachedUnitHandle,
                    statusEffectData, procType, procEffect, procEffectIndex, statusEffectState, matchingTags,
                    triggeredByStatusEffect, triggeredByChunkUnlock, triggeredByBookSelected, worldStateRo,
                    assetLibrary, PassingRoll(), worldEngine, playerRecordVariableData, allowPlayerProcOnNearDeadUnits);
                if (eligible) Collect(attachedUnitHandle, statusEffectData, procEffect, statusEffectState, worldStateRo, assetLibrary);
            }
            catch (Exception error) { Plugin.Log.LogError($"[preview:chance] {error}"); }
            finally { _checking = false; }
        }

        internal static void Collect(EntityHandle attached, Data.StatusEffectData parent,
            Data.StatusEffectData.ProcEffect proc, StatusEffectState state, WorldState.IReadonly world, AssetLibrary library)
        {
            var list = Read(world);
            foreach (var action in proc.GetActionDataList())
            {
                var actionState = ActionState.CreateCollectDamageForStatusEffect(state.SourceUnitEntityHandle,
                    attached, state, parent, action, DamagePreviewType.StatusEffectState);
                var parameters = new Data.ActionNodeMethodParameters(actionState, action, null, null, world, library);
                Data.ActionNodeBase node = action.GetActionGraph()?.nodes.OfType<ActionNodeEntry>().FirstOrDefault();
                var visited = new HashSet<Data.ActionNodeBase>();
                while (node != null && visited.Add(node) && visited.Count <= 256)
                {
                    if (Extras.TryGetValue(world, out var extras))
                        CollectOther(node, parameters, world, library, proc.ChanceToProc, extras);
                    bool removed = node is RemoveStatusActionNode;
                    if (node is AddStatusActionNode || removed || node is AddStatusToTeamActionNode)
                    {
                        string id = node.GetPortStatusEffectId("statusId", parameters);
                        int amount = node.GetPortInteger("amount", parameters);
                        var targets = node is AddStatusToTeamActionNode
                            ? world.GetUnitCombatDBRo().GetUnitsOnTeam(node.GetPortTeam("team", parameters))
                            : new[] { node.GetPortEntityHandle("unitEntityHandle", parameters) };
                        var source = removed ? state.SourceUnitEntityHandle : node.GetPortEntityHandle("sourceUnitEntityHandle", parameters);
                        if (source.IsInvalid && node is AddStatusToTeamActionNode) source = state.SourceUnitEntityHandle;
                        foreach (var target in targets)
                        {
                            var units = world.GetUnitCombatDBRo();
                            if (amount <= 0 || !units.GetHasEntity(target) || GameBufferSources.InvulnerableEnemy(target, world)
                                || !library.TryGetData<Data.StatusEffectData>(id, out var data, false)
                                || !removed && StatusEffectHelper.StatusIsCurrentlyOverwritten(target, data, world.GetStatusEffectDBRo(), library)) continue;
                            int existing = removed ? world.GetStatusEffectDBRo().GetNumStacks(target, id)
                                : data.CreateNewInstanceOnAdd ? 0 : world.GetStatusEffectDBRo().GetStatusEffects(target)
                                    .FirstOrDefault(effect => effect.StatusDataId == id
                                        && (!data.CreateNewInstancePerUnit || effect.SourceUnitEntityHandle == source))?.Stacks ?? 0;
                            int added = removed ? Math.Min(amount, existing) : data.MaxStacks > 0 && !data.CreateNewInstanceOnAdd
                                ? Math.Min(amount, Math.Max(0, data.MaxStacks - existing)) : amount;
                            if (added <= 0 || list.Any(c => c.Target == target.Handle && c.Source == source.Handle
                                && c.Id == id && c.Effect.Removed == removed && c.Effect.Chance == proc.ChanceToProc)) continue;
                            // A hidden status can carry a visible stat bonus, as with Stimulate.
                            bool additive = data.GetStatAdjustmentMode() == StatAdjustmentMode.Additive;
                            if (extras != null && (additive || (removed ? added == existing : existing == 0)))
                            {
                                foreach (var entry in data.StatEntries)
                                {
                                    if (entry.TryGetSourceHasStatusEffect(out var required)
                                        && world.GetStatusEffectDBRo().GetNumStacks(source, required.Guid) <= 0) continue;
                                    long delta = (long)entry.Value * (additive ? added : 1) * (removed ? -1 : 1);
                                    var stat = CombatChanges.Stat(units.GetTeam(target), entry.StatData, delta, data, removed);
                                    if (stat == null) continue;
                                    stat.Chance = proc.ChanceToProc;
                                    extras.Add((target.Handle, stat));
                                }
                            }
                            if (data.HideNotification || !GameBufferSources.StatusVisible(data.GetVisualizeInUILocation(),
                                units.GetTeam(target) == Team.Friendly, data.GetVisualizeInUILocation() == VisualizeInUILocation.VisibleForSourcePlayerOnly
                                && source == Exploration.NavigationCursor.Player)) continue;
                            list.Add(new Candidate { Target = target.Handle, Source = source.Handle, Id = id, Status = data,
                                Effect = new PreviewStatus { Name = GameText.Key(data.NameKey), Amount = added,
                                    Removed = removed, Chance = proc.ChanceToProc } });
                        }
                    }
                    node = node.GetExitNode(parameters);
                }
            }
        }

        // Recover eligible failed rolls without executing the action or changing its RNG.
        private static void CollectOther(Data.ActionNodeBase node, Data.ActionNodeMethodParameters args,
            WorldState.IReadonly world, AssetLibrary library, int chance, List<(int, CombatOutcome)> extras)
        {
            if (node is AddResourceActionNode || node is SubtractResourceActionNode || node is ModifyCurrentMovementAmountNode)
            {
                bool movement = node is ModifyCurrentMovementAmountNode;
                if (!movement && node.GetPortResourceType("resourceType", args) != ResourceType.ManaPoints) return;
                var unit = node.GetPortEntityHandle(node is SubtractResourceActionNode ? "targetUnitHandle" : "targetEntityHandle", args);
                if (!world.GetUnitCombatDBRo().GetHasEntity(unit)) return;
                int amount = node.GetPortInteger(movement ? "delta" : "amount", args);
                if (node is SubtractResourceActionNode) amount = -amount;
                if (movement && amount > 0 && world.GetUnitCombatDBRo().GetFunctionalStat(unit, StatDataGuids.MovementGainDisabled) > 0) return;
                if (amount < 0) amount = Math.Max(amount, -(movement
                    ? world.GetUnitCombatDBRo().GetFunctionalStat(unit, StatDataGuids.CurrentMovementAmount)
                    : world.GetUnitResourceDBRo().GetResourceCount(unit, ResourceType.ManaPoints)));
                if (amount != 0) extras.Add((unit.Handle, new CombatOutcome { Kind = movement ? "movement" : "will",
                    Id = movement ? StatDataGuids.CurrentMovementAmount : null, Amount = amount, Chance = chance }));
            }
            else if (node is ReduceAbilityCooldownActionNode || node is ReduceAllAbilitiesCooldownActionNode)
            {
                var unit = node.GetPortEntityHandle("ownerUnitHandle", args);
                var db = world.GetAbilityDBRo();
                bool all = node is ReduceAllAbilitiesCooldownActionNode;
                bool exclude = all && node.GetPortBool("excludeOriginAbility", args);
                var tags = new List<string>();
                if (all) node.GetPortActionTags("actionTags", args, tags);
                var selected = all ? null : node.GetPortAbilityData("abilityData", args);
                int amount = node.GetPortInteger(all ? "reduceCooldownByAmount" : "reduceCooldownTurnCountByAmount", args);
                foreach (var handle in db.GetAllAbilitiesInUse(unit))
                {
                    if (exclude && handle == db.GetSelectedAbilityInUse(unit)
                        || !AbilityDBHelper.TryGetAbilityInUse(unit, handle, db, library, out var ability)
                        || ability.CooldownTurnCount == 0 || !all && selected?.Guid != ability.Guid
                        || tags.Count > 0 && !ability.GetActionTags().Any(t => tags.Contains(t.Guid))) continue;
                    int before = db.GetAbilityCooldownTurnCount(unit, handle);
                    int delta = Math.Min(before, amount);
                    if (delta > 0) extras.Add((unit.Handle, new CombatOutcome { Kind = delta == before ? "ready" : "cooldown",
                        Name = GameText.Key(ability.NameKey), Id = ability.Guid, Amount = delta == before ? 0 : -delta, Chance = chance }));
                }
            }
            else if (node is SpawnPickupActionNode && node.TryGetPortPickupData("pickupData", args, out var pickup))
            {
                var unit = node.GetPortEntityHandle("ownerUnitHandle", args);
                extras.Add((unit.Handle, new CombatOutcome { Kind = "create_chance", Id = pickup.Guid,
                    Name = GameText.Key(pickup.NameKey), Chance = chance }));
            }
        }

        // The same helper also rolls automatically after a cast, on cooldown expiry
        // and at combat start. Only charge actions belong in the targeting preview.
        [ThreadStatic] private static bool _chargeAction;

        [HarmonyPatch]
        private static class ChargeAction
        {
            private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
            {
                yield return AccessTools.DeclaredMethod(typeof(RollCritForAbilityActionNode), nameof(RollCritForAbilityActionNode.Resolve));
                yield return AccessTools.DeclaredMethod(typeof(RollCritForRandomAbilityActionNode), nameof(RollCritForRandomAbilityActionNode.Resolve));
            }

            private static void Prefix(out bool __state)
            {
                __state = _chargeAction;
                _chargeAction = true;
            }

            private static void Finalizer(bool __state) => _chargeAction = __state;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(AbilityDBHelper), nameof(AbilityDBHelper.RollCritForAbility))]
        private static void Crit(EntityHandle playerUnitHandle, Handle<AbilityInUse> abilityInUseHandle,
            bool guaranteeCrit, WorldState worldState, AssetLibrary assetLibrary, bool allowOnCooldown)
        {
            if (!_chargeAction || !ReferenceEquals(_active, worldState)) return;
            try
            {
                var db = worldState.GetAbilityDBRo();
                if (!Extras.TryGetValue(worldState, out var extras)
                    || !AbilityDBHelper.TryGetAbilityInUse(playerUnitHandle, abilityInUseHandle, db, assetLibrary, out var ability)
                    || ability.CannotCrit || !db.TryGetAbilityInUseWillCrit(playerUnitHandle, abilityInUseHandle, out bool charged) || charged
                    || !allowOnCooldown && db.GetAbilityCooldownTurnCount(playerUnitHandle, abilityInUseHandle) != 0
                    || TutorialHelper.AreCritsBlockedForTutorial(worldState.GetWorldGenerationDBRo(), worldState.GetCombatZoneDBRo(), assetLibrary)) return;
                var units = worldState.GetUnitCombatDBRo();
                int chance = units.GetFunctionalStat(playerUnitHandle, StatDataGuids.CriticalHitChance);
                if (ability.TryGetCritChanceIncreasingStat(out var increase)) chance += units.GetFunctionalStat(playerUnitHandle, increase.Guid);
                if (guaranteeCrit) chance = 100;
                var owner = playerUnitHandle;
                if (chance > 0) extras.Add((owner.Handle, new CombatOutcome { Kind = "charge", Amount = 1,
                    Id = ability.Guid, Name = GameText.Key(ability.NameKey), Chance = Math.Min(100, chance) }));
            }
            catch (Exception e) { Plugin.Log.LogError("[preview:critical] " + e); }
        }

        // Associate actual rolled status deltas with their native proc/action nesting.
        // Those deltas must not reappear as guarantees alongside the chance notice.
        internal static Dictionary<WorldStateChange, int> RandomChanges(WorldStateChanges.IReadonly changes)
        {
            var result = new Dictionary<WorldStateChange, int>();
            var procs = new Dictionary<string, Queue<int>>();
            var actions = new Stack<int>();
            int chance = 100;
            foreach (var change in changes.WorldStateChangesListRo)
            {
                if (change is WorldStateChangeUnitStatusEffectAction proc)
                {
                    string key = proc.UnitEntityHandle.Handle + ":" + proc.StatusEffectData.Guid;
                    if (!procs.TryGetValue(key, out var queue)) procs[key] = queue = new Queue<int>();
                    queue.Enqueue(Math.Max(1, chance * proc.ProcEffect.ChanceToProc / 100));
                }
                else if (change is WorldStateChangeActionBegin begin)
                {
                    actions.Push(chance);
                    var status = begin.ActionState.GetStatusEffectData();
                    string key = begin.ActionState.GetTargetUnitHandle().Handle + ":" + status?.Guid;
                    if (status != null && procs.TryGetValue(key, out var queue) && queue.Count > 0)
                        chance = Math.Min(chance, queue.Peek());
                }
                else if (change is WorldStateChangeActionEnd) chance = actions.Count > 0 ? actions.Pop() : 100;
                else if (change is WorldStateChangeUnitFinishStatusEffectAction finish && finish.StatusEffectData != null)
                {
                    string key = finish.AttachedUnitHandle.Handle + ":" + finish.StatusEffectData.Guid;
                    if (procs.TryGetValue(key, out var queue) && queue.Count > 0) queue.Dequeue();
                }
                else if (chance < 100) result[change] = chance;
            }
            return result;
        }
    }
}
