using System;
using System.Linq;
using FixedPointy;
using InkboundAccess.Combat;
using InkboundAccess.Localization;
using InkboundAccess.Screens;
using ShinyShoe.Ares;
using Point = InkboundAccess.Exploration.ZoneBoundary.Point;

namespace InkboundAccess.Exploration
{
    // Space (character) and Z (cursor) outside aiming. In combat: where to step, then what covers
    // the position, from the hazard audio's danger union and clear-point search. Outside combat:
    // the zone at that position. Never moves the player.
    internal static class HazardReadout
    {
        private static readonly HazardField Field = new HazardField();

        internal static string Read(bool detailed, bool cursor)
        {
            if (!WorldModel.Available) return Loc.T("zones.no_zone");
            var world = NavigationCursor.World;
            var local = NavigationCursor.Player;
            var position = cursor ? NavigationCursor.Position : world.GetWorldBoardDBRo().GetEntityPosition(local);
            if (!NavigationCursor.InCombat)
                return RoomZones.At(world, local, position)?.Name ?? Loc.T("zones.no_zone");
            string guidance;
            try { guidance = Guidance(world, local, position, detailed, cursor); }
            catch (Exception e) { Plugin.Log.LogError($"[hazard-readout] {e}"); guidance = null; }
            finally { Field.Clear(); }
            return Message.Join("\n", Message.Raw(guidance),
                Message.Raw(detailed ? ZoneDetails.Read(position) : Concise(position))).Resolve();
        }

        private static string Guidance(WorldState.IReadonly world, EntityHandle local, FixVec2 position, bool detailed, bool cursor)
        {
            var origin = new Point(position.X.ToFloat(), position.Y.ToFloat());
            HazardAudioSystem.CollectField(world, local, position, Field, null, includeBandLayers: detailed);
            int depth = Field.Count(origin);
            if (depth == 0) return null;
            int target = detailed ? depth - 1 : 0;
            var actual = world.GetWorldBoardDBRo().GetEntityPosition(local);
            var character = new Point(actual.X.ToFloat(), actual.Y.ToFloat());
            var combatZone = world.GetUnitCombatDBRo().GetCombatZoneEntityHandle(local);
            using var navigation = new HazardNavigation(world, local, combatZone);
            // Destinations must be reachable by the character, even when measured from the cursor.
            if (!Field.TryClosest(origin, 15, p => Field.Count(p) <= target, navigation.Allowed, out var destination, remote: cursor))
                return Loc.T(target == 0 ? "hazard_readout.no_clear" : "hazard_readout.no_fewer");
            var delta = destination - origin;
            string where = PositionReadout.Describe(delta.X, delta.Z);
            int destinationDepth = Field.Count(destination);
            string line = destinationDepth == 0 ? Loc.T("hazard_readout.clear_ground", new { position = where })
                : Loc.T(destinationDepth == 1 ? "hazard_readout.one" : "hazard_readout.fewer",
                    new { count = destinationDepth, position = where });
            return Message.Join("\n", Message.Raw(line), Message.Raw(navigation.AllowedAfterCommit(destination, character)
                ? null : Loc.T("hazard_readout.after_commit"))).Resolve();
        }

        private static string Concise(FixVec2 position)
        {
            var app = WorldModel.Application;
            GameText.Localization = app.GetLocalizationRo();
            var world = new WorldState();
            app.WorldClient.GetPredictedWorldStateCopy(world);
            var local = NavigationCursor.Player;
            world.GetWorldBoardDB().SetEntityPosition(local, position);
            // Hazards with damage, then friendly auras by name only. Spawn markers stay in the detailed read.
            var all = CursorZones.Collect(world, local, position, concise: true);
            var zones = all.Where(zone => zone.Danger)
                .Concat(all.Where(zone => !zone.Danger && zone.Id.StartsWith("aura:", StringComparison.Ordinal))).ToArray();
            return zones.Length == 0 ? Loc.T("zones.none")
                : Message.Join("\n", zones.Select(zone => Message.Raw(zone.Speech)).ToArray()).Resolve();
        }
    }
}
