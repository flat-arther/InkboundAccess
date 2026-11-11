using System;
using System.Linq;
using InkboundAccess.Exploration;
using Point = InkboundAccess.Exploration.ZoneBoundary.Point;

static class HazardExitChecks
{
    static int checks;
    static void Check(bool value, string message) { if (!value) throw new Exception(message); checks++; }
    static HazardShape Circle(double x, double z, double r) => new HazardShape { Center = new Point(x, z), Outer = r };
    static HazardShape Strip(double x1, double z1, double x2, double z2, double width) => new HazardShape {
        Kind = HazardShape.ShapeKind.Rectangle, Center = new Point(x1, z1), End = new Point(x2, z2), Width = width };
    static bool All(Point p) => true;
    static bool Links(Point a, Point b) => true;

    internal static void Run()
    {
        var field = new HazardField();
        var search = new HazardExitSearch();
        var origin = new Point(0, 0);
        field.Shapes.Add(Circle(0, 0, 2));
        search.Update(field, origin, 6, All, Links);
        Check(search.Exits.Count == 1, "Connected clear ring is one island, not four exits");
        Check(!field.Contains(search.Exits[0].Destination), "Pointer ends beyond the entire hit footprint");
        Check(search.Exits[0].Distance >= 2, "Pointer distance includes crossing the marked ground");
        var entry = search.Exits[0].Entry;
        search.Update(field, new Point(.1, .1), 6, All, Links);
        Check(search.Exits[0].Entry.Equals(entry), "Small listener movement preserves the entry");
        search.Update(field, origin, 6, p => false, Links);
        Check(search.Exits.Count == 0, "Off-mesh or movement-locked listener has no exit pointer");

        // A straight corridor has one exit; a wall or insufficient movement removes it.
        bool Corridor(Point p) => Math.Abs(p.Z) < .01 && p.X >= 0;
        search.Update(field, origin, 6, Corridor, Links);
        Check(search.Exits.Count == 1 && search.Exits[0].Destination.X == 3, "Reachable corridor exit");
        search.Update(field, origin, 6, p => Corridor(p) && p.X <= 2, Links);
        Check(search.Exits.Count == 0, "Movement allowance excludes unreachable clear ground");
        search.Update(field, origin, 6, Corridor, (a, b) => !(a.X < 1.5 && b.X > 1.5));
        Check(search.Exits.Count == 0, "Blocked graph link cannot produce an escape through a wall");
        search.Update(field, origin, 1, All, Links);
        Check(search.Exits.Count == 0, "Search boundary does not pretend to be clear ground");
        field.Shapes.Add(Circle(3, 0, 2));
        search.Update(field, origin, 8, Corridor, Links);
        Check(search.Exits.Count == 1 && search.Exits[0].Destination.X == 6, "Overlapping sources share a genuine exit");

        field.Shapes.Clear(); field.Shapes.Add(Strip(-20, 0, 20, 0, 2));
        search.Clear(); search.Update(field, origin, 6, All, Links);
        Check(search.Exits.Count == 2, "Separate north and south clear areas receive separate pulses");
        var slots = search.Exits.Select(e => Math.Sign(e.Destination.Z)).ToArray();
        search.Update(field, new Point(.1, .1), 6, All, Links);
        Check(search.Exits.Select(e => Math.Sign(e.Destination.Z)).SequenceEqual(slots), "Small cost changes do not reorder areas");

        // The clear-grid flood must not join across a hazard narrower than its sampling step.
        field.Shapes.Clear(); field.Shapes.Add(Circle(0, 0, .4));
        field.Shapes.Add(Strip(-20, .5, 20, .5, .1));
        search.Clear(); search.Update(field, origin, 6, All, Links);
        Check(search.Exits.Count == 2, "Thin hazard strip separates sampled clear areas");
        Check(!field.ClearSegment(new Point(0, 0), new Point(0, 1)), "Clear connectivity uses analytic hazard crossings");

        // A bent corridor forces the pointer to indicate the first corner, not its destination.
        field.Shapes.Clear(); field.Shapes.Add(Circle(0, 0, 3));
        bool Bent(Point p) => (Math.Abs(p.X) < .01 && p.Z >= 0 && p.Z <= 2)
            || (Math.Abs(p.Z - 2) < .01 && p.X >= 0 && p.X <= 5);
        bool AlongCorridor(Point a, Point b) => (Math.Abs(a.X) < .01 && Math.Abs(b.X) < .01)
            || (Math.Abs(a.Z - 2) < .01 && Math.Abs(b.Z - 2) < .01);
        search.Clear(); search.Update(field, origin, 8, Bent, AlongCorridor);
        Check(search.Exits.Count == 1, "Bent route finds an exit");
        Check(search.Exits[0].Waypoint.X == 0 && search.Exits[0].Waypoint.Z == 2, "Pointer indicates route corner");
        Check(search.Exits[0].Destination.X > 0, "Destination lies beyond the corner");
        search.Update(field, origin, 8, Bent, (a, b) => false);
        Check(search.Exits.Count == 0, "Changed collision links retire old destinations");

        field.Shapes.Clear(); field.Shapes.Add(Strip(-20, 0, 20, 0, 2));
        foreach (int x in new[] { -3, 0, 3 }) field.Shapes.Add(Strip(x, -20, x, 20, .2));
        search.Clear(); search.Update(field, origin, 8, All, Links);
        Check(search.Exits.Count == 4, "At most four clear areas are sounded");
        Check(search.Exits.All(e => !field.Contains(e.Destination)), "Capped destinations remain outside all hazards");
        search.Clear(); Check(search.Exits.Count == 0, "Context reset removes all retained islands");

        field.Shapes.Clear(); field.Shapes.Add(Circle(4, 0, .01));
        Check(Math.Abs(field.EntryDistance(origin, new Point(1, 0), 10) - 3.99) < 1e-6, "Outside lane detects a thin hazard analytically");
        Check(field.EntryDistance(origin, new Point(0, 1), 10) == 10, "No approach hazard saturates at range");
        Console.WriteLine($"Hazard exit checks passed: {checks}");
    }
}
