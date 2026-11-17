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

        private static List<Hazard> Find(WorldState.IReadonly inspectionWorld)
        {
            var hazards = new List<Hazard>();
            var app = WorldModel.Application;
            var local = GameBufferSources.Player;
            var units = inspectionWorld.GetUnitCombatDBRo();
            var zone = units.GetCombatZoneEntityHandle(local);
            if (WorldEngineHelper.GetTurnPhase(inspectionWorld, local) != TurnPhase.PlayerTurn
                || units.GetHasEndedTurnState(local)
                || !inspectionWorld.GetCombatZoneDBRo().TryGetCombatStateRo(zone, out var combat)) return hazards;
            foreach (var threat in ThreatZones.Collect(inspectionWorld, local).OrderBy(z => z.Owner.Handle))
            {
                var intent = threat.Intent;
                if (!intent.Hits || (threat.TeamWide && !TeamThreats.Affects(threat, local, inspectionWorld, out var unused))) continue;
                var name = threat.Unit?.IsCombatZoneBlight == true
                    ? ThreatZones.Label(threat, inspectionWorld) : GameText.Key(intent.Ability.NameKey);
                if (string.IsNullOrWhiteSpace(name)) name = IncomingThreats.SourceName(threat.Owner, inspectionWorld);
                int turn = combat.GetTurnPhaseStateMachineRo().GetCurrentTurn();
                hazards.Add(new Hazard { Key = "hazard:" + threat.Owner.Handle + ":" + intent.Ability.Guid + ":" + turn,
                    Owner = threat.Owner, Ability = intent.Ability, Shape = threat.Shape, Name = name, Target = threat.Target });
            }
            foreach (var aura in AuraZones.Collect(inspectionWorld, local).OrderBy(a => a.Owner.Handle))
            {
                if (!AuraZones.Affects(aura, local, inspectionWorld)) continue;
                hazards.Add(new Hazard { Key = aura.Key, Owner = aura.Owner, Creator = aura.Creator,
                    Aura = aura.Aura, AuraZone = aura, Name = GameText.Key(aura.Aura.NameKey), Shape = aura.Shape });
            }
            var position = inspectionWorld.GetWorldBoardDBRo().GetEntityPosition(local);
            foreach (var spawn in IncomingSpawns.Collect(inspectionWorld, local))
                if (spawn.Shape.Contains(new Point(position.X.ToFloat(), position.Y.ToFloat())))
                    hazards.Add(new Hazard { Key = spawn.Key, Owner = spawn.Owner, Spawn = spawn,
                        Name = IncomingSpawns.Name(spawn.Owner, inspectionWorld, local), Shape = spawn.Shape });
            return hazards;
        }

        private static bool Affects(Hazard hazard, EntityHandle target, WorldState.IReadonly world)
        {
            if (hazard.Ability != null)
                return (hazard.Ability.GetTargetInfo().GetRangeMode() != RangeMode.TeamImmediate
                    || TeamThreats.Eligible(hazard.Owner, target, hazard.Ability, world, out var unused))
                    && AIIntentUISystemHelper.HasPredictedTargetInRange(world, hazard.Owner, target, hazard.Ability.GetTargetInfo(), hazard.Target);
            return AuraZones.Affects(hazard.AuraZone, target, world);
        }

        private static IReadOnlyList<string> Lines(Hazard hazard)
        {
            if (hazard.Spawn != null) return new[] { Loc.T("spawns.description") };
            var app = WorldModel.Application;
            var world = GameBufferSources.World;
            GameText.Localization = app.GetLocalizationRo();
            var affected = GameBufferSources.Party(world).Where(target => Affects(hazard, target, world)).ToList();
            bool teamWide = hazard.Ability?.GetTargetInfo().GetRangeMode() == RangeMode.TeamImmediate;
            var lines = new List<string> { hazard.Aura != null ? ZoneShapeText.Describe(hazard.Shape, aura: true)
                    : teamWide ? Loc.T("threat.team_wide") : Geometry(hazard.Shape, hazard.Ability.GetTargetInfo()),
                affected.Count == 0 ? Loc.T("buffers.affects_none") : Loc.T("buffers.affects", new
                { names = Message.Join("\n", affected.Select(target => Message.Raw(GameBufferSources.PartyName(target, world))).ToArray()) }) };
            if (hazard.Ability != null)
            {
                if (teamWide) lines.Add(TeamThreats.Description(new ThreatZones.Zone { Owner = hazard.Owner,
                    Intent = new IncomingThreats.Intent { Ability = hazard.Ability }, Target = hazard.Target }, world));
                lines.Add(GameBufferSources.AbilityDescription(hazard.Ability, hazard.Owner, world));
                // Native damage evaluation receives a copy, retaining the existing distance-scaling fix.
                var copy = new WorldState();
                app.WorldClient.GetPredictedWorldStateCopy(copy);
                foreach (var target in affected)
                {
                    var intent = new IncomingThreats.Intent { Owner = hazard.Owner, Ability = hazard.Ability };
                    lines.Add(Loc.T("buffers.target_effect", new { name = GameBufferSources.PartyName(target, world),
                        effect = CursorZones.DamageAtCursor(intent, copy, target) }));
                }
                if (!affected.Contains(GameBufferSources.Player))
                {
                    copy.GetWorldBoardDB().SetEntityPosition(GameBufferSources.Player, NavigationCursor.Position);
                    var intent = new IncomingThreats.Intent { Owner = hazard.Owner, Ability = hazard.Ability };
                    lines.Add(Loc.T("buffers.cursor_damage", new
                    { damage = CursorZones.DamageAtCursor(intent, copy, GameBufferSources.Player) }));
                }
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
