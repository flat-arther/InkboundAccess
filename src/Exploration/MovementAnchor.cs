using System.Collections.Generic;
using FixedPointy;
using InkboundAccess.Localization;
using ShinyShoe;
using ShinyShoe.Ares;
using UnityEngine;

namespace InkboundAccess.Exploration
{
    internal static class MovementAnchor
    {
        // Reserved scanner point, distinct from real entities and telegraph IDs (int.MinValue upward).
        internal const int ScannerId = -2;

        internal static bool Available(WorldState.IReadonly world, EntityHandle player)
            => world.GetUnitCombatDBRo().GetCombatZoneEntityHandle(player).IsValid
                && WorldEngineHelper.GetTurnPhase(world, player)?.IsCombatActive() == true;

        internal static bool OutOfRange(WorldState.IReadonly world, EntityHandle player, FixVec2 position)
        {
            if (!Available(world, player)) return false;
            var units = world.GetUnitCombatDBRo();
            WorldEngineHelper.CalculateMaxMovementRadiusForPlayer(player, units, out var radius, out var unused);
            var distance = (position - units.GetLastWorldPositionInCombat(player)).GetMagnitude();
            // Native movement clamps points at the maximum radius inward; the origin itself remains reachable.
            return distance > Fix.Zero && distance >= radius;
        }

        internal static void Add(List<ScanItem> items, WorldState.IReadonly world, EntityHandle player, Vector3 origin)
        {
            if (!Available(world, player)) return;
            var position = world.GetUnitCombatDBRo().GetLastWorldPositionInCombat(player).FixVec2ToVector3();
            var item = new ScanItem { Id = ScannerId, Name = Loc.T("movement.anchor"),
                Description = Loc.T("movement.anchor_description"), Position = position, IsZone = true };
            item.IsHere = item.DistanceTo(origin) < .05f;
            item.Nodes.Add("combat.anchor");
            items.Add(item);
        }

        internal static bool CanRead => Available(NavigationCursor.World, NavigationCursor.Player);
        internal static bool CanReturn => CanRead && MovementReady();

        // Match MovementSystem.Update's native gates, retaining modal, loading and movement locks.
        private static bool MovementReady()
        {
            var app = WorldModel.Application;
            return NavigationCursor.Active && app.Movement.IsPlayerTurn
                && !NavigationCursor.World.GetUnitCombatDBRo().GetHasEndedTurnState(NavigationCursor.Player)
                && app.Movement.IsMovementAllowed && !app.RunSim.IsMovementInputLocked
                && !app.GamepadUIContextSystem.Mode.BlocksWorldInputs()
                && !app.Screens.IsAnyScreenBlockingInput(app.Screens);
        }

        internal static void Read()
        {
            var world = NavigationCursor.World;
            var player = NavigationCursor.Player;
            if (!Available(world, player)) { NavigationCursor.Announce(Loc.T("movement.no_anchor")); return; }
            var delta = world.GetUnitCombatDBRo().GetLastWorldPositionInCombat(player) - world.GetWorldBoardDBRo().GetEntityPosition(player);
            NavigationCursor.Announce(Loc.T("movement.anchor_position", new { position = PositionReadout.Describe(delta) }));
        }

        internal static void Return()
        {
            var app = WorldModel.Application;
            var world = NavigationCursor.World;
            var player = NavigationCursor.Player;
            if (!Available(world, player)) { NavigationCursor.Announce(Loc.T("movement.no_anchor")); return; }
            if (!MovementReady()) { NavigationCursor.Announce(Loc.T("nav.cannot_move")); return; }
            ScannerMovement.Clear();
            app.WorldClient.BufferWorldCommand(new WorldCommandRecenterCombatPosition(player));
        }
    }
}
