using System;
using System.Runtime.CompilerServices;
using HarmonyLib;
using ShinyShoe.Ares;

namespace InkboundAccess.Events
{
    // The native ToggleEnemyInteractabilityState event incorrectly supplies false
    // for every flag. Preserve the actual old/new immunity with that exact event,
    // including when several transitions resolve before the client presents them.
    // Prediction objects are never announced unless they reach the real queue.
    internal static class ImmunityTransitions
    {
        private sealed class Transition
        {
            internal bool Before, After;
        }

        private static readonly ConditionalWeakTable<WorldStateChangeUnitInteractabilityStateChanged, Transition>
            Changes = new ConditionalWeakTable<WorldStateChangeUnitInteractabilityStateChanged, Transition>();

        internal static bool TryRead(WorldStateChangeUnitInteractabilityStateChanged change, out bool immune)
        {
            immune = false;
            if (!Changes.TryGetValue(change, out var transition)) return false;
            Changes.Remove(change);
            immune = transition.After;
            return transition.Before != transition.After;
        }

        [HarmonyPatch(typeof(CombatEngineHelper), nameof(CombatEngineHelper.ToggleEnemyInteractabilityState))]
        private static class TogglePatch
        {
            [HarmonyPrefix]
            private static void Prefix(EntityHandle entityHandle, UnitCombatDB unitCombatDb, out bool? __state)
            {
                __state = null;
                try { __state = unitCombatDb.GetInvulnerable(entityHandle); }
                catch (Exception e) { Plugin.Log.LogError("[events:immunity-before] " + e); }
            }

            [HarmonyPostfix]
            private static void Postfix(EntityHandle entityHandle, UnitCombatDB unitCombatDb,
                WorldStateChanges worldStateChanges, ref bool? __state)
            {
                try
                {
                    if (!__state.HasValue || !worldStateChanges.TryGetMostRecentWorldStateChangeOfType<WorldStateChangeUnitInteractabilityStateChanged>(out var change)
                        || change.UnitHandle != entityHandle) return;
                    Changes.Add(change, new Transition { Before = __state.Value, After = unitCombatDb.GetInvulnerable(entityHandle) });
                }
                catch (Exception e) { Plugin.Log.LogError("[events:immunity-after] " + e); }
            }
        }
    }
}
