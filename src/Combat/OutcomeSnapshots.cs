using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using FixedPointy;
using HarmonyLib;
using ShinyShoe.Ares;
using ShinyShoe.Ares.SharedSOs.ActionNodes;
using ShinyShoe.Ares.WorldHandle;
using ShinyShoe.SharedDataLoader;
using Data = ShinyShoe.Ares.SharedSOs;

namespace InkboundAccess.Combat
{
    // Native cooldown messages omit the binding and teleport messages omit the origin.
    // Attach copied values to the precise change, never to a unit's last action.
    [HarmonyPatch]
    internal static class OutcomeSnapshots
    {
        internal sealed class Snapshot
        {
            internal string AbilityId, Motion;
            internal int Before, After;
            internal FixVec2 Origin;
            internal EntityHandle Other = EntityHandle.InvalidEntity;
            internal bool Ignore;
        }

        private static readonly ConditionalWeakTable<WorldStateChange, Snapshot> Records =
            new ConditionalWeakTable<WorldStateChange, Snapshot>();
        internal static Snapshot Read(WorldStateChange change) => Records.TryGetValue(change, out var value) ? value : null;

        [HarmonyPatch(typeof(AbilityDBHelper), nameof(AbilityDBHelper.ReduceCooldownForAbility))]
        private static class Cooldown
        {
            [HarmonyPrefix]
            private static void Prefix(EntityHandle playerUnitHandle, Handle<AbilityInUse> abilityInUseHandle,
                WorldState worldState, WorldStateChanges worldStateChanges, out (int index, int turns) __state)
            {
                __state = (-1, 0);
                try
                {
                    __state = (worldStateChanges.WorldStateChangesListRo.Count,
                        worldState.GetAbilityDBRo().GetAbilityCooldownTurnCount(playerUnitHandle, abilityInUseHandle));
                }
                catch (Exception e) { Plugin.Log.LogError("[outcomes:cooldown] " + e); }
            }

            [HarmonyPostfix]
            private static void Postfix(EntityHandle playerUnitHandle, Handle<AbilityInUse> abilityInUseHandle,
                WorldState worldState, WorldStateChanges worldStateChanges, ref (int index, int turns) __state)
            {
                try
                {
                    var changes = worldStateChanges.WorldStateChangesListRo;
                    var db = worldState.GetAbilityDBRo();
                    if (__state.index < 0 || __state.index >= changes.Count
                        || !(changes[__state.index] is WorldStateChangeModifyAbilityCooldowns change)
                        || !db.TryGetAbilityInUseDataId(playerUnitHandle, abilityInUseHandle, out string id, false)) return;
                    Records.Add(change, new Snapshot { AbilityId = id, Before = __state.turns,
                        After = Math.Max(0, __state.turns + change.Amount) });
                }
                catch (Exception e) { Plugin.Log.LogError("[outcomes:cooldown] " + e); }
            }
        }

        // ClearCritForAllAbilities emits a consumption for every slot, including uncharged ones.
        [HarmonyPatch(typeof(AbilityDBHelper), nameof(AbilityDBHelper.ClearCritForAllAbilities))]
        private static class ClearCharges
        {
            [HarmonyPrefix]
            private static void Prefix(EntityHandle playerUnitHandle, AbilityDB abilityDb, WorldStateChanges worldStateChanges,
                out (int start, HashSet<int> charged) __state)
            {
                __state = default;
                try
                {
                    var charged = new HashSet<int>();
                    foreach (var handle in abilityDb.GetAllAbilitiesInUse(playerUnitHandle))
                        if (abilityDb.TryGetAbilityInUseWillCrit(playerUnitHandle, handle, out bool value) && value)
                            charged.Add(handle.RawInt);
                    __state = (worldStateChanges.WorldStateChangesListRo.Count, charged);
                }
                catch (Exception e) { Plugin.Log.LogError("[outcomes:charges] " + e); }
            }

            [HarmonyPostfix]
            private static void Postfix(WorldStateChanges worldStateChanges, ref (int start, HashSet<int> charged) __state)
            {
                if (__state.charged == null) return;
                try
                {
                    foreach (var change in worldStateChanges.WorldStateChangesListRo.Skip(__state.start)
                        .OfType<WorldStateChangeUnitConsumedCritForAbility>())
                        if (__state.charged.Contains(change.AbilityInUseHandle.RawInt)) Records.Add(change, new Snapshot());
                }
                catch (Exception e) { Plugin.Log.LogError("[outcomes:charges] " + e); }
            }
        }

        [HarmonyPatch(typeof(AIMoveHelper), "TranslateImpl")]
        private static class Teleport
        {
            [HarmonyPrefix]
            private static void Prefix(EntityHandle teleportingUnitEntityHandle, bool triggerWorldStateChange, WorldState worldState,
                WorldStateChanges worldStateChanges, out (int start, FixVec2 origin) __state)
            {
                __state = (-1, FixVec2.Zero);
                if (!triggerWorldStateChange) return;
                try
                {
                    __state = (worldStateChanges.WorldStateChangesListRo.Count,
                        worldState.GetWorldBoardDBRo().GetEntityPosition(teleportingUnitEntityHandle));
                }
                catch (Exception e) { Plugin.Log.LogError("[outcomes:origin] " + e); }
            }

            [HarmonyPostfix]
            private static void Postfix(WorldStateChanges worldStateChanges, ref (int start, FixVec2 origin) __state)
            {
                try
                {
                    var changes = worldStateChanges.WorldStateChangesListRo;
                    if (__state.start >= 0 && __state.start < changes.Count
                        && changes[__state.start] is WorldStateChangeTeleportUnit move)
                        Records.Add(move, new Snapshot { Origin = __state.origin, Motion = "teleport" });
                }
                catch (Exception e) { Plugin.Log.LogError("[outcomes:teleport] " + e); }
            }
        }

        [HarmonyPatch(typeof(PushOrPullUnitActionNode), nameof(PushOrPullUnitActionNode.Resolve))]
        private static class PushPull
        {
            [HarmonyPrefix]
            private static void Prefix(WorldStateChanges worldStateChanges, out int __state)
                => __state = worldStateChanges?.WorldStateChangesListRo.Count ?? -1;

            [HarmonyPostfix]
            private static void Postfix(PushOrPullUnitActionNode __instance, Data.ActionNodeMethodParameters methodParams,
                WorldStateChanges worldStateChanges, int __state)
            {
                try
                {
                    if (__state < 0 || methodParams.isPreview) return;
                    var move = worldStateChanges.WorldStateChangesListRo.Skip(__state).OfType<WorldStateChangeTeleportUnit>().FirstOrDefault();
                    if (move != null && Read(move) is Snapshot snap)
                        snap.Motion = __instance.GetPortBool("pushUnit", methodParams) ? "push" : "pull";
                }
                catch (Exception e) { Plugin.Log.LogError("[outcomes:push] " + e); }
            }
        }

        [HarmonyPatch(typeof(SwapUnitPositionActionNode), nameof(SwapUnitPositionActionNode.Resolve))]
        private static class Swap
        {
            [HarmonyPrefix]
            private static void Prefix(WorldStateChanges worldStateChanges, out int __state)
                => __state = worldStateChanges?.WorldStateChangesListRo.Count ?? -1;

            [HarmonyPostfix]
            private static void Postfix(WorldStateChanges worldStateChanges, int __state)
            {
                try
                {
                    if (__state < 0) return;
                    var moves = worldStateChanges.WorldStateChangesListRo.Skip(__state).OfType<WorldStateChangeTeleportUnit>().ToList();
                    // An immovable participant makes the game perform a single ordinary teleport.
                    if (moves.Count != 2 || Read(moves[0]) != null || Read(moves[1]) != null) return;
                    Records.Add(moves[0], new Snapshot { Motion = "swap", Other = moves[1].UnitHandle });
                    Records.Add(moves[1], new Snapshot { Ignore = true });
                }
                catch (Exception e) { Plugin.Log.LogError("[outcomes:swap] " + e); }
            }
        }
    }
}
