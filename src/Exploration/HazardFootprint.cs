using System;
using System.Collections.Generic;
using Point = InkboundAccess.Exploration.ZoneBoundary.Point;

namespace InkboundAccess.Exploration
{
    // Positions of a player's center that overlap a native attack. Keep drawn shapes separate.
    internal static class HazardFootprint
    {
        internal static void Add(HazardShape shape, double radius, ICollection<HazardShape> output,
            double? coneBodyOuter = null, double? coneEdgeOuter = null)
        {
            radius = Math.Max(0, radius);
            switch (shape.Kind)
            {
                case HazardShape.ShapeKind.Circle:
                    Circle(shape.Center, shape.Outer + radius, output);
                    break;
                case HazardShape.ShapeKind.Ring:
                    // DynamicTorus uses center distance, with no targeting-radius expansion.
                    output.Add(shape);
                    break;
                case HazardShape.ShapeKind.Rectangle:
                    var delta = shape.End - shape.Center;
                    double length = ZoneBoundary.Length(delta);
                    if (length <= 1e-10) break; // Native rectangle overlap rejects zero length.
                    var side = new Point(-delta.Z, delta.X) * (shape.Width / (2 * length));
                    output.Add(shape);
                    Capsule(shape.Center + side, shape.End + side, radius, output);
                    Capsule(shape.End + side, shape.End - side, radius, output);
                    Capsule(shape.End - side, shape.Center - side, radius, output);
                    Capsule(shape.Center - side, shape.Center + side, radius, output);
                    break;
                case HazardShape.ShapeKind.Sector:
                    // TargetSelector tests max(distance - radius, 0) against min/max range.
                    // Its inner exclusion therefore moves OUTWARD, rather than being dilated.
                    output.Add(new HazardShape { Kind = HazardShape.ShapeKind.Sector,
                        Center = shape.Center, End = shape.End, Width = shape.Width,
                        Inner = shape.Inner > 0 ? shape.Inner + radius : 0,
                        Outer = (coneBodyOuter ?? shape.Outer) + radius });
                    if (shape.Width >= 360) break;
                    double heading = Math.Atan2(shape.End.Z, shape.End.X);
                    double half = shape.Width * Math.PI / 360;
                    foreach (double angle in new[] { heading - half, heading + half })
                    {
                        var direction = new Point(Math.Cos(angle), Math.Sin(angle));
                        Capsule(shape.Center + direction * shape.Inner,
                            shape.Center + direction * (coneEdgeOuter ?? shape.Outer), radius, output);
                    }
                    break;
            }
        }

        private static void Circle(Point center, double radius, ICollection<HazardShape> output)
        { output.Add(new HazardShape { Center = center, Outer = radius }); }

        private static void Capsule(Point start, Point end, double radius, ICollection<HazardShape> output)
        {
            if (radius <= 0) return;
            if (ZoneBoundary.Length(end - start) > 1e-10)
                output.Add(new HazardShape { Kind = HazardShape.ShapeKind.Rectangle,
                    Center = start, End = end, Width = radius * 2 });
            Circle(start, radius, output);
            Circle(end, radius, output);
        }
    }
}
