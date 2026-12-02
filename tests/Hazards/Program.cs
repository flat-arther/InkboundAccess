using System;
using InkboundAccess.Exploration;
using Point = InkboundAccess.Exploration.ZoneBoundary.Point;

static class Program
{
    static int checks;
    static readonly Point East = new Point(1, 0), North = new Point(0, 1);
    static void Check(bool value, string message)
    { if (!value) throw new Exception(message); checks++; }
    static void Near(double expected, double actual, string message)
    { Check(Math.Abs(expected - actual) < 1e-6, message + $": expected {expected}, got {actual}"); }
    static HazardShape Circle(double x, double z, double radius) => new HazardShape
    { Center = new Point(x, z), Outer = radius };
    static HazardShape Ring(double inner, double outer) => new HazardShape
    { Kind = HazardShape.ShapeKind.Ring, Inner = inner, Outer = outer };
    static HazardShape Rect(Point start, Point end, double width) => new HazardShape
    { Kind = HazardShape.ShapeKind.Rectangle, Center = start, End = end, Width = width };

    static void Main()
    {
        HazardBedChecks.Run();
        HazardTransitionChecks.Run();
        CheckBandLayers();
        var field = new HazardField();
        var origin = new Point(0, 0);
        Check(!field.Contains(origin), "Empty battlefield is clear");
        Check(!field.TryNearest(origin, out _, out _), "Empty field has no pulse location");
        field.Shapes.Add(Circle(0, 0, 2));
        Check(field.Contains(origin), "Inside circle");
        Near(2, field.ExitDistance(origin, East, 20), "Single circle clearance");
        Near(1, field.ExitDistance(origin, North, 1), "Clearance saturates at range");
        field.Shapes.Add(Circle(3, 0, 2));
        Near(5, field.ExitDistance(origin, East, 20), "Overlap internal edge is not an exit");
        field.Shapes.Add(Circle(7, 0, 2));
        Near(9, field.ExitDistance(origin, East, 20), "Touching extension is not clear ground");
        field.Shapes.Add(Circle(12, 0, 2));
        Near(9, field.ExitDistance(origin, East, 20), "Disconnected next hazard preserves safe gap");
        field.Shapes.Reverse();
        Near(9, field.ExitDistance(origin, East, 20), "Union independent of source order");
        field.Shapes.Clear();
        field.Shapes.Add(Circle(0, 0, 2)); field.Shapes.Add(Circle(4.00001, 0, 2));
        Near(2, field.ExitDistance(origin, East, 20), "Narrow real gap is not skipped by marching");

        field.Shapes.Clear(); field.Shapes.Add(Ring(3, 6));
        Check(!field.Contains(origin), "Ring hole is clear");
        Check(field.Contains(new Point(4, 0)), "Ring band is dangerous");
        Near(1, field.ExitDistance(new Point(4, 0), new Point(-1, 0), 20), "Exit inward into ring hole");
        Near(2, field.ExitDistance(new Point(4, 0), East, 20), "Exit outward from ring");
        field.Shapes.Add(Circle(0, 0, 3));
        Near(10, field.ExitDistance(new Point(4, 0), new Point(-1, 0), 20), "Touching circle fills hole; no false exit");
        field.Shapes.Add(Circle(0, 0, 20));
        Near(8, field.ExitDistance(new Point(4, 0), East, 8), "No clear ground within range");

        field.Shapes.Clear(); field.Shapes.Add(Rect(new Point(-1, 0), new Point(3, 0), 2));
        Near(3, field.ExitDistance(origin, East, 20), "Rectangle end");
        Near(1, field.ExitDistance(origin, North, 20), "Rectangle side");
        Near(3, field.ExitDistance(new Point(0, 1), East, 20), "Travel along inclusive rectangle boundary");
        field.Shapes.Add(Circle(4, 0, 1));
        Near(5, field.ExitDistance(origin, East, 20), "Rectangle touching circle");
        field.Shapes.Clear(); field.Shapes.Add(Rect(new Point(-2, -2), new Point(2, 2), 2));
        Near(Math.Sqrt(2), field.ExitDistance(origin, East, 20), "Rotated strip side");

        field.Shapes.Clear();
        field.Shapes.Add(new HazardShape { Kind = HazardShape.ShapeKind.Sector,
            End = East, Inner = 1, Outer = 5, Width = 90 });
        Check(!field.Contains(origin), "Cone inner hole");
        Check(field.Contains(new Point(2, 0)), "Inside cone");
        Near(3, field.ExitDistance(new Point(2, 0), East, 20), "Cone outer arc");
        Near(2, field.ExitDistance(new Point(2, 0), North, 20), "Cone angular edge");
        Near(1, field.ExitDistance(new Point(2, 0), new Point(-1, 0), 20), "Cone inner arc");
        field.Shapes[0].Width = 360;
        Near(Math.Sqrt(25 - 4), field.ExitDistance(new Point(2, 0), North, 20), "Full-circle sector");

        field.Shapes.Clear(); field.Shapes.Add(Circle(5, 0, 2));
        Check(field.TryNearest(origin, out var edge, out var distance), "Outside pulse has boundary");
        Near(3, edge.X, "Pulse comes from edge, not center"); Near(3, distance, "Pulse distance is to edge");
        field.Shapes.Add(Circle(5, 1, 3));
        field.TryNearest(origin, out edge, out distance);
        Near(Math.Sqrt(26) - 3, distance, "Nearest union edge despite overlap");
        field.Shapes.Clear(); field.Shapes.Add(Ring(3, 6));
        field.TryNearest(origin, out edge, out distance); Near(3, distance, "Safe ring hole pulses toward inner edge");

        // A crowded field stays one union; duplicates and source removal cannot create internal exits.
        field.Shapes.Clear();
        for (int i = 0; i < 100; i++) field.Shapes.Add(Circle(i, 0, 2));
        Near(101, field.ExitDistance(origin, East, 120), "100 overlapping telegraphs");
        for (int i = 0; i < 4; i++)
        {
            var direction = new[] { East, North, new Point(-1, 0), new Point(0, -1) }[i];
            double exit = field.ExitDistance(origin, direction, 120);
            Check(!field.Contains(origin + direction * (exit + .001)), "Clearance endpoint is outside combined danger");
        }
        field.Shapes.Clear();
        Check(!field.Contains(origin), "Removing all sources clears membership");
        CheckFootprints();
        CheckApproachLanes();
        HazardExitChecks.Run();
        Console.WriteLine($"Hazard field checks passed: {checks}");
        SonarChecks.Run();
    }

    static void CheckBandLayers()
    {
        var field = new HazardField();
        var origin = new Point(1, 0);
        var footprint = Circle(1, 0, 5);
        var middle = Circle(0, 0, 4);
        var inner = Circle(0, 0, 2);
        middle.Clip = inner.Clip = footprint;
        middle.ExclusiveOuter = true;
        field.Shapes.AddRange(new[] { footprint, middle, inner });
        Check(field.Count(origin) == 3, "Inner band contributes all three layers");
        Check(field.Count(new Point(3, 0)) == 2, "Middle band contributes two layers");
        Check(field.Count(new Point(4, 0)) == 1, "Custom boundary belongs to the outer band");
        Check(field.Count(new Point(5, 0)) == 1, "Outer band contributes one layer");
        Check(field.Count(new Point(-4.1, 0)) == 0, "Offset bands do not extend the attack footprint");
        Check(field.TryClosest(origin, 15, p => field.Count(p) <= 2, p => true, out var step),
            "One-fewer guidance finds the internal boundary");
        Near(2.02, step.X, "One-fewer guidance steps into the next band");
        Check(field.TryClosestClear(origin, 15, p => true, out var clear)
            && field.Count(clear) == 0 && ZoneBoundary.Length(clear - origin) > 5,
            "Clear-ground guidance still leaves the whole circle");
        var overlap = Circle(4, 0, 2.5);
        field.Shapes.Add(overlap);
        Check(field.TryClosest(origin, 15, p => field.Count(p) <= 2, p => p.X < 3, out step)
            && field.Count(step) == 2 && !overlap.Contains(step) && ZoneBoundary.Length(step - origin) > 1.02,
            "One-fewer guidance accounts for overlap and reachability");
    }

    static void CheckApproachLanes()
    {
        var field = new HazardField();
        var directions = new[] { North, new Point(0, -1), East, new Point(-1, 0) };
        double Approach(Point origin, Point direction) => field.ApproachDistance(origin, direction, 10,
            p => true, (a, b) => true);

        // Rotate the flat-edge reproduction through every cardinal direction.
        foreach (var away in directions)
        {
            var side = new Point(-away.Z, away.X);
            field.Shapes.Clear();
            field.Shapes.Add(Rect(side * -5, side * 5, 2));
            var origin = away * 1.01;
            Check(!field.Contains(origin), "Flat-edge listener is outside danger");
            Near(10, Approach(origin, away), "No warning away from a flat edge");
            Near(10, Approach(origin, side), "No false warning along a flat edge");
            Near(10, Approach(origin, side * -1), "No false warning along the reverse edge");
            Near(.01, Approach(origin, away * -1), "Warning toward the nearby flat edge remains");
        }

        field.Shapes.Clear(); field.Shapes.Add(Circle(0, 0, 2));
        var corner = new Point(1.42, 1.42);
        Check(!field.Contains(corner), "Curved-edge listener is outside danger");
        Near(10, Approach(corner, North), "No false north warning away from curved edge");
        Near(10, Approach(corner, East), "No false east warning away from curved edge");
        Check(Approach(corner, new Point(0, -1)) < .02, "Nearby curved edge warns south");
        Check(Approach(corner, new Point(-1, 0)) < .02, "Nearby curved edge warns west");

        field.Shapes.Clear();
        foreach (var direction in directions)
            field.Shapes.Add(Circle(direction.X * 3, direction.Z * 3, 1));
        foreach (var direction in directions)
            Near(2, Approach(new Point(0, 0), direction), "Genuine surrounding hazards retain all four warnings");
        Near(10, field.ApproachDistance(new Point(0, 0), North, 10, p => false, (a, b) => true),
            "Off-mesh lanes remain excluded");
        Near(10, field.ApproachDistance(new Point(0, 0), North, 10, p => true, (a, b) => false),
            "Blocked approach lanes remain excluded");
    }

    static void CheckFootprints()
    {
        var field = new HazardField();
        var origin = new Point(0, 0);
        HazardFootprint.Add(Circle(0, 0, 2), .5, field.Shapes);
        Check(field.Contains(new Point(2.25, 0)), "Pool still hits beyond drawn edge");
        Check(!field.Contains(new Point(2.51, 0)), "Pool clears after full player radius");
        Near(2.5, field.ExitDistance(origin, East, 20), "Pool audio exit includes radius");
        field.TryNearest(new Point(4, 0), out _, out var distance);
        Near(1.5, distance, "Pool pulse approaches effective hit boundary");
        field.Shapes.Clear();
        HazardFootprint.Add(Ring(3, 6), .5, field.Shapes);
        Check(!field.Contains(new Point(2.75, 0)), "Blight hole does not shrink with player radius");
        Check(!field.Contains(new Point(6.25, 0)), "Blight outer edge does not expand");
        Near(2, field.ExitDistance(new Point(4, 0), East, 20), "Blight preserves native center rule");
        field.Shapes.Clear();
        HazardFootprint.Add(Rect(new Point(0, 0), new Point(3, 0), 2), .5, field.Shapes);
        Check(field.Contains(new Point(1, 1.49)), "Line side overlap");
        Check(field.Contains(new Point(3.3, 1.3)), "Line rounded corner overlap");
        Check(!field.Contains(new Point(3.4, 1.4)), "Expanded bounding box corner is not a hit");
        Near(3.5, field.ExitDistance(origin, East, 20), "Line end includes player radius");
        Near(1.5, field.ExitDistance(origin, North, 20), "Line side includes player radius");
        field.Shapes.Clear();
        HazardFootprint.Add(Circle(0, 0, 2), .5, field.Shapes);
        HazardFootprint.Add(Circle(4.5, 0, 2), .5, field.Shapes);
        Near(7, field.ExitDistance(origin, East, 20), "Body overlap closes drawn gap");
        field.Shapes.Clear();
        HazardFootprint.Add(Circle(0, 0, 2), .5, field.Shapes);
        HazardFootprint.Add(Circle(5.00001, 0, 2), .5, field.Shapes);
        Near(2.5, field.ExitDistance(origin, East, 20), "Body-sized real gap stays clear");
        field.Shapes.Clear();
        var cone = new HazardShape { Kind = HazardShape.ShapeKind.Sector, End = East,
            Inner = 1, Outer = 5, Width = 90 };
        HazardFootprint.Add(cone, .5, field.Shapes);
        Check(field.Contains(new Point(5.25, 0)), "Cone outer range includes player radius");
        Check(!field.Contains(new Point(1.25, 0)), "Cone native inner exclusion shifts outward");
        Check(field.Contains(new Point(2, 2.25)), "Cone side segment overlap");
        Near(3.5, field.ExitDistance(new Point(2, 0), East, 20), "Cone radial exit");
        field.Shapes.Clear(); cone.Width = 360;
        HazardFootprint.Add(cone, .5, field.Shapes);
        Check(!field.Contains(new Point(1.25, 0)), "Aura preserves native inner exclusion");
        Check(field.Contains(new Point(5.25, 0)), "Aura outer range includes radius");
        field.Shapes.Clear();
        HazardFootprint.Add(cone, .5, field.Shapes, 3, 8);
        Near(1.5, field.ExitDistance(new Point(2, 0), East, 20), "Dynamic cone uses native body range");
    }
}
