using System.Collections.Generic;
using FixedPointy;
using InkboundAccess.Exploration;
using InkboundAccess.Localization;
using InkboundAccess.Screens;
using ShinyShoe;
using ShinyShoe.Ares;
using Data = ShinyShoe.Ares.SharedSOs;

namespace InkboundAccess.Combat
{
    // Ground controllers render independently of the ordinary unit/intent UI.
    // Keep one eligibility path for sounds, cursor reads, scanner boundaries and buffers.
    internal static class ThreatZones
    {
        internal sealed class Zone
        {
            internal EntityHandle Owner;
            internal Data.UnitData Unit;
            internal IncomingThreats.Intent Intent;
            internal FixVec2 Target;
            internal HazardShape Shape;
            internal bool TeamWide => Intent.Ability.GetTargetInfo().GetRangeMode() == RangeMode.TeamImmediate;
            internal bool Ground => IsGround(Unit);
        }

        internal static bool IsGround(Data.UnitData unit) => unit != null && (unit.IsGroundGunk || unit.IsCombatZoneBlight);

        private static Data.UnitData Unit(EntityHandle owner, WorldState.IReadonly world)
        {
            if (world.GetScriptableObjectDBRo().TryGetGuid(owner, out var id)
                && WorldModel.Application.AssetLibrary.TryGetData<Data.UnitData>(id, out var data, false)) return data;
            return null;
        }

        internal static string Label(Zone zone, WorldState.IReadonly world)
        {
            if (zone.Unit?.IsCombatZoneBlight == true)
            {
                string name = GameText.Key(zone.Unit.NameKey);
                return string.IsNullOrWhiteSpace(name) ? IncomingThreats.SourceName(zone.Owner, world) : name;
            }
            return Loc.T("zones.source_shape", new { name = IncomingThreats.SourceName(zone.Owner, world),
                shape = ZoneShapeText.ResolvedName(zone.Shape, zone.Intent.Ability.GetTargetInfo()) });
        }

        internal static bool Covers(Zone zone, WorldState.IReadonly world, EntityHandle local, FixVec2 position)
            => !zone.TeamWide && ((position == world.GetWorldBoardDBRo().GetEntityPosition(local) && zone.Intent.Hits)
                || TelegraphBoundary.ContainsFootprint(world, zone.Owner, local,
                    zone.Intent.Ability.GetTargetInfo(), zone.Shape, position));

        internal static bool DangerAt(WorldState.IReadonly world, EntityHandle local, FixVec2 position)
        {
            foreach (var zone in Collect(world, local))
                if (Covers(zone, world, local, position)) return true;
            foreach (var aura in AuraZones.Collect(world, local))
                if (aura.Hostile && AuraZones.Covers(aura, local, world, position)) return true;
            return false;
        }

        internal static IEnumerable<Zone> Collect(WorldState.IReadonly world, EntityHandle local)
        {
            var app = WorldModel.Application;
            var units = world.GetUnitCombatDBRo();
            var combat = units.GetCombatZoneEntityHandle(local);
            var intents = world.GetAIActionIntentDBRo();
            foreach (var owner in intents.GetAIActionIntentEntityHandles())
            {
                if (!units.GetHasEntity(owner) || units.GetCombatZoneEntityHandle(owner) != combat
                    || units.GetIsDead(owner) || units.IsPreSpawned(owner) || units.GetIsDespawned(owner)
                    || units.GetIsUnitSuspended(owner)) continue;
                var data = Unit(owner, world);
                bool ground = IsGround(data);
                if (!ground && (!units.GetTeam(owner).HasFlag(Team.Enemy)
                    || !app.AppViewersDB.TryGetViewer<IDataViewerEntityGeneral>(owner, out var viewer)
                    || !WorldModel.IsVisible(viewer))) continue;
                var state = intents.GetAIActionIntentState(owner);
                if (state == null || !state.TryGetRegularIntentState(out var regular, out var unused)) continue;
                var intent = IncomingThreats.GetIntent(owner, world, app.AssetLibrary, local, includeUnshown: ground);
                if (intent == null || (intent.Direct && !ground)) continue;
                var info = intent.Ability.GetTargetInfo();
                var alignment = TeamAlignmentHelper.GetTeamAlignment(units.GetTeam(owner), units.GetTeam(local));
                if ((info.GetTeamAlignment() & alignment) == 0) continue;
                bool affects = false;
                foreach (var wrapper in intent.Ability.GetActionDataWrappers())
                    if (!wrapper.GetSelfOnly() && (wrapper.GetTeamAlignment() & alignment) != 0) { affects = true; break; }
                if (!affects) continue;
                HazardShape shape = null;
                if (info.GetRangeMode() != RangeMode.TeamImmediate)
                {
                    bool shaped = ground
                        ? TelegraphBoundary.TryGroundShape(world, owner, info, regular.TargetPos, out shape)
                        : TelegraphBoundary.TryShape(world, owner, info, regular.TargetPos, out shape);
                    if (!shaped) continue;
                }
                yield return new Zone { Owner = owner, Unit = data, Intent = intent, Target = regular.TargetPos, Shape = shape };
            }
        }
    }
}
