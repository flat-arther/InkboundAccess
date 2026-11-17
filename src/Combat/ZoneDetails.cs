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
        internal static string Read()
        {
            if (!WorldModel.Available || !NavigationCursor.InCombat) return Loc.T("zones.none");
            var app = WorldModel.Application;
            GameText.Localization = app.GetLocalizationRo();
            var world = new WorldState();
            app.WorldClient.GetPredictedWorldStateCopy(world);
            var local = NavigationCursor.Player;
            var position = world.GetWorldBoardDBRo().GetEntityPosition(local);
            var harmful = new List<Message>();
            var helpful = new List<Message>();
            foreach (var threat in ThreatZones.Collect(world, local).OrderBy(zone => zone.Owner.Handle))
            {
                if (threat.TeamWide || !ThreatZones.Covers(threat, world, local, position)) continue;
                harmful.Add(Message.Join("\n",
                    Message.Raw(IncomingThreats.SourceName(threat.Owner, world)),
                    Message.Raw(ZoneShapeText.Describe(threat.Shape, threat.Intent.Ability.GetTargetInfo())),
                    Message.Raw(CursorZones.DamageAtCursor(threat.Intent, world, local)),
                    Message.Raw(Affecting(world, target => TeamThreats.Affects(threat, target, world, out _)))));
            }
            foreach (var aura in AuraZones.Collect(world, local).OrderBy(zone => zone.Owner.Handle).ThenBy(zone => zone.Aura.Guid))
            {
                if (!AuraZones.Covers(aura, local, world, position)) continue;
                var block = Message.Join("\n", Message.Raw(WorldObjectNames.Totem(aura.Data)),
                    Message.Raw(ZoneShapeText.Describe(aura.Shape, aura: true)),
                    Message.Raw(GameText.Key(aura.Aura.NameKey)),
                    Message.Raw(Affecting(world, target => AuraZones.Affects(aura, target, world))));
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
                if (target != local && (!app.AppViewersDB.TryGetViewer<IDataViewerEntityGeneral>(target, out var viewer)
                    || !WorldModel.IsVisible(viewer))) continue;
                if (affects(target)) names.Add(Message.Raw(GameBufferSources.PartyName(target, world)));
            }
            return names.Count == 0 ? Loc.T("zones.affecting_none") : Loc.T("zones.affecting", new {
                names = Message.Join("\n", names.ToArray()) });
        }
    }
}
