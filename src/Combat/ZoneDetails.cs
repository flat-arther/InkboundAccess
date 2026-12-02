using System;
using System.Collections.Generic;
using System.Linq;
using FixedPointy;
using InkboundAccess.Buffers;
using InkboundAccess.Exploration;
using InkboundAccess.Localization;
using InkboundAccess.Screens;
using ShinyShoe;
using ShinyShoe.Ares;

namespace InkboundAccess.Combat
{
    // Explicit character inspection never moves the cursor or consumes automatic transition state.
    internal static class ZoneDetails
    {
        // Position is the character's actual position or the inspection cursor.
        internal static string Read(FixVec2 position)
        {
            if (!WorldModel.Available || !NavigationCursor.InCombat) return Loc.T("zones.none");
            var app = WorldModel.Application;
            GameText.Localization = app.GetLocalizationRo();
            var world = new WorldState();
            app.WorldClient.GetPredictedWorldStateCopy(world);
            var local = NavigationCursor.Player;
            world.GetWorldBoardDB().SetEntityPosition(local, position);
            var harmful = new List<Message>();
            var helpful = new List<Message>();
            foreach (var threat in ThreatZones.Collect(world, local).OrderBy(zone => zone.Owner.Handle))
            {
                if (threat.TeamWide || !ThreatZones.Covers(threat, world, local, position)) continue;
                int band = ThreatZones.DamageBand(threat, world, local, position);
                harmful.Add(Message.Join("\n",
                    Message.Raw(IncomingThreats.SourceName(threat.Owner, world)),
                    Message.Raw(band > 0 ? Loc.T("zones.band_position", new {
                        band, count = threat.Intent.Ability.GetTargetInfo().NumSegments }) : null),
                    Message.Join("\n", HazardBuffers.ThreatLines(threat, world).Select(text => Message.Raw(text)).ToArray())));
            }
            foreach (var aura in AuraZones.Collect(world, local).OrderBy(zone => zone.Owner.Handle).ThenBy(zone => zone.Aura.Guid))
            {
                if (!AuraZones.Covers(aura, local, world, position)) continue;
                var block = Message.Join("\n", Message.Raw(WorldObjectNames.Totem(aura.Data)),
                    Message.Raw(GameText.Key(aura.Aura.NameKey)),
                    Message.Join("\n", HazardBuffers.AuraLines(aura, world).Select(text => Message.Raw(text)).ToArray()));
                (aura.Hostile ? harmful : helpful).Add(block);
            }
            var point = new ZoneBoundary.Point(position.X.ToFloat(), position.Y.ToFloat());
            foreach (var spawn in IncomingSpawns.Collect(world, local))
                if (spawn.Shape.Contains(point)) helpful.Add(Message.Join("\n",
                    Message.Raw(IncomingSpawns.Name(spawn.Owner, world, local)),
                    Message.Raw(ZoneShapeText.Describe(spawn.Shape)), Message.Raw(Loc.T("spawns.description"))));
            harmful.AddRange(helpful);
            return harmful.Count == 0 ? Loc.T("zones.none") : Message.Join("\n\n", harmful.ToArray()).Resolve();
        }

        internal static string Affecting(WorldState.IReadonly world, Func<EntityHandle, bool> affects)
        {
            var app = WorldModel.Application;
            var local = NavigationCursor.Player;
            var units = world.GetUnitCombatDBRo();
            var board = world.GetWorldBoardDBRo();
            var combat = units.GetCombatZoneEntityHandle(local);
            var names = new List<Message>();
            foreach (var target in units.GetUnits().OrderBy(unit => unit == local ? 0 : 1).ThenBy(unit => unit.Handle))
            {
                if (!board.GetHasEntity(target) || units.GetIsDead(target) || units.GetIsDespawned(target)
                    || units.IsPreSpawned(target) || units.GetIsUnitSuspended(target)
                    || units.GetCombatZoneEntityHandle(target) != combat) continue;
                // Ground hazards and blight are units natively, but not anyone an area affects.
                var data = WorldModel.GetData<ShinyShoe.Ares.SharedSOs.UnitData>(target, world, app.AssetLibrary);
                if (data != null && (data.IsGroundGunk || data.IsCombatZoneBlight)) continue;
                if (target != local && (!app.AppViewersDB.TryGetViewer<IDataViewerEntityGeneral>(target, out var viewer)
                    || !WorldModel.IsVisible(viewer))) continue;
                if (affects(target)) names.Add(Message.Raw(GameBufferSources.PartyName(target, world)));
            }
            return names.Count == 0 ? Loc.T("zones.affecting_none") : Loc.T("zones.affecting", new {
                names = Message.Join("\n", names.ToArray()) });
        }
    }
}
