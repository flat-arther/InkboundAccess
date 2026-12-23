using System;
using System.Linq;
using InkboundAccess.Exploration;
using Point = InkboundAccess.Exploration.ZoneBoundary.Point;

static class HazardExitChecks
{
    static int checks;
    static void Check(bool value, string message) { if (!value) throw new Exception(message); checks++; }
    static HazardShape Circle(double x, double z, double r) => new HazardShape { Center = new Point(x, z), Outer = r };
    static HazardShape Ring(double inner, double outer) => new HazardShape { Kind = HazardShape.ShapeKind.Ring, Inner = inner, Outer = outer };
    static HazardShape Strip(double x1, double z1, double x2, double z2, double width) => new HazardShape {
        Kind = HazardShape.ShapeKind.Rectangle, Center = new Point(x1, z1), End = new Point(x2, z2), Width = width };
    static bool All(Point p) => true;

    internal static void Run()
    {
        float due = 1;
        for (int i = 0; i < 50; ++i)
            due = HazardPointerTiming.Next(due + .016f, due, .2f, 1, false);
        Check(Math.Abs(due - 11) < .001f, "Frame delays do not accumulate across exit pulses");
        Check(Math.Abs(HazardPointerTiming.Next(2, 1, .2f, 1, false) - 2.2f) < .001f, "No catch-up burst after a stall");
        Check(HazardPointerTiming.Next(1, 1, .1f, .5f, false) >= 1.18f, "South pointer finishes at minimum period");
        Check(HazardPointerTiming.Next(1, .99f, .2f, .5f, true) >= 1.465f, "South warning retains its tail and gap");
        var field = new HazardField();
        var search = new HazardExitSearch();
        var origin = new Point(0, 0);
        // Fractional listener near a southern edge: no world-grid snap to southwest.
        var listener = new Point(133.411621, 140.401855);
        field.Shapes.Add(Strip(120, 145, 150, 145, 9.5));
        Check(field.TryClosestClear(listener, 15, All, out var closest), "Nearest mode finds nearby clear ground");
        Check(Math.Abs(closest.X - listener.X) < .001 && closest.Z < listener.Z,
            "Nearest mode points straight south at the true edge");
        Check(ZoneBoundary.Length(closest - listener) < .18 && !field.Contains(closest),
            "Nearest destination clears the inclusive footprint without a one-meter snap");
        Check(!field.TryClosestClear(listener, 15, p => false, out _), "Movement lock suppresses nearest pointer");
        Check(!field.TryClosestClear(listener, .1, All, out _), "Nearest mode respects search range");
        Check(field.TryClosestClear(listener, 15, p => p.Z >= 140.3, out closest) && closest.Z > listener.Z,
            "Unavailable southern exit selects eligible clear ground instead");
        field.Shapes.Clear(); field.Shapes.Add(Circle(0, 0, 2)); field.Shapes.Add(Circle(2, 0, 2));
        Check(field.TryClosestClear(new Point(1.8, 0), 15, All, out closest) && !field.Contains(closest),
            "Nearest exit is outside the union of overlapping hazards");
        // Stack depth: three hazards at the origin, one a two-shape footprint counted once.
        field.Clear();
        field.Shapes.Add(Circle(0, 0, 10)); field.Groups.Add(0);
        field.Shapes.Add(Circle(1, 0, 2)); field.Groups.Add(1);
        field.Shapes.Add(Circle(-1, 0, 2)); field.Groups.Add(1);
        field.Shapes.Add(Circle(0, 0, 1)); field.Groups.Add(2);
        Check(field.Count(new Point(0, 0)) == 3, "Overlapping footprint shapes count as one hazard");
        Check(field.TryClosest(new Point(0, 0), 15, p => field.Count(p) <= 2, All, out closest)
            && field.Count(closest) == 2 && ZoneBoundary.Length(closest) < 1.05,
            "One-fewer search leaves only the innermost hazard");
        Check(field.TryClosest(new Point(0, 0), 15, p => field.Count(p) == 0, All, out closest)
            && ZoneBoundary.Length(closest) > 10, "Clear search crosses every stacked hazard");
        Check(!field.TryClosest(new Point(0, 0), 15, p => field.Count(p) <= 2, p => ZoneBoundary.Length(p) < .5, out _),
            "Unreachable one-fewer point reports none");
        // Remote cursor: only points within 3 m of a character at (-12, 0) are allowed.
        Func<Point, bool> nearCharacter = p => ZoneBoundary.Length(p - new Point(-12, 0)) <= 3;
        Check(!field.TryClosest(new Point(0, 0), 15, p => field.Count(p) == 0, nearCharacter, out _),
            "A local search refuses an origin the character cannot reach");
        Check(field.TryClosest(new Point(0, 0), 15, p => field.Count(p) == 0, nearCharacter, out closest, remote: true)
            && nearCharacter(closest) && field.Count(closest) == 0 && ZoneBoundary.Length(closest) < 10.5,
            "Cursor search finds the nearest clear point the character can reach");
        field.Clear(); field.Shapes.Add(Ring(3, 6));
        Check(field.TryClosestClear(new Point(3.2, 0), 15, All, out closest) && closest.X < 3,
            "Nearest ring exit points into the clear inner hole");
        field.Shapes.Clear(); field.Shapes.Add(Circle(0, 0, 2)); field.Shapes.Add(Ring(2.005, 5));
        Check(field.TryClosestClear(new Point(1, 0), 15, All, out closest)
            && ZoneBoundary.Length(closest) > 2 && ZoneBoundary.Length(closest) < 2.005,
            "Analytic nearest search preserves narrow clear gaps");
        field.Shapes.Clear();
        field.Shapes.Add(Circle(0, 0, 2));
        search.Update(field, origin, 6, All);
        Check(search.Exits.Count == 1, "Connected clear ring is one island, not four exits");
        Check(!field.Contains(search.Exits[0].Destination), "Pointer ends beyond the entire hit footprint");
        Check(search.Exits[0].Distance >= 2, "Pointer distance includes crossing the marked ground");
        var entry = search.Exits[0].Entry;
        search.Update(field, new Point(.1, .1), 6, All);
        Check(search.Exits[0].Entry.Equals(entry), "Small listener movement preserves the entry");
        search.Update(field, origin, 6, p => false);
        Check(search.Exits.Count == 0, "Off-mesh or movement-locked listener has no exit pointer");

        // Point eligibility and movement limits still constrain the survey.
        bool Corridor(Point p) => Math.Abs(p.Z) < .01 && p.X >= 0;
        search.Update(field, origin, 6, Corridor);
        Check(search.Exits.Count == 1 && search.Exits[0].Destination.X == 3, "Reachable corridor exit");
        search.Update(field, origin, 6, p => Corridor(p) && p.X <= 2);
        Check(search.Exits.Count == 0, "Movement allowance excludes unreachable clear ground");
        search.Update(field, origin, 1, All);
        Check(search.Exits.Count == 0, "Search boundary does not pretend to be clear ground");
        field.Shapes.Add(Circle(3, 0, 2));
        search.Update(field, origin, 8, Corridor);
        Check(search.Exits.Count == 1 && search.Exits[0].Destination.X == 6, "Overlapping sources share a genuine exit");

        field.Shapes.Clear(); field.Shapes.Add(Strip(-20, 0, 20, 0, 2));
        search.Clear(); search.Update(field, origin, 6, All);
        Check(search.Exits.Count == 2, "Separate north and south clear areas receive separate pulses");
        var slots = search.Exits.Select(e => Math.Sign(e.Destination.Z)).ToArray();
        search.Update(field, new Point(.1, .1), 6, All);
        Check(search.Exits.Select(e => Math.Sign(e.Destination.Z)).SequenceEqual(slots), "Small cost changes do not reorder areas");

        // The clear-grid flood must not join across a hazard narrower than its sampling step.
        field.Shapes.Clear(); field.Shapes.Add(Circle(0, 0, .4));
        field.Shapes.Add(Strip(-20, .5, 20, .5, .1));
        search.Clear(); search.Update(field, origin, 6, All);
        Check(search.Exits.Count == 2, "Thin hazard strip separates sampled clear areas");
        Check(!field.ClearSegment(new Point(0, 0), new Point(0, 1)), "Clear connectivity uses analytic hazard crossings");

        // A bent walkable region still points directly at its clear-ground destination.
        field.Shapes.Clear(); field.Shapes.Add(Circle(0, 0, 3));
        bool Bent(Point p) => (Math.Abs(p.X) < .01 && p.Z >= 0 && p.Z <= 2)
            || (Math.Abs(p.Z - 2) < .01 && p.X >= 0 && p.X <= 5);
        search.Clear(); search.Update(field, origin, 8, Bent);
        Check(search.Exits.Count == 1, "Bent walkable region finds clear ground");
        Check(search.Exits[0].Destination.X > 0 && search.Exits[0].Destination.Z == 2,
            "Pointer targets clear ground beyond the corner directly");
        search.Update(field, origin, 8, p => Bent(p) && p.X <= 2);
        Check(search.Exits.Count == 0, "Changed point eligibility retires old destinations");

        field.Shapes.Clear(); field.Shapes.Add(Strip(-20, 0, 20, 0, 2));
        foreach (int x in new[] { -3, 0, 3 }) field.Shapes.Add(Strip(x, -20, x, 20, .2));
        search.Clear(); search.Update(field, origin, 8, All);
        Check(search.Exits.Count == 4, "At most four clear areas are sounded");
        Check(search.Exits.All(e => !field.Contains(e.Destination)), "Capped destinations remain outside all hazards");
        search.Clear(); Check(search.Exits.Count == 0, "Context reset removes all retained islands");

        field.Shapes.Clear(); field.Shapes.Add(Circle(4, 0, .01));
        Check(Math.Abs(field.EntryDistance(origin, new Point(1, 0), 10) - 3.99) < 1e-6, "Outside lane detects a thin hazard analytically");
        Check(field.EntryDistance(origin, new Point(0, 1), 10) == 10, "No approach hazard saturates at range");
        Console.WriteLine($"Hazard exit checks passed: {checks}");
    }
}
