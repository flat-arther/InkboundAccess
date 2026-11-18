using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using FixedPointy;
using InkboundAccess.Exploration;
using InkboundAccess.Localization;
using ShinyShoe.Ares;
using Data = ShinyShoe.Ares.SharedSOs;
using Point = InkboundAccess.Exploration.ZoneBoundary.Point;

namespace InkboundAccess.Combat
{
    /// <summary>Shared names and concise native dimensions for targeting, scanner and hazard readouts.</summary>
    internal static class ZoneShapeText
    {
        private static string Number(double value) => value.ToString("0.#", CultureInfo.CurrentCulture);

        internal static string Name(Data.TargetInfo.IReadonly info, bool aura = false)
        {
            if (aura) return Loc.T("zone.name.aura");
            string key;
            switch (info?.GetRangeMode())
            {
                case RangeMode.TeamImmediate: key = "team_wide"; break;
                case RangeMode.Cone: case RangeMode.DynamicCone:
                    key = info.GetWidth().ToFloat() >= 360
                        ? (info.GetRangeRo().GetMinRange() > Fix.Zero ? "ring" : "aura") : "cone"; break;
                case RangeMode.DynamicTorus: key = "ring"; break;
                case RangeMode.TotemRadialDistance: key = "aura"; break;
                case RangeMode.RadialDistance: case RangeMode.EnemyRadialDistance: case RangeMode.DynamicEnemyRadialDistance:
                    key = "circle"; break;
                case RangeMode.ScaledRadialDistance: key = "scaling_circle"; break;
                case RangeMode.StraightLine: case RangeMode.StraightLineVariableRange: case RangeMode.DynamicStraightLine:
                case RangeMode.RuhnstoneStraightLineTargetLimit: case RangeMode.SecondaryStraightLine: key = "line"; break;
                case RangeMode.SkillShot: case RangeMode.SecondarySkillshot: key = "projectile"; break;
                default: key = "area"; break;
            }
            return Loc.T("zone.name." + key);
        }

        internal static string ResolvedName(HazardShape shape, Data.TargetInfo.IReadonly info, bool aura = false)
        {
            if (shape != null && IsRing(shape, info)) return Loc.T("zone.name.ring");
            if (aura || shape == null) return Name(info, aura);
            if (info?.GetRangeMode() == RangeMode.DirectUnit) return Loc.T("zone.name.circle");
            if (info != null) return Name(info);
            return Loc.T("zone.name." + (shape.Kind == HazardShape.ShapeKind.Rectangle ? "line"
                : shape.Kind == HazardShape.ShapeKind.Sector ? (shape.Width >= 360 ? "aura" : "cone") : "circle"));
        }

        internal static string Describe(HazardShape shape, Data.TargetInfo.IReadonly info = null, bool aura = false, bool facing = true)
            => Message.Join("\n", Message.Raw(ResolvedName(shape, info, aura)), Message.Raw(Dimensions(shape, info, facing))).Resolve();

        // A DirectUnit ground footprint uses the ring geometry even when its center is covered.
        private static bool IsRing(HazardShape shape, Data.TargetInfo.IReadonly info)
            => (shape.Kind == HazardShape.ShapeKind.Ring && (shape.Inner > 0 || info?.GetRangeMode() != RangeMode.DirectUnit))
            || (shape.Kind == HazardShape.ShapeKind.Sector && shape.Width >= 360 && shape.Inner > 0);

        internal static string Dimensions(HazardShape shape, Data.TargetInfo.IReadonly info = null, bool facing = true)
        {
            var parts = new List<Message>();
            bool ring = IsRing(shape, info);
            if (ring)
                parts.Add(Message.Raw(Loc.T("zone.ring", new { inner = Number(shape.Inner), outer = Number(shape.Outer) })));
            else if (shape.Kind == HazardShape.ShapeKind.Rectangle)
                parts.Add(Message.Raw(Loc.T("zone.line", new { length = Number(ZoneBoundary.Length(shape.End - shape.Center)), width = Number(shape.Width) })));
            else if (shape.Kind == HazardShape.ShapeKind.Sector && shape.Width < 360)
                parts.Add(Message.Raw(Loc.T("zone.cone", new { angle = Number(shape.Width), reach = Number(shape.Outer) })));
            else parts.Add(Message.Raw(Loc.T("zone.circle", new { radius = Number(shape.Outer) })));
            if (!ring && shape.Inner > 0) parts.Add(Message.Raw(Loc.T("zone.minimum", new { min = Number(shape.Inner) })));
            if (facing && (shape.Kind == HazardShape.ShapeKind.Rectangle || (shape.Kind == HazardShape.ShapeKind.Sector && shape.Width < 360)))
            {
                var direction = shape.Kind == HazardShape.ShapeKind.Rectangle ? shape.End - shape.Center : shape.End;
                if (ZoneBoundary.Length(direction) > 1e-10)
                {
                    double degrees = (Math.Atan2(direction.X, direction.Z) * 180 / Math.PI + 360) % 360;
                    parts.Add(Message.Raw(Loc.T("zone.facing", new { direction = Spatial.Direction(direction.X, direction.Z), degrees = Number(degrees) })));
                }
                else parts.Add(Message.Raw(Loc.T("zone.facing_unavailable")));
            }
            if (info?.UseDistanceDamageScaling == true && info.NumSegments > 1)
            {
                var boundaries = info.UseCustomSegments ? info.CustomSegments.Select(p => shape.Outer * p / 100.0)
                    : Enumerable.Range(1, info.NumSegments - 1).Select(i => shape.Outer * i / info.NumSegments);
                parts.Add(Message.Raw(Loc.T("zone.bands", new { boundaries = Message.Join("\n", boundaries.Select(p => Message.Raw(Number(p))).ToArray()) })));
            }
            return Message.Join("\n", parts.ToArray()).Resolve();
        }

        // Binding/scanner descriptions have an intended maximum reach but no fixed world facing.
        // Resolved zones use TelegraphBoundary.TryShape and Describe with the actual native geometry.
        internal static string Targeting(Data.TargetInfo.IReadonly info, int index, bool includePlacement = true,
            WorldState.IReadonly world = null, EntityHandle owner = default, FixVec2 target = default)
        {
            double min = info.GetRangeRo().GetMinRange().ToFloat(), max = info.GetRangeRo().GetMaxRange().ToFloat();
            double width = info.GetWidth().ToFloat();
            var mode = info.GetRangeMode();
            if (mode == RangeMode.TeamImmediate) return Name(info);
            bool dynamic = mode == RangeMode.DynamicTorus || mode == RangeMode.DynamicCone
                || mode == RangeMode.DynamicStraightLine || mode == RangeMode.DynamicEnemyRadialDistance;
            FixVec2 parameter = default;
            if (dynamic)
            {
                var values = info.GetTargetingParamsFixVec2();
                if (index < 0 || index >= values.Count) return Loc.T("zone.unknown");
                parameter = values[index]; max = parameter.Y.ToFloat();
                if (mode != RangeMode.DynamicTorus)
                {
                    // Arc parameters are an arena angle and percentage, not meters.
                    if (world != null && owner.IsValid && TelegraphBoundary.TryShape(world, owner, info, target, out var resolved))
                        return Describe(resolved, info, facing: false);
                    return Message.Join("\n", Message.Raw(Name(info)), Message.Raw(Loc.T("zone.dimensions_unavailable"))).Resolve();
                }
            }
            var shape = new HazardShape();
            bool placement = false;
            switch (mode)
            {
                case RangeMode.RadialDistance: shape.Outer = width / 2; placement = true; break;
                case RangeMode.TotemRadialDistance: shape.Outer = width / 2; break;
                case RangeMode.EnemyRadialDistance: shape.Outer = width; break;
                case RangeMode.DynamicEnemyRadialDistance: shape.Outer = width; placement = true; break;
                case RangeMode.ScaledRadialDistance: shape.Outer = width; placement = true; break;
                case RangeMode.DynamicTorus:
                    shape.Kind = HazardShape.ShapeKind.Ring; shape.Inner = parameter.X.ToFloat(); shape.Outer = max; break;
                case RangeMode.Cone: case RangeMode.DynamicCone:
                    shape.Kind = HazardShape.ShapeKind.Sector; shape.Inner = min; shape.Outer = max; shape.Width = width; break;
                case RangeMode.StraightLine: case RangeMode.StraightLineVariableRange: case RangeMode.DynamicStraightLine:
                case RangeMode.RuhnstoneStraightLineTargetLimit: case RangeMode.SecondaryStraightLine:
                case RangeMode.SkillShot: case RangeMode.SecondarySkillshot:
                    shape.Kind = HazardShape.ShapeKind.Rectangle; shape.End = new Point(0, Math.Max(0, max - min)); shape.Width = width; break;
                default: return null;
            }
            var parts = new List<Message> { Message.Raw(Describe(shape, info, facing: false)) };
            if (placement && includePlacement)
            {
                parts.Add(Message.Raw(Loc.T("zone.range", new { range = Number(max) })));
                if (min > 0) parts.Add(Message.Raw(Loc.T("zone.minimum", new { min = Number(min) })));
            }
            else if (shape.Kind == HazardShape.ShapeKind.Rectangle && min > 0)
                parts.Add(Message.Raw(Loc.T("zone.minimum", new { min = Number(min) })));
            if (mode == RangeMode.TotemRadialDistance) parts.Add(Message.Raw(Loc.T("zone.at_totem")));
            if (mode == RangeMode.StraightLineVariableRange || mode == RangeMode.RuhnstoneStraightLineTargetLimit)
                parts.Add(Message.Raw(Loc.T("zone.variable_length")));
            if (mode == RangeMode.SkillShot || mode == RangeMode.SecondarySkillshot)
                parts.Add(Message.Raw(Loc.T("zone.first_target")));
            if (mode == RangeMode.SecondaryStraightLine || mode == RangeMode.SecondarySkillshot)
                parts.Add(Message.Raw(Loc.T("zone.beyond_impact")));
            return Message.Join("\n", parts.ToArray()).Resolve();
        }
    }
}
