using System;
using System.Collections.Generic;
using Point = InkboundAccess.Exploration.ZoneBoundary.Point;

namespace InkboundAccess.Exploration
{
    // Engine-free geometry shared by scanner boundaries and the combined hazard sound field.
    internal sealed class HazardShape
    {
        internal enum ShapeKind { Circle, Ring, Rectangle, Sector }
        internal ShapeKind Kind;
        internal Point Center, End;
        internal double Inner, Outer, Width;
        internal HazardShape Clip;
        internal bool ExclusiveOuter;

        internal bool Contains(Point p)
        {
            if (Clip != null && !Clip.Contains(p)) return false;
            switch (Kind)
            {
                case ShapeKind.Circle: return ExclusiveOuter ? ZoneBoundary.Length(p - Center) < Outer
                    : ZoneBoundary.InCircle(p, Center, Outer);
                case ShapeKind.Ring: return ZoneBoundary.InRing(p, Center, Inner, Outer);
                case ShapeKind.Rectangle: return ZoneBoundary.InRectangle(p, Center, End, Width);
                default: return ZoneBoundary.InSector(p, Center, End, Inner, Outer, Width);
            }
        }

        internal Point Nearest(Point p)
        {
            switch (Kind)
            {
                case ShapeKind.Circle: return ZoneBoundary.Circle(p, Center, Outer);
                case ShapeKind.Ring: return ZoneBoundary.Ring(p, Center, Inner, Outer);
                case ShapeKind.Rectangle: return ZoneBoundary.Rectangle(p, Center, End, Width);
                default: return ZoneBoundary.Sector(p, Center, End, Inner, Outer, Width);
            }
        }

        private static double Cross(Point a, Point b) => a.X * b.Z - a.Z * b.X;
        private static double Dot(Point a, Point b) => a.X * b.X + a.Z * b.Z;

        // Add all possible boundary crossings; interval midpoint containment rejects the extra
        // full-circle cuts outside a sector. No marching step that could skip a thin safe gap.
        internal void Cuts(Point p, Point direction, double range, List<double> cuts)
        {
            if (Kind == ShapeKind.Rectangle)
            {
                var delta = End - Center;
                double length = ZoneBoundary.Length(delta);
                var forward = length > 1e-10 ? delta * (1 / length) : new Point(0, 1);
                var side = new Point(-forward.Z, forward.X) * (Width / 2);
                SegmentCuts(p, direction, Center + side, End + side, range, cuts);
                SegmentCuts(p, direction, End + side, End - side, range, cuts);
                SegmentCuts(p, direction, End - side, Center - side, range, cuts);
                SegmentCuts(p, direction, Center - side, Center + side, range, cuts);
                return;
            }
            CircleCuts(p, direction, Outer, range, cuts);
            if (Kind != ShapeKind.Circle && Inner > 0) CircleCuts(p, direction, Inner, range, cuts);
            if (Kind != ShapeKind.Sector || Width >= 360) return;
            double heading = Math.Atan2(End.Z, End.X), half = Width * Math.PI / 360;
            for (int i = -1; i <= 1; i += 2)
            {
                var radial = new Point(Math.Cos(heading + i * half), Math.Sin(heading + i * half));
                SegmentCuts(p, direction, Center + radial * Inner, Center + radial * Outer, range, cuts);
            }
        }

        private void CircleCuts(Point p, Point d, double radius, double range, List<double> cuts)
        {
            var relative = p - Center;
            double b = Dot(relative, d), discriminant = b * b - Dot(relative, relative) + radius * radius;
            if (discriminant < 0) return;
            double root = Math.Sqrt(discriminant);
            Add(-b - root, range, cuts); Add(-b + root, range, cuts);
        }

        private static void SegmentCuts(Point p, Point d, Point a, Point b, double range, List<double> cuts)
        {
            var edge = b - a;
            double denominator = Cross(d, edge);
            if (Math.Abs(denominator) < 1e-10)
            {
                // Collinear rays may run along a rectangle/sector boundary.
                if (Math.Abs(Cross(a - p, d)) < 1e-8)
                { Add(Dot(a - p, d), range, cuts); Add(Dot(b - p, d), range, cuts); }
                return;
            }
            double t = Cross(a - p, edge) / denominator, u = Cross(a - p, d) / denominator;
            if (u >= -1e-8 && u <= 1 + 1e-8) Add(t, range, cuts);
        }

        private static void Add(double distance, double range, List<double> cuts)
        { if (distance > 0 && distance < range) cuts.Add(distance); }
    }

    internal sealed class HazardField
    {
        internal readonly List<HazardShape> Shapes = new List<HazardShape>();
        // Hazard index per shape; one hazard's expanded footprint may contain several shapes.
        // Shapes without an entry count as separate hazards.
        internal readonly List<int> Groups = new List<int>();
        private readonly List<double> _cuts = new List<double>();
        private readonly HashSet<int> _counted = new HashSet<int>();

        internal void Clear() { Shapes.Clear(); Groups.Clear(); }

        // Distinct hazards covering a point: the depth of the overlap stack.
        internal int Count(Point p)
        {
            _counted.Clear();
            for (int i = 0; i < Shapes.Count; i++)
                if (Shapes[i].Contains(p)) _counted.Add(i < Groups.Count ? Groups[i] : -1 - i);
            return _counted.Count;
        }
        internal bool Contains(Point p)
        {
            foreach (var shape in Shapes) if (shape.Contains(p)) return true;
            return false;
        }

        internal bool ClearSegment(Point start, Point end)
        {
            if (Contains(start) || Contains(end)) return false;
            double length = ZoneBoundary.Length(end - start);
            return length < 1e-8 || EntryDistance(start, (end - start) * (1 / length), length) >= length;
        }

        // Three parallel outside-warning lanes, with native navigation supplied by the caller.
        internal double ApproachDistance(Point origin, Point direction, double range,
            Func<Point, bool> onMesh, Func<Point, Point, bool> link)
        {
            double best = range;
            var side = new Point(-direction.Z, direction.X);
            for (int lane = -1; lane <= 1; lane++)
            {
                var start = origin + side * (lane * .5);
                // A lateral offset can already be inside danger while the listener is clear.
                // It has no entry ahead and must not report zero distance in every direction.
                if (Contains(start) || !onMesh(start) || !link(origin, start)) continue;
                double distance = EntryDistance(start, direction, best);
                if (distance >= best) continue;
                var end = start + direction * distance;
                if (onMesh(end) && link(start, end)) best = distance;
            }
            return best;
        }

        // Analytic approach distance; thin hazards must not disappear between samples.
        internal double EntryDistance(Point p, Point direction, double range)
        {
            _cuts.Clear(); _cuts.Add(0); _cuts.Add(range);
            foreach (var shape in Shapes) shape.Cuts(p, direction, range, _cuts);
            _cuts.Sort();
            for (int i = 0; i + 1 < _cuts.Count; i++)
            {
                double start = _cuts[i], end = _cuts[i + 1];
                if (end - start > 1e-7 && Contains(p + direction * ((start + end) / 2))) return start;
            }
            return range;
        }

        // First interval of genuinely clear ground along a ray through the union. Touching and
        // overlapping zones have no internal exit, including chains of different shape types.
        internal double ExitDistance(Point p, Point direction, double range)
        {
            _cuts.Clear(); _cuts.Add(0); _cuts.Add(range);
            foreach (var shape in Shapes) shape.Cuts(p, direction, range, _cuts);
            _cuts.Sort();
            for (int i = 0; i + 1 < _cuts.Count; i++)
            {
                double start = _cuts[i], end = _cuts[i + 1];
                if (end - start > 1e-7 && !Contains(p + direction * ((start + end) / 2))) return start;
            }
            return range;
        }

        // Survey bearings rather than world-grid vertices so a nearby exit keeps its true
        // bearing. Analytic cuts preserve narrow clear intervals and overlapping footprints.
        internal bool TryClosestClear(Point origin, double range, Func<Point, bool> allowed, out Point nearest)
            => TryClosest(origin, range, p => !Contains(p), allowed, out nearest);

        // Nearest point satisfying a goal that only changes across shape boundaries. A remote
        // origin (the inspection cursor) need not be allowed itself; it walks each goal interval
        // for the first allowed point, since reachability can begin inside an interval.
        internal bool TryClosest(Point origin, double range, Func<Point, bool> goal, Func<Point, bool> allowed, out Point nearest,
            bool remote = false)
        {
            var best = default(Point);
            double distance = double.PositiveInfinity, angle = 0;
            if (goal(origin) || (!remote && !allowed(origin))) { nearest = best; return false; }
            void Consider(double bearing)
            {
                var direction = new Point(Math.Cos(bearing), Math.Sin(bearing));
                double limit = range;
                _cuts.Clear(); _cuts.Add(0); _cuts.Add(limit);
                foreach (var shape in Shapes) shape.Cuts(origin, direction, limit, _cuts);
                _cuts.Sort();
                for (int i = 0; i + 1 < _cuts.Count; i++)
                {
                    double start = _cuts[i], end = _cuts[i + 1];
                    if (end - start <= 1e-7 || !goal(origin + direction * ((start + end) / 2))) continue;
                    // Step beyond the inclusive boundary, without skipping a narrow safe gap.
                    double d = start + Math.Min(.02, (end - start) / 2);
                    var candidate = origin + direction * d;
                    if (d >= distance || !goal(candidate)) continue;
                    if (!allowed(candidate))
                    {
                        if (!remote) continue;
                        do { d += .25; candidate = origin + direction * d; }
                        while (d < end && d < distance && !allowed(candidate));
                        if (d >= end || d >= distance) continue;
                    }
                    best = candidate; distance = d; angle = bearing;
                    break;
                }
            }
            foreach (var shape in Shapes)
            {
                var delta = shape.Nearest(origin) - origin;
                if (ZoneBoundary.Length(delta) > 1e-8) Consider(Math.Atan2(delta.Z, delta.X));
            }
            const int bearings = 128;
            double step = 2 * Math.PI / bearings;
            for (int i = 0; i < bearings; i++) Consider(i * step);
            for (int i = 0; i < 8 && !double.IsPositiveInfinity(distance); i++)
            {
                step /= 2;
                double center = angle;
                Consider(center - step); Consider(center + step);
            }
            nearest = best;
            return !double.IsPositiveInfinity(distance);
        }

        // Called only on clear ground: the nearest constituent edge is also the nearest union edge.
        internal bool TryNearest(Point p, out Point nearest, out double distance)
        {
            nearest = default; distance = double.PositiveInfinity;
            foreach (var shape in Shapes)
            {
                var edge = shape.Nearest(p);
                double d = ZoneBoundary.Length(edge - p);
                if (d < distance) { nearest = edge; distance = d; }
            }
            return Shapes.Count != 0;
        }
    }
}
