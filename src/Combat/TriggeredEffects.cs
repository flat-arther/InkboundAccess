using System.Collections.Generic;
using InkboundAccess.Buffers;
using ShinyShoe.Ares;
using Data = ShinyShoe.Ares.SharedSOs;

namespace InkboundAccess.Combat
{
    // Consume actual simulation changes, not inferred status/proc descriptions. A new bomb or
    // pool is subsequently discovered through its own native entity/intent lifetime.
    internal static class TriggeredEffects
    {
        internal sealed class StatusSource
        {
            internal EntityHandle Owner;
            internal Data.StatusEffectData Status;
            internal int Stacks;
        }

        internal static bool ExternalHostile(EntityHandle owner, EntityHandle local,
            WorldState.IReadonly current, WorldState.IReadonly simulated)
        {
            if (owner == local) return false;
            var units = current.GetUnitCombatDBRo();
            if (!units.GetHasEntity(owner)) units = simulated.GetUnitCombatDBRo();
            return units.GetHasEntity(owner) && units.GetTeam(owner) != Team.None
                && TeamAlignmentHelper.GetTeamAlignment(units.GetTeam(owner),
                    current.GetUnitCombatDBRo().GetTeam(local)) == TeamAlignment.Opponent;
        }

        internal static List<StatusSource> Statuses(WorldState.IReadonly current, WorldState.IReadonly simulated,
            WorldStateChanges.IReadonly changes, EntityHandle local)
        {
            var result = new List<StatusSource>();
            foreach (var change in changes.WorldStateChangesListRo)
            {
                if (!(change is WorldStateChangeUnitAddStatusEffectStacks gain) || gain.TargetUnitEntityHandle != local
                    || gain.StacksAdded <= 0 || gain.StatusEffectData == null
                    || gain.StatusEffectData.HideNotification
                    || !GameBufferSources.StatusVisible(gain.StatusEffectData.GetVisualizeInUILocation(), true, false)
                    || !ExternalHostile(gain.CasterUnitEntityHandle, local, current, simulated)) continue;
                var source = result.Find(s => s.Owner == gain.CasterUnitEntityHandle && s.Status.Guid == gain.StatusEffectData.Guid);
                if (source == null) result.Add(source = new StatusSource { Owner = gain.CasterUnitEntityHandle, Status = gain.StatusEffectData });
                source.Stacks += gain.StacksAdded;
            }
            return result;
        }
    }
}
