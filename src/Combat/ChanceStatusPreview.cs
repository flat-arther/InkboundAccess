using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using ShinyShoe;
using ShinyShoe.Ares;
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
                                || !library.TryGetData<Data.StatusEffectData>(id, out var data, false) || data.HideNotification
                                || !GameBufferSources.StatusVisible(data.GetVisualizeInUILocation(), units.GetTeam(target) == Team.Friendly,
                                    data.GetVisualizeInUILocation() == VisualizeInUILocation.VisibleForSourcePlayerOnly
                                        && source == Exploration.NavigationCursor.Player)
                                || !removed && StatusEffectHelper.StatusIsCurrentlyOverwritten(target, data, world.GetStatusEffectDBRo(), library)) continue;
                            int existing = removed ? world.GetStatusEffectDBRo().GetNumStacks(target, id)
                                : data.CreateNewInstanceOnAdd ? 0 : world.GetStatusEffectDBRo().GetStatusEffects(target)
                                    .FirstOrDefault(effect => effect.StatusDataId == id
                                        && (!data.CreateNewInstancePerUnit || effect.SourceUnitEntityHandle == source))?.Stacks ?? 0;
                            int added = removed ? Math.Min(amount, existing) : data.MaxStacks > 0 && !data.CreateNewInstanceOnAdd
                                ? Math.Min(amount, Math.Max(0, data.MaxStacks - existing)) : amount;
                            if (added <= 0 || list.Any(c => c.Target == target.Handle && c.Source == source.Handle
                                && c.Id == id && c.Effect.Removed == removed && c.Effect.Chance == proc.ChanceToProc)) continue;
                            list.Add(new Candidate { Target = target.Handle, Source = source.Handle, Id = id, Status = data,
                                Effect = new PreviewStatus { Name = GameText.Key(data.NameKey), Amount = added,
                                    Removed = removed, Chance = proc.ChanceToProc } });
                        }
                    }
                    node = node.GetExitNode(parameters);
                }
            }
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
                else if (chance < 100 && (change is WorldStateChangeUnitAddStatusEffectStacks || change is WorldStateChangeUnitRemoveStatusEffectStacks))
                    result.Add(change, chance);
            }
            return result;
        }
    }
}
