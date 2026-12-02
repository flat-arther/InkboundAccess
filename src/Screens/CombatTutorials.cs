using InkboundAccess.Combat;
using InkboundAccess.Exploration;
using ShinyShoe;
using ShinyShoe.Ares;

namespace InkboundAccess.Screens
{
    // Observe authoritative local combat state; never move the character or advance the simulation.
    internal static class CombatTutorials
    {
        private static float _nextPoll;

        internal static void Observe(WorldState.IReadonly world, EntityHandle player)
        {
            if (UnityEngine.Time.unscaledTime < _nextPoll) return;
            _nextPoll = UnityEngine.Time.unscaledTime + .1f;
            var units = world.GetUnitCombatDBRo();
            if (!units.GetCombatZoneEntityHandle(player).IsValid || units.GetIsDead(player)
                || WorldEngineHelper.GetTurnPhase(world, player) != TurnPhase.PlayerTurn
                || units.GetHasEndedTurnState(player)) return;
            if (TutorialExplanations.Needs("groundhazards"))
            {
                // The hazard must cover the player, not merely exist in the arena.
                var position = world.GetWorldBoardDBRo().GetEntityPosition(player);
                foreach (var zone in ThreatZones.Collect(world, player))
                    if (zone.Ground && ThreatZones.Covers(zone, world, player, position))
                    { TutorialExplanations.Queue("groundhazards"); break; }
            }
            // Catch a charge that was already ready before its event could be observed.
            if (TutorialExplanations.Needs("crit"))
                foreach (var ability in world.GetAbilityDBRo().GetAllAbilitiesInUse(player))
                    if (world.GetAbilityDBRo().TryGetAbilityInUseWillCrit(player, ability, out var ready) && ready)
                    { TutorialExplanations.Queue("crit"); break; }
        }
    }
}
