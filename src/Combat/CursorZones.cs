using System;
using System.Collections.Generic;
using FixedPointy;
using HarmonyLib;
using InkboundAccess.Exploration;
using InkboundAccess.Localization;
using InkboundAccess.Screens;
using ShinyShoe;
using ShinyShoe.Ares;
using ShinyShoe.Ares.WorldHandle;
using UnityEngine;
using Data = ShinyShoe.Ares.SharedSOs;

namespace InkboundAccess.Combat
{
    // Cursor inspection and hazard-bed estimates use isolated copies, never the live/predicted world.
    [HarmonyPatch]
    internal static class CursorZones
    {
        private static WorldState _damageWorld;
        private static readonly ZoneTransitions Transitions = new ZoneTransitions();
        private static float _nextPoll;

        internal static void Reset() { Transitions.Reset(); RoomZones.Reset(); _nextPoll = 0; }

        internal static void Poll()
        {
            if (!NavigationCursor.CursorSettled || Time.unscaledTime < _nextPoll) return;
            string line = Read();
            if (!string.IsNullOrEmpty(line)) NavigationCursor.Announce(line);
        }

        // Native tooltip collection leaves worldState null, which skips its distance multiplier.
        // Supply only our isolated copy during cursor estimates; native combat remains unchanged.
        [HarmonyPrefix, HarmonyPatch(typeof(DamageHelper), nameof(DamageHelper.GetDamage))]
        private static void SupplyDistanceContext(ref DamageHelper.Params parameters)
        {
            if (_damageWorld != null && ReferenceEquals(parameters.worldStateRo, _damageWorld))
                parameters.worldState = _damageWorld;
        }

        internal static string Read(bool repeat = false, bool force = true)
        {
            if (!WorldModel.Available) return null;
            if (!force && !repeat && Time.unscaledTime < _nextPoll) return null;
            _nextPoll = Time.unscaledTime + .25f;
            string roomText;
            try { roomText = RoomZones.Read(repeat); }
            catch (Exception e) { Plugin.Log.LogError($"[cursor:rooms] {e}"); roomText = null; }
            if (!NavigationCursor.InCombat)
            {
                // Leaving combat retires hazards, but room membership and the poll deadline
                // must survive exploration frames so a stationary cursor stays silent.
                Transitions.Reset();
                return roomText;
            }
            var current = NavigationCursor.World;
            if (WorldEngineHelper.GetTurnPhase(current, NavigationCursor.Player) != TurnPhase.PlayerTurn
                || current.GetUnitCombatDBRo().GetHasEndedTurnState(NavigationCursor.Player)) return roomText;
            try
            {
                var app = WorldModel.Application;
                var world = new WorldState();
                app.WorldClient.GetPredictedWorldStateCopy(world);
                var local = NavigationCursor.Player;
                world.GetWorldBoardDB().SetEntityPosition(local, NavigationCursor.Position);
                GameText.Localization = app.GetLocalizationRo();
                var zones = Collect(world, local, NavigationCursor.Position);

                var combatZone = world.GetUnitCombatDBRo().GetCombatZoneEntityHandle(local);
                var board = world.GetWorldBoardDBRo();
                bool insideArena = (NavigationCursor.Position - board.GetEntityPosition(combatZone)).GetMagnitude()
                    <= world.GetCombatZoneDBRo().GetFenceRadius(combatZone);
                string context = world.GetWorldGenerationDBRo().GetStageGuid() + ":" + local.Handle + ":" + combatZone.Handle;
                var lines = Transitions.Read(context, insideArena, zones, repeat, Loc.T("cursor.combat_area"));
                return Message.Join("\n", Message.Raw(roomText), Message.Raw(lines.Count == 0 ? null : string.Join("\n", lines))).Resolve();
            }
            catch (Exception e) { Plugin.Log.LogError($"[cursor:zones] {e}"); return null; }
        }

        // The caller supplies an isolated world with the player at the inspected position.
        internal static List<ZoneTransitions.Zone> Collect(WorldState world, EntityHandle local, FixVec2 position,
            bool concise = false, bool trackBandLayers = false)
        {
            var zones = new List<ZoneTransitions.Zone>();

            foreach (var zone in ThreatZones.Collect(world, local))
            {
                var owner = zone.Owner;
                var intent = zone.Intent;
                if (zone.TeamWide) continue; // Global warnings do not imply a cursor boundary or escape direction.
                // Inspect the whole character footprint, shared with hazard audio and scanner coverage.
                // Temporary immunity is not a geometric escape from a marked zone.
                if (!ThreatZones.Covers(zone, world, local, position)) continue;
                string damage = DamageAtCursor(intent, world, local);
                string sourceLabel = ThreatZones.Label(zone, world);
                string name = sourceLabel;
                int band = ThreatZones.DamageBand(zone, world, local, position);
                string speech;
                if (band > 0)
                {
                    name = Loc.T("zones.band", new { name, band });
                    string entry = concise ? name : Loc.T("zones.cursor_band", new { name });
                    speech = Message.Join("\n", Message.Raw(entry), Message.Raw(damage)).Resolve();
                }
                else
                {
                    speech = AttackAreaText(zone.Unit?.IsCombatZoneBlight == true ? name : IncomingThreats.SourceName(owner, world),
                        ZoneShapeText.ResolvedName(zone.Shape, intent.Ability.GetTargetInfo()), damage, concise);
                    if (zone.Ground && !concise)
                        speech = Message.Join("\n", Message.Raw(speech), Message.Raw(damage)).Resolve();
                }
                // Zone changes belong to hazard inspection, never the binding's in/out list.
                // Disappearing telegraphs do not imply that an entity left targeting range.
                zones.Add(new ZoneTransitions.Zone { Id = ThreatZones.TransitionKey(zone, band), Name = name,
                    Damage = band > 0 || zone.Ground || concise ? damage : null, Speech = speech, Danger = true });
                if (trackBandLayers && band > 0)
                {
                    int count = intent.Ability.GetTargetInfo().NumSegments;
                    for (int layer = band + 1; layer <= count; layer++)
                    {
                        string label = Loc.T("zones.band", new { name = sourceLabel, band = layer });
                        zones.Add(new ZoneTransitions.Zone { Id = ThreatZones.TransitionKey(zone, layer),
                            Name = label, Speech = label, Danger = true });
                    }
                }
            }
            AddAuras(world, local, position, zones, concise);
            var spawnPosition = position;
            foreach (var spawn in IncomingSpawns.Collect(world, local))
                if (spawn.Shape.Contains(new Exploration.ZoneBoundary.Point(spawnPosition.X.ToFloat(), spawnPosition.Y.ToFloat())))
                    zones.Add(new ZoneTransitions.Zone { Id = spawn.Key, Name = IncomingSpawns.Name(spawn.Owner, world, local),
                        Speech = Loc.T("spawns.cursor", new { name = IncomingSpawns.Name(spawn.Owner, world, local) }) });

            return zones;
        }

        internal static string AttackAreaText(string name, string shape, string damage, bool character)
            => Loc.T(character ? "cursor.zone" : "cursor.attack_area", new { name, shape, damage });

        internal static string DamageAtCursor(IncomingThreats.Intent intent, WorldState world, EntityHandle local, bool affectedFallback = false)
        {
            var previous = _damageWorld;
            try
            {
                _damageWorld = world;
                return CollectDamage(intent, world, local, affectedFallback);
            }
            finally { _damageWorld = previous; }
        }

        // The caller positions the player in its isolated world copy before estimating.
        // Share the distance-context patch with spoken cursor damage, including banded circles.
        internal static int EstimateDamage(IncomingThreats.Intent intent, WorldState world, EntityHandle local)
        {
            var previous = _damageWorld;
            try
            {
                _damageWorld = world;
                AIIntentUISystemHelper.CalculatePredictedDamageFromAbility(intent.Owner, local, intent.Ability,
                    Handle<AbilityInUse>.Invalid, false, DamagePreviewType.AbilityData, world,
                    WorldModel.Application.AssetLibrary, out var baseDamage, out var damage, out var ignoresShields);
                return Math.Max(0, damage);
            }
            finally { _damageWorld = previous; }
        }

        private static string CollectDamage(IncomingThreats.Intent intent, WorldState.IReadonly world, EntityHandle local, bool affectedFallback)
        {
            var library = WorldModel.Application.AssetLibrary;
            var units = world.GetUnitCombatDBRo();
            var alignment = TeamAlignmentHelper.GetTeamAlignment(units.GetTeam(intent.Owner), units.GetTeam(local));
            var amounts = new List<IncomingThreats.DamageSource>();
            foreach (var wrapper in intent.Ability.GetActionDataWrappers())
            {
                if (wrapper.GetSelfOnly() ? intent.Owner != local : (wrapper.GetTeamAlignment() & alignment) == 0) continue;
                if (affectedFallback && !TeamThreats.ActionEligible(intent.Owner, local, wrapper, world)) continue;
                var action = wrapper.GetAction();
                AIIntentUISystemHelper.CalculatePredictedDamageFromAction(intent.Owner, EntityHandle.InvalidEntity, local,
                    action, 0, intent.Ability, Handle<AbilityInUse>.Invalid, null, Handle<StatusEffect>.Invalid,
                    false, DamagePreviewType.AbilityData, world, library, out var baseDamage, out var damage, out var ignoresShields);
                if (damage <= 0) continue;
                string type = ActionHelper.TryGetDamageTagName(action.GetActionTags(), library.GetOrLoadGlobalGameData(), out var key)
                    ? GameText.Key(key) : null;
                amounts.Add(new IncomingThreats.DamageSource { Damage = damage, DamageType = type });
            }
            if (amounts.Count == 0 && affectedFallback) return Loc.T("zones.affected");
            if (amounts.Count == 0) amounts.Add(new IncomingThreats.DamageSource { Damage = 0 });
            return IncomingThreats.DamageText(amounts);
        }

        private static void AddAuras(WorldState.IReadonly world, EntityHandle local, FixVec2 position, List<ZoneTransitions.Zone> zones, bool concise)
        {
            foreach (var aura in AuraZones.Collect(world, local))
            {
                if (!AuraZones.Covers(aura, local, world, position)) continue;
                string name = GameText.Key(aura.Aura.NameKey);
                if (string.IsNullOrWhiteSpace(name)) name = WorldObjectNames.Totem(aura.Data);
                string speech = concise && !aura.Hostile ? name : Loc.T("cursor.aura", new { name = WorldObjectNames.Totem(aura.Data),
                    shape = Loc.T(aura.Hostile ? "threat.hostile_aura" : "threat.friendly_aura"), effect = name });
                zones.Add(new ZoneTransitions.Zone { Id = aura.Key, Danger = aura.Hostile, Name = speech, Speech = speech });
            }
        }
    }
}
