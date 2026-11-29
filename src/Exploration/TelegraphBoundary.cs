using FixedPointy;
using ShinyShoe.Ares;
using Data = ShinyShoe.Ares.SharedSOs;
using Point = InkboundAccess.Exploration.ZoneBoundary.Point;

namespace InkboundAccess.Exploration
{
    internal static class TelegraphBoundary
    {
        private static Point PointOf(FixVec2 value) => new Point(value.X.ToFloat(), value.Y.ToFloat());

        // Ground controllers can use a regular DirectUnit intent as a persistent
        // radius. Ordinary enemies' direct attacks remain outside the area field.
        internal static bool TryGroundShape(WorldState.IReadonly world, EntityHandle owner,
            Data.TargetInfo.IReadonly info, FixVec2 target, out HazardShape shape)
        {
            if (info.GetRangeMode() != RangeMode.DirectUnit)
                return TryShape(world, owner, info, target, out shape);
            shape = null;
            if (!TotemHelper.TryGetCasterOrTotemEntityHandle(info, owner, world.GetTotemDBRo(), out var caster)
                || !world.GetWorldBoardDBRo().GetHasEntity(caster)) return false;
            // Native DirectUnit tests center distance, without adding player radius.
            shape = new HazardShape { Kind = HazardShape.ShapeKind.Ring,
                Center = PointOf(world.GetWorldBoardDBRo().GetEntityPosition(caster)),
                Inner = info.GetRangeRo().GetMinRange().ToFloat(), Outer = info.GetRangeRo().GetMaxRange().ToFloat() };
            return true;
        }

        internal static void AddFootprint(WorldState.IReadonly world, EntityHandle owner, EntityHandle local,
            Data.TargetInfo.IReadonly info, HazardShape shape, System.Collections.Generic.ICollection<HazardShape> output)
        {
            double radius = world.GetUnitCombatDBRo().GetTargetingRadius(local).ToFloat();
            if (info.GetRangeMode() == RangeMode.DynamicCone)
            {
                // Preserve the native dynamic cone's separate body and side-segment ranges.
                double body = shape.Outer * System.Math.Abs(1 - shape.Inner);
                HazardFootprint.Add(shape, radius, output, body, info.GetRangeRo().GetMaxRange().ToFloat());
            }
            else if (info.GetRangeMode() == RangeMode.RuhnstoneStraightLineTargetLimit)
            {
                // The native charge selects its victim before rounding the stopping point
                // through fixed-point normalization/multiplication. That rounded endpoint
                // can stop just short of touching the selected victim's radius. Preserve the
                // drawn boundary, but make its audio footprint inclusive of this precision
                // loss (12 fractional bits, with error growing along the normalized ray).
                // The drawn charge stops at the first unit, which is often the listener itself.
                // A footprint ending at the listener would follow every step backwards along
                // the line, so measure where the charge stops when the listener is elsewhere.
                var charge = shape;
                if (TryChargeShape(world, owner, info, shape, local, out var unblocked)) charge = unblocked;
                var delta = charge.End - charge.Center;
                double length = ZoneBoundary.Length(delta);
                if (length > 1e-10)
                {
                    double padding = (4 + length) / 4096;
                    var inclusive = new HazardShape { Kind = charge.Kind, Center = charge.Center,
                        End = charge.End + delta * (padding / length), Width = charge.Width };
                    HazardFootprint.Add(inclusive, radius, output);
                }
                else HazardFootprint.Add(charge, radius, output);
            }
            else HazardFootprint.Add(shape, radius, output);
        }

        // TargetSelector.FindTargetLimitTargetPosition, skipping one unit: the charge rectangle
        // up to the nearest other eligible unit, maximum range or arena fence.
        private static bool TryChargeShape(WorldState.IReadonly world, EntityHandle owner,
            Data.TargetInfo.IReadonly info, HazardShape drawn, EntityHandle ignored, out HazardShape shape)
        {
            shape = null;
            var board = world.GetWorldBoardDBRo();
            var units = world.GetUnitCombatDBRo();
            if (!TotemHelper.TryGetCasterOrTotemEntityHandle(info, owner, world.GetTotemDBRo(), out var caster)
                || !board.GetHasEntity(caster)) return false;
            var origin = board.GetEntityPosition(caster);
            var aim = new FixVec2(((float)drawn.End.X).ToFix(), ((float)drawn.End.Z).ToFix()) - origin;
            if (aim.GetMagnitude() <= Fix.Zero) return false;
            var direction = aim.Normalize();
            var range = info.GetRangeRo();
            var end = origin + direction * range.GetMaxRange();
            var start = origin + direction * range.GetMinRange();
            var zones = world.GetCombatZoneDBRo();
            var zone = zones.GetFirstActiveCombatZone();
            var fence = zone.IsValid && zones.GetHasEntity(zone) ? zones.GetFenceRadius(zone) : Fix.Zero;
            var alignment = info.GetTeamAlignment();
            var team = units.GetTeam(owner);
            var nearest = Fix.MaxValue;
            foreach (var unit in units.GetUnits())
            {
                if (unit == caster || unit == ignored || units.GetIsDead(unit) || units.IsPreSpawned(unit)
                    || units.GetInvulnerable(unit)
                    || (alignment & TeamAlignmentHelper.GetTeamAlignment(team, units.GetTeam(unit))) == 0) continue;
                var position = board.GetEntityPosition(unit);
                var radius = units.GetTargetingRadius(unit);
                if (!TargetSelector.DoesRectangleIntersectCircleInclusive(position, radius, start, end,
                    info.GetWidth(), out _)) continue;
                var distance = (origin - position).GetMagnitude() - radius;
                if (distance < nearest) { nearest = distance; end = origin + direction * distance; }
            }
            var length = (origin - end).GetMagnitude();
            var stop = origin + direction * length;
            if (zone.IsValid && board.GetHasEntity(zone))
            {
                var beyond = (stop - board.GetEntityPosition(zone)).GetMagnitude() - fence;
                if (beyond > Fix.Zero) { length -= beyond; stop = origin + direction * length; }
            }
            var originPoint = PointOf(origin);
            var stopPoint = PointOf(stop);
            shape = new HazardShape { Kind = HazardShape.ShapeKind.Rectangle, End = stopPoint, Width = drawn.Width,
                Center = originPoint + PointOf(direction) * System.Math.Min(range.GetMinRange().ToFloat(),
                    ZoneBoundary.Length(stopPoint - originPoint)) };
            return true;
        }

        internal static bool ContainsFootprint(WorldState.IReadonly world, EntityHandle owner, EntityHandle local,
            Data.TargetInfo.IReadonly info, HazardShape shape, FixVec2 position)
        {
            var footprint = new System.Collections.Generic.List<HazardShape>();
            AddFootprint(world, owner, local, info, shape, footprint);
            var point = PointOf(position);
            return footprint.Exists(part => part.Contains(point));
        }

        // Native drawn dimensions, without inflating by player radius. Shared with scanner geometry.
        internal static bool TryShape(WorldState.IReadonly world, EntityHandle owner,
            Data.TargetInfo.IReadonly info, FixVec2 target, out HazardShape shape)
        {
            shape = null;
            var board = world.GetWorldBoardDBRo();
            if (!TotemHelper.TryGetCasterOrTotemEntityHandle(info, owner, world.GetTotemDBRo(), out var caster)
                || !board.GetHasEntity(caster)) return false;
            var origin = PointOf(board.GetEntityPosition(caster));
            var mode = info.GetRangeMode();
            int index = world.GetUnitCombatDBRo().GetDynamicTargetingIndex(owner);
            if (mode == RangeMode.DynamicCone || mode == RangeMode.DynamicStraightLine || mode == RangeMode.DynamicEnemyRadialDistance)
            {
                var parameters = info.GetTargetingParamsFixVec2();
                if (index < 0 || index >= parameters.Count || !CombatEngineHelper.TryGetArcToWorldPosition(world,
                    caster, parameters[index].X, parameters[index].Y, out target)) return false;
            }
            var destination = PointOf(target);
            var delta = destination - origin;
            double distance = ZoneBoundary.Length(delta);
            var direction = distance > 1e-10 ? delta * (1 / distance) : new Point(0, 0);
            double min = info.GetRangeRo().GetMinRange().ToFloat();
            double max = info.GetRangeRo().GetMaxRange().ToFloat();
            double width = info.GetWidth().ToFloat();
            shape = new HazardShape();
            switch (mode)
            {
                case RangeMode.RadialDistance:
                    shape.Center = destination; shape.Outer = width / 2; break;
                case RangeMode.TotemRadialDistance:
                    shape.Center = origin; shape.Outer = width / 2; break;
                case RangeMode.EnemyRadialDistance:
                case RangeMode.DynamicEnemyRadialDistance:
                    shape.Center = destination; shape.Outer = width; break;
                case RangeMode.ScaledRadialDistance:
                    shape.Center = origin + direction * System.Math.Min(distance, max); shape.Outer = width; break;
                case RangeMode.DynamicTorus:
                    var parameters = info.GetTargetingParamsFixVec2();
                    if (index < 0 || index >= parameters.Count) return false;
                    shape.Kind = HazardShape.ShapeKind.Ring;
                    shape.Center = PointOf(board.GetEntityPosition(owner));
                    shape.Inner = parameters[index].X.ToFloat(); shape.Outer = parameters[index].Y.ToFloat(); break;
                case RangeMode.Cone:
                case RangeMode.DynamicCone:
                    shape.Kind = HazardShape.ShapeKind.Sector;
                    shape.Center = origin; shape.End = delta; shape.Inner = min;
                    shape.Outer = mode == RangeMode.DynamicCone ? distance : max; shape.Width = width; break;
                case RangeMode.StraightLine:
                case RangeMode.SkillShot:
                case RangeMode.StraightLineVariableRange:
                case RangeMode.DynamicStraightLine:
                case RangeMode.SecondarySkillshot:
                case RangeMode.SecondaryStraightLine:
                    shape.Kind = HazardShape.ShapeKind.Rectangle;
                    var start = mode == RangeMode.SecondarySkillshot || mode == RangeMode.SecondaryStraightLine ? destination : origin;
                    double range = mode == RangeMode.StraightLineVariableRange ? System.Math.Max(min, System.Math.Min(max, distance)) : max;
                    shape.Center = start + direction * min;
                    shape.End = mode == RangeMode.DynamicStraightLine ? destination : start + direction * range;
                    shape.Width = width; break;
                case RangeMode.RuhnstoneStraightLineTargetLimit:
                    // Charges stop at the first eligible unit or the arena boundary. Use the
                    // same resolver as EnemyStraightLineTargetLimitTargetingElement, rather
                    // than extending the warning through a blocker to maximum range.
                    var endpoint = TargetSelector.FindTargetLimitTargetPosition(owner, info, target,
                        world, board, world.GetTotemDBRo(), out _);
                    shape.Kind = HazardShape.ShapeKind.Rectangle;
                    shape.End = PointOf(endpoint);
                    shape.Center = origin + direction * System.Math.Min(min, ZoneBoundary.Length(shape.End - origin));
                    shape.Width = width; break;
                default: shape = null; return false; // Unit/path selection has no geometric zone boundary.
            }
            return true;
        }
    }
}
