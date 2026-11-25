using System.Collections.Generic;
using System.Linq;
using InkboundAccess.Buffers;
using InkboundAccess.Exploration;
using InkboundAccess.Localization;
using InkboundAccess.Screens;
using ShinyShoe.Ares;
using Data = ShinyShoe.Ares.SharedSOs;

namespace InkboundAccess.Combat
{
    internal static class TeamThreats
    {
        // Native wrapper status/unlock gates. Positional/random selection is deliberately not
        // run against the live world: those targets are eligible, not a promised result.
        internal static bool Eligible(EntityHandle owner, EntityHandle target, Data.AbilityData ability,
            WorldState.IReadonly world, out bool movementIndependent)
        {
            movementIndependent = true;
            var units = world.GetUnitCombatDBRo();
            if (!units.GetHasEntity(owner) || !units.GetHasEntity(target) || units.GetIsDead(owner) || units.GetIsDead(target)
                || units.GetIsDespawned(owner) || units.GetIsDespawned(target) || units.IsPreSpawned(owner)
                || units.IsPreSpawned(target) || units.GetIsUnitSuspended(owner) || units.GetIsUnitSuspended(target)
                || units.GetCombatZoneEntityHandle(owner) != units.GetCombatZoneEntityHandle(target)) return false;
            bool found = false;
            foreach (var wrapper in ability.GetActionDataWrappers())
            {
                if (wrapper.GetSelfOnly() || !ActionEligible(owner, target, wrapper, world)) continue;
                found = true;
                movementIndependent &= wrapper.GetTargetFilterMode() == TargetFilterMode.None;
            }
            return found;
        }

        internal static bool ActionEligible(EntityHandle owner, EntityHandle target, Data.ActionDataWrapper wrapper,
            WorldState.IReadonly world)
        {
            var units = world.GetUnitCombatDBRo();
            var alignment = TeamAlignmentHelper.GetTeamAlignment(units.GetTeam(owner), units.GetTeam(target));
            if (wrapper.GetSelfOnly() ? owner != target : (wrapper.GetTeamAlignment() & alignment) == 0) return false;
            var statuses = world.GetStatusEffectDBRo();
            var unlock = wrapper.GetUnlockedByStatusEffect();
            if (unlock != null && !statuses.TryFindStatusEffectInstanceHandle(owner, unlock.Guid, out var unused)) return false;
            var required = wrapper.GetRequiredStatusEffectFilter();
            var excluded = wrapper.GetExcludedStatusEffectFilter();
            int included = 0, blocked = 0;
            foreach (var status in statuses.GetStatusEffects(target))
            {
                if (required.Contains(status.StatusDataId)) included++;
                if (excluded.Contains(status.StatusDataId)) blocked++;
            }
            if (wrapper.RequiresAllIncludedStatuses ? included != required.Count : required.Count > 0 && included == 0) return false;
            if (wrapper.RequiresAllExcludedStatuses ? excluded.Count > 0 && blocked == excluded.Count : blocked > 0) return false;
            return wrapper.GetAction()?.GetActionGraph() != null;
        }

        internal static bool Affects(ThreatZones.Zone threat, EntityHandle target, WorldState.IReadonly world,
            out bool movementIndependent) => Eligible(threat.Owner, target, threat.Intent.Ability, world, out movementIndependent)
                && ShinyShoe.AIIntentUISystemHelper.HasPredictedTargetInRange(world, threat.Owner, target,
                    threat.Intent.Ability.GetTargetInfo(), threat.Target);

        internal static string Timing(ThreatZones.Zone threat, WorldState.IReadonly world)
        {
            var state = world.GetAIActionIntentDBRo().GetAIActionIntentState(threat.Owner);
            return state != null && state.TryGetRegularIntentState(out var regular, out var unused)
                && regular.ActionTiming == AIActionTimingType.OnNextTurn
                ? Loc.T("buffers.attack_next_turn") : Loc.T("buffers.attack_immediate");
        }

        internal static string Movement(bool independent) => Loc.T(independent ? "threat.team_no_escape" : "threat.team_selection");

        internal static string TargetNames(ThreatZones.Zone threat, WorldState.IReadonly world)
        {
            var names = GameBufferSources.Party(world).Where(target => Affects(threat, target, world, out var unused))
                .Select(target => Message.Raw(GameBufferSources.PartyName(target, world))).ToArray();
            return names.Length == 0 ? Loc.T("buffers.affects_none") : Message.Join("\n", names).Resolve();
        }

        internal static string Description(ThreatZones.Zone threat, WorldState.IReadonly world)
        {
            var targets = GameBufferSources.Party(world).Where(target => Affects(threat, target, world, out var unused)).ToArray();
            bool independent = targets.Length > 0 && targets.All(target => Eligible(threat.Owner, target, threat.Intent.Ability, world, out bool value) && value);
            return Message.Join("\n", Message.Raw(Loc.T("threat.team_wide")), Message.Raw(Timing(threat, world)),
                Message.Raw(Movement(independent)), Message.Raw(Loc.T("threat.team_targets", new
                { names = TargetNames(threat, world) })),
                Message.Raw(GameText.Key(threat.Intent.Ability.DescriptionKey))).Resolve();
        }
    }
}
