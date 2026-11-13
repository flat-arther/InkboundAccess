using System;
using System.Collections.Generic;
using FixedPointy;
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
            Vector3? comparisonOrigin = null)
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
                    int dynamicIndex = units.GetDynamicTargetingIndex(owner);
                    Vector3 position;
                    bool isHere = false;
                    if (threat.TeamWide) position = world.GetWorldBoardDBRo().GetEntityPosition(owner).FixVec2ToVector3();
                    else if (comparisonOrigin.HasValue)
                    {
                        var edge = threat.Shape.Nearest(point);
                        position = new Vector3((float)edge.X, 0, (float)edge.Z);
                        isHere = ThreatZones.Covers(threat, world, local,
                            new FixVec2(origin.x.ToFix(), origin.z.ToFix()));
                    }
                    else if (!TelegraphBoundary.TryNearest(world, owner, local, info, threat.Target, out position, out isHere)) continue;
                    // Turn and ability distinguish a new attack from a previous selection; position can move freely.
                    string key = zone.Handle + ":" + combat.GetTurnPhaseStateMachineRo().GetCurrentTurn()
                        + ":" + owner.Handle + ":" + ability.Guid;
                    if (!Ids.TryGetValue(key, out int id)) Ids.Add(key, id = _nextId++);
                    var item = new ScanItem
                    {
                        Id = id,
                        IsZone = true,
                        IsHere = isHere,
                        Name = Loc.T("scanner.telegraph", new
                        {
                            name = IncomingThreats.SourceName(owner, world),
                            shape = threat.TeamWide ? Loc.T("threat.team_wide")
                                : BindingPreview.ShapeForOwner(info, dynamicIndex, world, owner, threat.Target),
                        }),
                        Description = threat.TeamWide ? TeamThreats.Description(threat, world) : GameText.Key(ability.DescriptionKey),
                        Position = position,
                    };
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
                    IsHere = comparisonOrigin.HasValue ? AuraZones.Covers(aura, local, world,
                        new FixVec2(origin.x.ToFix(), origin.z.ToFix())) : AuraZones.Affects(aura, local, world),
                    Name = Loc.T("threat.aura_entry", new { name = WorldObjectNames.Totem(aura.Data),
                        effect = GameText.Key(aura.Aura.NameKey), kind = Loc.T(aura.Hostile ? "threat.hostile_aura" : "threat.friendly_aura") }),
                    Description = Localization.Message.Join("\n", Localization.Message.Raw(Combat.ZoneShapeText.Describe(aura.Shape, aura: true)),
                        Localization.Message.Raw(description)).Resolve(),
                    Position = new Vector3((float)edge.X, 0, (float)edge.Z) };
                item.Nodes.Add("combat.auras");
                items.Add(item);
            }
        }
    }
}
