using System.Collections.Generic;
using InkboundAccess.Buffers;
using ShinyShoe.Ares;
using Data = ShinyShoe.Ares.SharedSOs;

namespace InkboundAccess.Combat
{
    // Combine actual simulation changes with eligible native status chances. A new bomb
    // or pool is subsequently discovered through its own native entity/intent lifetime.
    internal static class TriggeredEffects
    {
        internal sealed class StatusSource
        {
            internal EntityHandle Owner;
            internal Data.StatusEffectData Status;
            internal int Stacks;
            internal int Chance = 100;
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
            var random = ChanceStatusPreview.RandomChanges(changes);
            foreach (var change in changes.WorldStateChangesListRo)
            {
                if (!(change is WorldStateChangeUnitAddStatusEffectStacks gain) || gain.TargetUnitEntityHandle != local
                    || gain.StacksAdded <= 0 || gain.StatusEffectData == null
                    || gain.StatusEffectData.HideNotification
                    || !GameBufferSources.StatusVisible(gain.StatusEffectData.GetVisualizeInUILocation(), true, false)
                    || !ExternalHostile(gain.CasterUnitEntityHandle, local, current, simulated)) continue;
                int chance = random.TryGetValue(change, out var rate) ? rate : 100;
                var source = result.Find(s => s.Owner == gain.CasterUnitEntityHandle && s.Status.Guid == gain.StatusEffectData.Guid && s.Chance == chance);
                if (source == null) result.Add(source = new StatusSource { Owner = gain.CasterUnitEntityHandle, Status = gain.StatusEffectData, Chance = chance });
                source.Stacks += gain.StacksAdded;
            }
            foreach (var candidate in ChanceStatusPreview.Read(simulated))
            {
                var owner = new EntityHandle(candidate.Source);
                if (candidate.Target != local.Handle || candidate.Effect.Removed || !ExternalHostile(owner, local, current, simulated)) continue;
                if (!result.Exists(s => s.Owner == owner && s.Status.Guid == candidate.Id && s.Chance == candidate.Effect.Chance))
                    result.Add(new StatusSource { Owner = owner, Status = candidate.Status, Stacks = candidate.Effect.Amount,
                        Chance = candidate.Effect.Chance });
            }
            return result;
        }
    }
}
