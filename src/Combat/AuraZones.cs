using System;
using System.Collections.Generic;
using FixedPointy;
using InkboundAccess.Exploration;
using ShinyShoe;
using ShinyShoe.Ares;
using ShinyShoe.SharedDataLoader;
using Data = ShinyShoe.Ares.SharedSOs;
using Point = InkboundAccess.Exploration.ZoneBoundary.Point;

namespace InkboundAccess.Combat
{
    // Native aura lifetime and applicability, shared by all four inspection/audio paths.
    internal static class AuraZones
    {
        internal sealed class Zone
        {
            internal EntityHandle Owner, Creator;
            internal Data.TotemData Data;
            internal Data.TotemAuraData Aura;
            internal HazardShape Shape;
            internal bool Hostile;
            internal string Key => "aura:" + Owner.Handle + ":" + Aura.Guid;
        }

        internal static IEnumerable<Zone> Collect(WorldState.IReadonly world, EntityHandle local) =>
            CollectNative(world, local, WorldModel.Application.AssetLibrary, owner =>
                WorldModel.Application.AppViewersDB.TryGetViewer<IDataViewerEntityGeneral>(owner, out var viewer)
                && WorldModel.IsVisible(viewer));

        internal static IEnumerable<Zone> CollectNative(WorldState.IReadonly world, EntityHandle local,
            AssetLibrary library, Func<EntityHandle, bool> visible)
        {
            var units = world.GetUnitCombatDBRo();
            var board = world.GetWorldBoardDBRo();
            var totems = world.GetTotemDBRo();
            var combat = units.GetCombatZoneEntityHandle(local);
            foreach (var owner in totems.GetTotemsInCombatZone(combat))
            {
                if (!board.GetHasEntity(owner) || !visible(owner)
                    || !totems.TryGetTotemDataGuid(owner, out var id)
                    || !library.TryGetData<Data.TotemData>(id, out var data, false)
                    || !totems.TryGetCreatorUnitHandle(owner, out var creator)
                    || !units.GetHasEntity(creator) || units.GetCombatZoneEntityHandle(creator) != combat) continue;
                var alignment = TeamAlignmentHelper.GetTeamAlignment(units.GetTeam(creator), units.GetTeam(local));
                // Only auras that can reach the local player are zones for them.
                foreach (var zone in Active(world, owner, creator, data))
                    if ((zone.Aura.TeamAlignment & alignment) != 0)
                    {
                        zone.Hostile = alignment == TeamAlignment.Opponent;
                        yield return zone;
                    }
            }
        }

        /// <summary>Every active, unlocked aura of one totem, whoever it applies to.</summary>
        internal static IEnumerable<Zone> Active(WorldState.IReadonly world, EntityHandle owner, EntityHandle creator, Data.TotemData data)
        {
            var totems = world.GetTotemDBRo();
            var center = world.GetWorldBoardDBRo().GetEntityPosition(owner);
            foreach (var aura in data.Auras)
            {
                if (!totems.TryGetHasAura(owner, aura.Guid, out var active) || !active
                    || !TotemHelper.IsAuraUnlocked(world.GetStatusEffectDBRo(), creator, aura)) continue;
                yield return new Zone { Owner = owner, Creator = creator, Data = data, Aura = aura,
                    Shape = new HazardShape { Center = new Point(center.X.ToFloat(), center.Y.ToFloat()),
                        Outer = data.AuraRange.ToFloat() } };
            }
        }

        internal static bool Covers(Zone zone, EntityHandle target, WorldState.IReadonly world, FixVec2 position)
            => (position - world.GetWorldBoardDBRo().GetEntityPosition(zone.Owner)).GetMagnitude()
                - world.GetUnitCombatDBRo().GetTargetingRadius(target) <= zone.Data.AuraRange;

        internal static bool Affects(Zone zone, EntityHandle target, WorldState.IReadonly world)
        {
            var units = world.GetUnitCombatDBRo();
            if (!units.GetHasEntity(target) || units.GetIsDead(target) || units.GetIsDespawned(target)
                || units.IsPreSpawned(target) || units.GetIsUnitSuspended(target)
                || units.GetCombatZoneEntityHandle(target) != units.GetCombatZoneEntityHandle(zone.Creator)
                || !world.GetWorldBoardDBRo().GetHasEntity(target)) return false;
            return (zone.Aura.TeamAlignment & TeamAlignmentHelper.GetTeamAlignment(units.GetTeam(zone.Creator), units.GetTeam(target))) != 0
                && Covers(zone, target, world, world.GetWorldBoardDBRo().GetEntityPosition(target));
        }
    }
}
