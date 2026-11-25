using System;
using System.Collections.Generic;
using FixedPointy;
using InkboundAccess.Buffers;
using InkboundAccess.Combat;
using InkboundAccess.Localization;
using InkboundAccess.Screens;
using ShinyShoe;
using ShinyShoe.Ares;
using Data = ShinyShoe.Ares.SharedSOs;
using UnityEngine;

namespace InkboundAccess.Exploration
{
    // Scanner-only point entries. Never pass these synthetic IDs to entity interaction or hover code.
    internal static class ScannerTelegraphs
    {
        private static readonly Dictionary<string, int> Ids = new Dictionary<string, int>();
        private static readonly HashSet<string> LoggedFailures = new HashSet<string>();
        private static int _nextId = int.MinValue;

        internal static void Clear() { Ids.Clear(); LoggedFailures.Clear(); _nextId = int.MinValue; }

        internal static void Add(List<ScanItem> items, WorldState.IReadonly world, EntityHandle local,
            Vector3? comparisonOrigin = null, bool includeDetails = false)
        {
            var units = world.GetUnitCombatDBRo();
            var zone = units.GetCombatZoneEntityHandle(local);
            if (!world.GetCombatZoneDBRo().TryGetCombatStateRo(zone, out var combat)
                || combat.GetTurnPhaseStateMachineRo().GetCurrentTurnPhase() != TurnPhase.PlayerTurn) return;
            var app = WorldModel.Application;
            var origin = comparisonOrigin ?? world.GetWorldBoardDBRo().GetEntityPosition(local).FixVec2ToVector3();
            var point = new ZoneBoundary.Point(origin.x, origin.z);
            foreach (var spawn in IncomingSpawns.Collect(world, local))
            {
                var edge = spawn.Shape.Nearest(point);
                string key = zone.Handle + ":" + spawn.Key;
                if (!Ids.TryGetValue(key, out int id)) Ids.Add(key, id = _nextId++);
                var item = new ScanItem { Id = id, IsZone = true, IsHere = spawn.Shape.Contains(point),
                    HazardKey = spawn.Key,
                    Name = IncomingSpawns.Name(spawn.Owner, world, local), Description = Loc.T("spawns.description"),
                    Position = new Vector3((float)edge.X, 0, (float)edge.Z) };
                item.Nodes.Add("combat.spawns");
                items.Add(item);
            }
            foreach (var threat in ThreatZones.Collect(world, local))
            {
                var owner = threat.Owner;
                try
                {
                    var ability = threat.Intent.Ability;
                    var info = ability.GetTargetInfo();
                    Vector3 position;
                    bool isHere = false;
                    if (threat.TeamWide) position = world.GetWorldBoardDBRo().GetEntityPosition(owner).FixVec2ToVector3();
                    else
                    {
                        var edge = threat.Shape.Nearest(point);
                        position = new Vector3((float)edge.X, 0, (float)edge.Z);
                        isHere = comparisonOrigin.HasValue
                            ? ThreatZones.Covers(threat, world, local, new FixVec2(origin.x.ToFix(), origin.z.ToFix()))
                            : AIIntentUISystemHelper.HasPredictedTargetInRange(world, owner, local, info, threat.Target);
                    }
                    // Turn and ability distinguish a new attack from a previous selection; position can move freely.
                    string key = zone.Handle + ":" + combat.GetTurnPhaseStateMachineRo().GetCurrentTurn()
                        + ":" + owner.Handle + ":" + ability.Guid;
                    if (!Ids.TryGetValue(key, out int id)) Ids.Add(key, id = _nextId++);
                    var item = new ScanItem
                    {
                        Id = id,
                        HazardKey = "hazard:" + owner.Handle + ":" + ability.Guid + ":" + combat.GetTurnPhaseStateMachineRo().GetCurrentTurn(),
                        IsZone = true,
                        IsHere = isHere,
                        Name = ThreatZones.Label(threat, world),
                        Description = threat.TeamWide ? TeamThreats.Description(threat, world) : GameText.Key(ability.DescriptionKey),
                        Position = position,
                    };
                    if (includeDetails && !threat.TeamWide)
                        item.Description = Message.Join("\n",
                            Message.Raw(ZoneDetails.Affecting(world, target => TeamThreats.Affects(threat, target, world, out _))),
                            Message.Raw(ZoneShapeText.Dimensions(threat.Shape, info)),
                            Message.Raw(GameBufferSources.AbilityDescription(ability, owner, world))).Resolve();
                    item.Nodes.Add(threat.TeamWide ? "combat.team" : threat.Ground
                        ? (threat.Unit.IsCombatZoneBlight ? "combat.blight" : "combat.ground") : "combat.telegraphs");
                    if (threat.Ground) items.RemoveAll(existing => !existing.IsZone && existing.Id == owner.Handle);
                    items.Add(item);
                }
                catch (Exception e)
                {
                    if (LoggedFailures.Add(owner.Handle.ToString())) Plugin.Log.LogError($"[scanner:telegraph {owner}] {e}");
                }
            }
            foreach (var aura in AuraZones.Collect(world, local))
            {
                var edge = aura.Shape.Nearest(point);
                string key = zone.Handle + ":" + aura.Key;
                if (!Ids.TryGetValue(key, out int id)) Ids.Add(key, id = _nextId++);
                string description;
                using (TotemAuraDataLocalizationContext.GetFromPool(aura.Aura, local, aura.Creator, aura.Owner,
                    DamagePreviewType.TotemAuraState, world, app.AssetLibrary, out var context))
                    description = GameText.Format(aura.Aura.DescriptionKey, context);
                var item = new ScanItem { Id = id, IsZone = true,
                    HazardKey = aura.Key,
                    IsHere = comparisonOrigin.HasValue ? AuraZones.Covers(aura, local, world,
                        new FixVec2(origin.x.ToFix(), origin.z.ToFix())) : AuraZones.Affects(aura, local, world),
                    Name = Loc.T("zones.source_shape", new { name = WorldObjectNames.Totem(aura.Data),
                        shape = ZoneShapeText.Name(null, aura: true) }),
                    Description = Message.Join("\n", Message.Raw(ZoneShapeText.Dimensions(aura.Shape)),
                        Message.Raw(Loc.T(aura.Hostile ? "threat.hostile_aura" : "threat.friendly_aura")),
                        Message.Raw(GameText.Key(aura.Aura.NameKey)), Message.Raw(description)).Resolve(),
                    Position = new Vector3((float)edge.X, 0, (float)edge.Z) };
                if (includeDetails)
                    item.Description = Message.Join("\n",
                        Message.Raw(ZoneDetails.Affecting(world, target => AuraZones.Affects(aura, target, world))),
                        Message.Raw(item.Description)).Resolve();
                item.Nodes.Add("combat.auras");
                items.Add(item);
            }
        }
    }
}
