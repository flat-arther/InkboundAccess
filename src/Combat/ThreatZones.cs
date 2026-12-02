using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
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

        internal static int DamageBand(Zone zone, WorldState.IReadonly world, EntityHandle local, FixVec2 position)
        {
            var info = zone.Intent.Ability.GetTargetInfo();
            int count = DamageBandCount(info);
            if (count == 0) return 0;
            var origin = world.GetWorldBoardDBRo().GetEntityPosition(zone.Owner);
            var radius = world.GetUnitCombatDBRo().GetTargetingRadius(local);
            int segment = DamageHelper.GetAppliedScaledDistanceSegments(origin, position, radius, info);
            // The native segment increases toward the caster. Number bands outward from 1.
            return Math.Max(1, Math.Min(count, count - segment));
        }

        private static int DamageBandCount(Data.TargetInfo.IReadonly info)
            => info.UseDistanceDamageScaling && info.NumSegments > 1 && info.GetWidth() > Fix.Zero ? info.NumSegments : 0;

        // A layer contributes only where the placed attack also covers the character. The band
        // boundaries themselves are measured from the caster by the native damage calculation.
        internal static void AddDamageBandLayers(Zone zone, WorldState.IReadonly world, EntityHandle local,
            HazardShape footprint, List<HazardShape> shapes)
        {
            var info = zone.Intent.Ability.GetTargetInfo();
            int count = DamageBandCount(info);
            if (count == 0) return;

            var width = info.GetWidth();
            var hitRadius = world.GetUnitCombatDBRo().GetTargetingRadius(local);
            if (info.ScaledMaxMultiplier < info.ScaledMinMultiplier) hitRadius = -hitRadius;
            var origin = world.GetWorldBoardDBRo().GetEntityPosition(zone.Owner);
            var center = new ZoneBoundary.Point(origin.X.ToFloat(), origin.Y.ToFloat());
            bool custom = info.UseCustomSegments;
            var boundaries = custom
                ? info.CustomSegments.OrderBy(percent => percent).Take(count - 1).Select(percent => width * percent / 100)
                : Enumerable.Range(1, count - 1).Select(band => width / count * band);
            int remaining = count - 1;
            foreach (var boundary in boundaries)
            {
                double radius = (boundary + hitRadius).ToFloat();
                if (radius > 0 || (radius == 0 && !custom))
                    shapes.Add(new HazardShape { Center = center, Outer = radius, Clip = footprint, ExclusiveOuter = custom });
                remaining--;
            }
            // If a custom definition omits boundaries, the native segment never drops these layers.
            for (int i = 0; i < remaining; i++) shapes.Add(footprint);
        }

        internal static string TransitionKey(Zone zone, int band)
        {
            string source = "intent:" + zone.Owner.Handle + ":" + zone.Intent.Ability.Guid;
            return band == 0 ? source : source + ":band:" + band.ToString(CultureInfo.InvariantCulture);
        }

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
