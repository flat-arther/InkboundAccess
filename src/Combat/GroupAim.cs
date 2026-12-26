using System;
using System.Collections.Generic;

namespace InkboundAccess.Combat
{
    // All points are relative to the caster. Geometry only proposes pointers.
    // The game's selector decides membership, including mutations and secondary effects.
    internal static class GroupAim
    {
        internal readonly struct Disc
        {
            internal readonly double X, Y, Radius;
            internal Disc(double x, double y, double radius) { X = x; Y = y; Radius = radius; }
        }

        // Between successive contact angles the same units overlap the footprint.
        // Check contacts too, for inclusive hits and tangent circles.
        private static void Sweep(List<double> angles, Action<double> visit)
        {
            angles.Sort();
            for (int i = 0; i < angles.Count; i++)
            {
                double a = angles[i], b = i + 1 < angles.Count ? angles[i + 1] : angles[0] + Math.PI * 2;
                visit((a + b) / 2);
                visit(a);
            }
        }

        private static void Edges(List<double> angles, double center, double half)
        {
            angles.Add(Math.Atan2(Math.Sin(center - half), Math.Cos(center - half)));
            angles.Add(Math.Atan2(Math.Sin(center + half), Math.Cos(center + half)));
        }

        internal static void Directions(List<Disc> units, double min, double max, double width,
            bool cone, Action<double, double> visit)
        {
            var angles = new List<double>();
            foreach (var u in units)
            {
                double d = Math.Sqrt(u.X * u.X + u.Y * u.Y);
                if (d == 0) continue;
                double a = Math.Atan2(u.Y, u.X);
                angles.Add(a);
                if (cone)
                {
                    Edges(angles, a, width * Math.PI / 360 + Math.Asin(Math.Min(1, u.Radius / d)));
                    continue;
                }
                // A line is a finite rectangle expanded by the unit radius.
                double w = width / 2;
                Edges(angles, a, Math.Asin(Math.Min(1, (w + u.Radius) / d)));
                foreach (double end in new[] { min, max })
                {
                    double face = end == min ? min - u.Radius : max + u.Radius;
                    if (Math.Abs(face) <= d) Edges(angles, a, Math.Acos(face / d));
                    double corner = Math.Sqrt(end * end + w * w);
                    if (corner == 0 || Math.Abs(d - corner) > u.Radius) continue;
                    double cos = (d * d + corner * corner - u.Radius * u.Radius) / (2 * d * corner);
                    double arc = Math.Acos(Math.Max(-1, Math.Min(1, cos)));
                    Edges(angles, a, Math.Atan2(w, end) + arc);
                    Edges(angles, a, Math.Atan2(w, end) - arc);
                }
            }
            Sweep(angles, a => visit(max * Math.Cos(a), max * Math.Sin(a)));
        }

        internal static void Circles(List<Disc> units, double min, double max, double radius,
            Action<double, double> visit)
        {
            // A legal center lies in the cast annulus and in each expanded unit disc.
            // Sample the arcs formed by their intersections, including range boundaries.
            // Prefer a center between two targets over grazing both at an intersection.
            for (int i = 0; i < units.Count; i++)
                for (int j = 0; j < i; j++)
                    visit((units[i].X + units[j].X) / 2, (units[i].Y + units[j].Y) / 2);
            var discs = units.ConvertAll(u => new Disc(u.X, u.Y, u.Radius + radius));
            if (min > 0) discs.Add(new Disc(0, 0, min));
            if (max > 0) discs.Add(new Disc(0, 0, max));
            foreach (var a in discs)
            {
                if (a.Radius <= 0) continue;
                var angles = new List<double> { Math.Atan2(-a.Y, -a.X) };
                foreach (var b in discs)
                {
                    double x = b.X - a.X, y = b.Y - a.Y, d = Math.Sqrt(x * x + y * y);
                    if (d == 0 || d > a.Radius + b.Radius || d < Math.Abs(a.Radius - b.Radius)) continue;
                    double cos = (a.Radius * a.Radius + d * d - b.Radius * b.Radius) / (2 * a.Radius * d);
                    Edges(angles, Math.Atan2(y, x), Math.Acos(Math.Max(-1, Math.Min(1, cos))));
                }
                Sweep(angles, angle =>
                {
                    // Also step inside the boundary to tolerate fixed-point rounding.
                    double x = Math.Cos(angle), y = Math.Sin(angle);
                    double inset = a.Radius + (a.X == 0 && a.Y == 0 && a.Radius == min ? .001 : -.001);
                    visit(a.X + x * inset, a.Y + y * inset);
                    visit(a.X + x * a.Radius, a.Y + y * a.Radius);
                });
            }
        }
    }
}
