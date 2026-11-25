using System;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using ShinyShoe.Ares;
using Data = ShinyShoe.Ares.SharedSOs;

namespace InkboundAccess.Events
{
    internal static class EventActionContext
    {
        private sealed class Snapshot { internal int[] Reads; }
        private static readonly ConditionalWeakTable<WorldStateChangeActionBegin, Snapshot> Contexts
            = new ConditionalWeakTable<WorldStateChangeActionBegin, Snapshot>();

        internal static int[] Read(WorldStateChangeActionBegin change)
            => Contexts.TryGetValue(change, out var context) ? context.Reads : null;

        // ActionState retains a mutable StatusEffectState. Snapshot at emission, before
        // another proc can overwrite ContextTargetUnitEntityHandle in that same state.
        [HarmonyPatch(typeof(WorldStateChangeActionBegin), MethodType.Constructor,
            new[] { typeof(Data.ActionData), typeof(ActionState) })]
        private static class BeginPatch
        {
            [HarmonyPostfix]
            private static void Postfix(WorldStateChangeActionBegin __instance, ActionState setActionState)
            {
                try
                {
                    var status = setActionState.GetStatusEffectState();
                    var units = new[] { setActionState.GetCasterEntHandle(), setActionState.GetTargetUnitHandle(),
                        status?.ContextTargetUnitEntityHandle ?? EntityHandle.InvalidEntity };
                    Contexts.Add(__instance, new Snapshot { Reads = units.Where(u => u.IsValid).Select(u => u.Handle).Distinct().ToArray() });
                }
                catch (Exception e) { Plugin.Log.LogError("[events:action-context] " + e); }
            }
        }
    }
}
