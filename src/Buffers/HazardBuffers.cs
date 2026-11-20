using System;
using System.Collections.Generic;
using System.Linq;
using FixedPointy;
using InkboundAccess.Combat;
using InkboundAccess.Exploration;
using InkboundAccess.Localization;
using InkboundAccess.Screens;
using ShinyShoe;
using ShinyShoe.Ares;
using Data = ShinyShoe.Ares.SharedSOs;
using Point = InkboundAccess.Exploration.ZoneBoundary.Point;

namespace InkboundAccess.Buffers
{
    internal static class HazardBuffers
    {
        private sealed class Hazard
        {
            internal string Key, Name;
            internal EntityHandle Owner, Creator;
            internal Data.AbilityData Ability;
            internal Data.TotemAuraData Aura;
            internal AuraZones.Zone AuraZone;
            internal IncomingSpawns.Zone Spawn;
            internal HazardShape Shape;
            internal FixVec2 Target;
        }

        internal static IEnumerable<ReviewBuffer> Collect()
        {
            if (!GameBufferSources.Available || !NavigationCursor.InitializedForWorld || !NavigationCursor.InCombat) yield break;
            string context = GameBufferSources.Context;
            GameText.Localization = WorldModel.Application.GetLocalizationRo();
            // The copied world is only for native coverage/damage at the inspection position.
            var copy = new WorldState();
            WorldModel.Application.WorldClient.GetPredictedWorldStateCopy(copy);
            copy.GetWorldBoardDB().SetEntityPosition(GameBufferSources.Player, NavigationCursor.Position);
            foreach (var hazard in Find(copy))
            {
                string key = hazard.Key;
                yield return new ReviewBuffer(context + key, hazard.Spawn != null ? hazard.Name : Loc.T("buffers.hazard", new { name = hazard.Name }), () =>
                {
                    if (!GameBufferSources.Available || GameBufferSources.Context != context || !NavigationCursor.InitializedForWorld) return Array.Empty<string>();
                    var fresh = new WorldState();
                    WorldModel.Application.WorldClient.GetPredictedWorldStateCopy(fresh);
                    fresh.GetWorldBoardDB().SetEntityPosition(GameBufferSources.Player, NavigationCursor.Position);
                    var current = Find(fresh).Find(h => h.Key == key);
                    return current == null ? Array.Empty<string>() : Lines(current);
                });
            }
        }

        internal static IReadOnlyList<string> ObjectLines(ScanItem item)
        {
            var hazard = Find(GameBufferSources.World, coveringOnly: false).Find(h => h.Key == item.HazardKey);
            return hazard == null ? Array.Empty<string>() : Lines(hazard);
        }

        private static List<Hazard> Find(WorldState.IReadonly inspectionWorld, bool coveringOnly = true)
        {
            var hazards = new List<Hazard>();
            var local = GameBufferSources.Player;
            var units = inspectionWorld.GetUnitCombatDBRo();
            var zone = units.GetCombatZoneEntityHandle(local);
            if (WorldEngineHelper.GetTurnPhase(inspectionWorld, local) != TurnPhase.PlayerTurn
                || units.GetHasEndedTurnState(local)
                || !inspectionWorld.GetCombatZoneDBRo().TryGetCombatStateRo(zone, out var combat)) return hazards;
            foreach (var threat in ThreatZones.Collect(inspectionWorld, local).OrderBy(z => z.Owner.Handle))
            {
                var intent = threat.Intent;
                if (coveringOnly && (!intent.Hits || (threat.TeamWide && !TeamThreats.Affects(threat, local, inspectionWorld, out var unused)))) continue;
                var name = threat.Unit?.IsCombatZoneBlight == true
                    ? ThreatZones.Label(threat, inspectionWorld) : GameText.Key(intent.Ability.NameKey);
                if (string.IsNullOrWhiteSpace(name)) name = IncomingThreats.SourceName(threat.Owner, inspectionWorld);
                int turn = combat.GetTurnPhaseStateMachineRo().GetCurrentTurn();
                hazards.Add(new Hazard { Key = "hazard:" + threat.Owner.Handle + ":" + intent.Ability.Guid + ":" + turn,
                    Owner = threat.Owner, Ability = intent.Ability, Shape = threat.Shape, Name = name, Target = threat.Target });
            }
            foreach (var aura in AuraZones.Collect(inspectionWorld, local).OrderBy(a => a.Owner.Handle))
            {
                if (coveringOnly && !AuraZones.Affects(aura, local, inspectionWorld)) continue;
                hazards.Add(new Hazard { Key = aura.Key, Owner = aura.Owner, Creator = aura.Creator,
                    Aura = aura.Aura, AuraZone = aura, Name = GameText.Key(aura.Aura.NameKey), Shape = aura.Shape });
            }
            var position = inspectionWorld.GetWorldBoardDBRo().GetEntityPosition(local);
            foreach (var spawn in IncomingSpawns.Collect(inspectionWorld, local))
                if (!coveringOnly || spawn.Shape.Contains(new Point(position.X.ToFloat(), position.Y.ToFloat())))
                    hazards.Add(new Hazard { Key = spawn.Key, Owner = spawn.Owner, Spawn = spawn,
                        Name = IncomingSpawns.Name(spawn.Owner, inspectionWorld, local), Shape = spawn.Shape });
            return hazards;
        }

        private static bool Affects(Hazard hazard, EntityHandle target, WorldState.IReadonly world)
        {
            if (hazard.Ability != null)
                return TeamThreats.Eligible(hazard.Owner, target, hazard.Ability, world, out var unused)
                    && AIIntentUISystemHelper.HasPredictedTargetInRange(world, hazard.Owner, target, hazard.Ability.GetTargetInfo(), hazard.Target);
            return AuraZones.Affects(hazard.AuraZone, target, world);
        }

        private static List<EntityHandle> AffectedTargets(Hazard hazard, WorldState.IReadonly world, EntityHandle local)
        {
            var units = world.GetUnitCombatDBRo();
            var board = world.GetWorldBoardDBRo();
            var zone = units.GetCombatZoneEntityHandle(local);
            return units.GetUnits()
                .Where(target => !units.GetIsDead(target) && !units.IsPreSpawned(target)
                    && !units.GetIsDespawned(target) && !units.GetIsUnitSuspended(target)
                    && units.GetCombatZoneEntityHandle(target) == zone && board.GetHasEntity(target)
                    && Affects(hazard, target, world))
                .OrderBy(target => target == local ? 0 : units.GetTeam(target).HasFlag(Team.Friendly) ? 1 : 2)
                .ThenBy(target => target.Handle).ToList();
        }

        private static IReadOnlyList<string> Lines(Hazard hazard)
        {
            var world = new WorldState();
            WorldModel.Application.WorldClient.GetPredictedWorldStateCopy(world);
            return Lines(hazard, world, includeCursor: true);
        }

        internal static IReadOnlyList<string> ThreatLines(ThreatZones.Zone threat, WorldState world)
            => Lines(new Hazard { Owner = threat.Owner, Ability = threat.Intent.Ability,
                Target = threat.Target, Shape = threat.Shape }, world, includeCursor: false);

        internal static IReadOnlyList<string> AuraLines(AuraZones.Zone aura, WorldState world)
            => Lines(new Hazard { Owner = aura.Owner, Creator = aura.Creator, Aura = aura.Aura,
                AuraZone = aura, Shape = aura.Shape }, world, includeCursor: false);

        private static IReadOnlyList<string> Lines(Hazard hazard, WorldState world, bool includeCursor)
        {
            if (hazard.Spawn != null) return new[] { Geometry(hazard.Shape), Loc.T("spawns.description") };
            var app = WorldModel.Application;
            GameText.Localization = app.GetLocalizationRo();
            var affected = AffectedTargets(hazard, world, GameBufferSources.Player);
            bool teamWide = hazard.Ability?.GetTargetInfo().GetRangeMode() == RangeMode.TeamImmediate;
            var lines = new List<string> { hazard.Aura != null ? ZoneShapeText.Describe(hazard.Shape, aura: true)
                    : teamWide ? Loc.T("threat.team_wide") : Geometry(hazard.Shape, hazard.Ability.GetTargetInfo()) };
            var intent = new IncomingThreats.Intent { Owner = hazard.Owner, Ability = hazard.Ability };
            var targets = affected.Select(target => new PreviewReadout.Target { Id = target.Handle,
                Name = GameBufferSources.PartyName(target, world), Result = hazard.Ability == null ? Loc.T("zones.affected")
                    : CursorZones.DamageAtCursor(intent, world, target, affectedFallback: true) }).ToList();
            if (targets.Count == 0) lines.Add(Loc.T("buffers.affects_no_units"));
            else lines.AddRange(new PreviewReadout().Entries(targets, repeat: true));
            if (hazard.Ability != null)
            {
                if (includeCursor && !teamWide)
                {
                    var player = GameBufferSources.Player;
                    var board = world.GetWorldBoardDB();
                    var position = board.GetEntityPosition(player);
                    // This world is an isolated copy. Restore actual coverage before descriptions.
                    try
                    {
                        board.SetEntityPosition(player, NavigationCursor.Position);
                        if (Affects(hazard, player, world))
                        {
                            string result = CursorZones.DamageAtCursor(intent, world, player, affectedFallback: true);
                            if (result != targets.Find(target => target.Id == player.Handle)?.Result)
                                lines.Add(Loc.T("buffers.cursor_damage", new { damage = result }));
                        }
                    }
                    finally { board.SetEntityPosition(player, position); }
                }
                if (teamWide)
                {
                    var threat = new ThreatZones.Zone { Owner = hazard.Owner, Intent = intent, Target = hazard.Target };
                    bool independent = affected.Count > 0 && affected.All(target => TeamThreats.Eligible(hazard.Owner,
                        target, hazard.Ability, world, out bool value) && value);
                    lines.Add(Message.Join("\n", Message.Raw(TeamThreats.Timing(threat, world)),
                        Message.Raw(TeamThreats.Movement(independent))).Resolve());
                }
                lines.Add(GameBufferSources.AbilityDescription(hazard.Ability, hazard.Owner, world));
            }
            else
            {
                TotemAuraDataLocalizationContext context;
                using (TotemAuraDataLocalizationContext.GetFromPool(hazard.Aura, GameBufferSources.Player, hazard.Creator, hazard.Owner,
                    DamagePreviewType.TotemAuraState, world, app.AssetLibrary, out context))
                    lines.Add(GameText.Format(hazard.Aura.DescriptionKey, context));
            }
            return lines;
        }

        internal static string Geometry(HazardShape shape, Data.TargetInfo.IReadonly info = null) =>
            ZoneShapeText.Describe(shape, info);
    }
}
