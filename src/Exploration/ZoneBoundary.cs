using System;

namespace InkboundAccess.Exploration
{
    // Closest points on the boundary, including when the player is already inside the zone.
    internal static class ZoneBoundary
    {
        internal struct Point
        {
            internal double X, Z;
            internal Point(double x, double z) { X = x; Z = z; }
            public static Point operator +(Point a, Point b) => new Point(a.X + b.X, a.Z + b.Z);
            public static Point operator -(Point a, Point b) => new Point(a.X - b.X, a.Z - b.Z);
            public static Point operator *(Point a, double b) => new Point(a.X * b, a.Z * b);
        }

        private static double Dot(Point a, Point b) => a.X * b.X + a.Z * b.Z;
        internal static double Length(Point a) => Math.Sqrt(Dot(a, a));
        private static Point Unit(Point a) => Length(a) > 1e-10 ? a * (1 / Length(a)) : new Point(0, 1);
        private static double Clamp(double value, double min, double max) => Math.Max(min, Math.Min(max, value));

        internal static Point Circle(Point player, Point center, double radius) => center + Unit(player - center) * Math.Max(0, radius);

        internal static bool InCircle(Point player, Point center, double radius) => Length(player - center) <= Math.Max(0, radius);
        internal static bool InRing(Point player, Point center, double inner, double outer)
        {
            double distance = Length(player - center);
            return distance >= Math.Max(0, inner) && distance <= outer;
        }

        internal static bool InRectangle(Point player, Point start, Point end, double width)
        {
            var forward = Unit(end - start);
            var offset = player - start;
            double along = Dot(offset, forward);
            double across = Dot(offset, new Point(-forward.Z, forward.X));
            return along >= 0 && along <= Length(end - start) && Math.Abs(across) <= Math.Max(0, width) / 2;
        }

        internal static bool InSector(Point player, Point center, Point direction, double inner, double outer, double degrees)
        {
            var offset = player - center;
            double distance = Length(offset);
            if (distance < Math.Max(0, inner) || distance > outer) return false;
            if (distance < 1e-10 || degrees >= 360) return true;
            double angle = Math.Atan2(offset.Z, offset.X) - Math.Atan2(direction.Z, direction.X);
            return Math.Abs(Math.Atan2(Math.Sin(angle), Math.Cos(angle))) <= Math.Max(0, degrees) * Math.PI / 360;
        }

        internal static Point Ring(Point player, Point center, double inner, double outer)
        {
            var best = Circle(player, center, outer);
            if (inner > 0) Choose(player, Circle(player, center, inner), ref best);
            return best;
        }

        private static Point Segment(Point player, Point a, Point b)
        {
            var delta = b - a;
            double square = Dot(delta, delta);
            return a + delta * (square > 1e-20 ? Clamp(Dot(player - a, delta) / square, 0, 1) : 0);
        }

        private static void Choose(Point player, Point candidate, ref Point best)
        {
            if (Dot(candidate - player, candidate - player) < Dot(best - player, best - player)) best = candidate;
        }

        internal static Point Rectangle(Point player, Point start, Point end, double width)
        {
            var forward = Unit(end - start);
            var side = new Point(-forward.Z, forward.X) * (Math.Max(0, width) / 2);
            var a = start + side; var b = end + side;
            var c = end - side; var d = start - side;
            var best = Segment(player, a, b);
            Choose(player, Segment(player, b, c), ref best);
            Choose(player, Segment(player, c, d), ref best);
            Choose(player, Segment(player, d, a), ref best);
            return best;
        }

        internal static Point Sector(Point player, Point center, Point direction, double inner, double outer, double degrees)
        {
            if (degrees >= 360) return Ring(player, center, inner, outer);
            inner = Math.Max(0, inner); outer = Math.Max(inner, outer);
            double half = Clamp(degrees, 0, 360) * Math.PI / 360;
            double heading = Math.Atan2(direction.Z, direction.X);
            var relative = player - center;
            double angle = Math.Atan2(relative.Z, relative.X) - heading;
            angle = Math.Atan2(Math.Sin(angle), Math.Cos(angle));
            double nearestAngle = heading + Clamp(angle, -half, half);
            var radial = new Point(Math.Cos(nearestAngle), Math.Sin(nearestAngle));
            var best = center + radial * outer;
            if (inner > 0) Choose(player, center + radial * inner, ref best);
            foreach (double edge in new[] { heading - half, heading + half })
            {
                var unit = new Point(Math.Cos(edge), Math.Sin(edge));
                Choose(player, Segment(player, center + unit * inner, center + unit * outer), ref best);
            }
            return best;
        }
    }
}
