using FixedPointy;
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

        internal static string Shape(ShinyShoe.Ares.SharedSOs.TargetInfo.IReadonly info)
        {
            var mode = info.GetRangeMode();
            bool gap = info.GetRangeRo().GetMinRange().ToFloat() > 0;
            switch (mode)
            {
                case RangeMode.StraightLine: return gap ? "aimgap" : "aimfixed";
                case RangeMode.StraightLineVariableRange:
                    return gap ? "aimgap" : ZoneShapeText.Origin(info) != null ? "aimshard" : "aimvariable";
                case RangeMode.SecondaryStraightLine:
                case RangeMode.SecondarySkillshot: return gap ? "aimgap" : "aimpast";
                case RangeMode.Cone:
                    if (info.GetWidth().ToFloat() >= 360) return gap ? "aimring" : "aimself";
                    return gap ? "aimgap" : "aimcone";
                case RangeMode.DynamicTorus: return "aimring";
                case RangeMode.SkillShot: return gap ? "aimgap" : "aimshot";
                case RangeMode.Bounce_PlayerOnly:
                case RangeMode.Spread_PlayerOnly: return gap ? "aimgap" : "aimchain";
                case RangeMode.RuhnstoneStraightLineTargetLimit: return gap ? "aimgap" : "aimcharge";
                case RangeMode.RadialDistance: return "aimcircle";
                case RangeMode.ScaledRadialDistance: return info.GetRangeRo().GetMaxRange().ToFloat() > 0 ? "aimcircle" : "aimself";
                case RangeMode.DirectUnit: return gap ? "aimring" : "aimself";
                case RangeMode.TotemRadialDistance: return "aimshardaura";
                default: return null;
            }
        }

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
