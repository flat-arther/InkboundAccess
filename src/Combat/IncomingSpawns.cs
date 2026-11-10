using System.Collections.Generic;
using System.Linq;
using FixedPointy;
using InkboundAccess.Exploration;
using InkboundAccess.Localization;
using ShinyShoe.Ares;
using Point = InkboundAccess.Exploration.ZoneBoundary.Point;

namespace InkboundAccess.Combat
{
    // Reinforcement puddles are pending native units whose bodies are intentionally hidden.
    // Inspect their intended unit footprint, never a fabricated damaging telegraph or future wave.
    internal static class IncomingSpawns
    {
        internal sealed class Zone
        {
            internal EntityHandle Owner;
            internal HazardShape Shape;
            internal string Key => "spawn:" + Owner.Handle;
        }

        private static readonly Dictionary<int, int> Numbers = new Dictionary<int, int>();
        private static string _context;

        internal static IEnumerable<Zone> Collect(WorldState.IReadonly world, EntityHandle local)
        {
            var units = world.GetUnitCombatDBRo();
            if (!units.GetHasEntity(local)) yield break;
            var combat = units.GetCombatZoneEntityHandle(local);
            if (!combat.IsValid || !world.GetCombatZoneDBRo().TryGetCombatStateRo(combat, out var state)
                || !state.GetTurnPhaseStateMachineRo().GetCurrentTurnPhase().IsCombatActive()) yield break;
            var board = world.GetWorldBoardDBRo();
            foreach (var owner in units.GetUnits().OrderBy(h => h.Handle))
            {
                if (!units.GetTeam(owner).HasFlag(Team.Enemy) || !units.IsPreSpawned(owner)
                    || units.GetIsInitialWave(owner) || units.GetCombatZoneEntityHandle(owner) != combat
                    || units.GetIsDead(owner) || units.GetIsDespawned(owner) || units.GetIsUnitSuspended(owner)
                    || !board.GetHasEntity(owner)) continue;
                var position = board.GetEntityPosition(owner);
                yield return new Zone { Owner = owner, Shape = new HazardShape
                    { Center = new Point(position.X.ToFloat(), position.Y.ToFloat()),
                        Outer = units.GetTargetingRadius(owner).ToFloat() } };
            }
        }

        internal static int Count(WorldState.IReadonly world, EntityHandle local) => Collect(world, local).Count();
        internal static string Total(WorldState.IReadonly world, EntityHandle local) => Loc.T("spawns.total", new { count = Count(world, local) });

        internal static bool IsAnnouncement(WorldStateChangeUnitAdded added, WorldState.IReadonly world, EntityHandle local) =>
            added.IsPreSpawning && !added.IsInitialWave && !added.IsDead && !added.IsResumingRun
            && added.Team.HasFlag(Team.Enemy) && added.CombatZoneHandle.IsValid
            && world.GetUnitCombatDBRo().GetHasEntity(local)
            && world.GetUnitCombatDBRo().GetCombatZoneEntityHandle(local) == added.CombatZoneHandle
            && world.GetCombatZoneDBRo().TryGetCombatStateRo(added.CombatZoneHandle, out var combat)
            && combat.GetTurnPhaseStateMachineRo().GetCurrentTurnPhase().IsCombatActive();

        internal static string Name(EntityHandle owner, WorldState.IReadonly world, EntityHandle local)
        {
            string context = world.GetWorldGenerationDBRo().GetStageGuid() + ":" + local.Handle + ":"
                + world.GetUnitCombatDBRo().GetCombatZoneEntityHandle(local).Handle;
            if (_context != context) { Numbers.Clear(); _context = context; }
            if (!Numbers.TryGetValue(owner.Handle, out int number)) Numbers.Add(owner.Handle, number = Numbers.Count + 1);
            return Loc.T("spawns.name", new { number });
        }
    }
}
