using System;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using FixedPointy;
using ShinyShoe.Ares;
using InkboundAccess.Exploration;
using Point = InkboundAccess.Exploration.ZoneBoundary.Point;

internal static class NativeFootprintChecks
{
    delegate bool ConeTest(Fix halfWidth, FixVec2 direction, FixVec2 origin, Fix min, Fix max,
        FixVec2 position, Fix radius, FixVec2 offset);
    delegate bool RectangleTest(FixVec2 position, Fix radius, FixVec2 start, FixVec2 end, Fix width, out Fix overlap);
    static int checks, nearBoundary;
    public static void Main(string[] args)
    {
        AppDomain.CurrentDomain.AssemblyResolve += (sender, e) =>
        {
            string path = Path.Combine(args[0], new AssemblyName(e.Name).Name + ".dll");
            return File.Exists(path) ? Assembly.LoadFrom(path) : null;
        };
        Run();
    }

    static Fix F(double x) => Fix.Ratio((int)Math.Round(x * 10000), 10000);
    static FixVec2 V(Point p) => new FixVec2(F(p.X), F(p.Z));

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Run()
    {
        var selector = typeof(Fix).Assembly.GetType("ShinyShoe.Ares.TargetSelector", true);
        var coneTest = (ConeTest)selector.GetMethod("DoesConeOverlapCircle", BindingFlags.Static | BindingFlags.Public)
            .CreateDelegate(typeof(ConeTest));
        var rectangleTest = (RectangleTest)selector.GetMethod("DoesRectangleIntersectCircleInclusive", BindingFlags.Static | BindingFlags.Public)
            .CreateDelegate(typeof(RectangleTest));
        foreach (double radius in new[] { 0, .25, .5, 1.0 })
        foreach (double inner in new[] { 0, 1.0 })
        foreach (double width in new[] { 30, 90, 270, 360.0 })
        {
            var direction = new Point(.6, .8);
            var cone = new HazardShape { Kind = HazardShape.ShapeKind.Sector,
                End = direction, Inner = inner, Outer = 5, Width = width };
            var field = new HazardField();
            HazardFootprint.Add(cone, radius, field.Shapes);
            Survey(field, p => coneTest(F(width / 2), V(direction),
                FixVec2.Zero, F(inner), F(5), V(p), F(radius), V(p)), "cone");
        }
        foreach (double radius in new[] { 0, .25, .5, 1.0 })
        {
            var start = new Point(-1.2, -1.6);
            var end = new Point(1.8, 2.4);
            var rectangle = new HazardShape { Kind = HazardShape.ShapeKind.Rectangle,
                Center = start, End = end, Width = 2 };
            var field = new HazardField();
            HazardFootprint.Add(rectangle, radius, field.Shapes);
            Survey(field, p => rectangleTest(V(p), F(radius),
                V(start), V(end), F(2), out _), "rectangle");
        }
        Console.WriteLine($"PASS: {checks} native cone/rectangle comparisons; {nearBoundary} samples within 0.01m of a fixed-point boundary excluded.");
    }

    static void Survey(HazardField field, Func<Point, bool> native, string kind)
    {
        for (int x = -35; x <= 35; x++)
        for (int z = -35; z <= 35; z++)
        {
            var p = new Point(x * .193 + .037, z * .197 + .043);
            if (field.Contains(p) != native(p))
            {
                // Fixed-point trig and rounding differ from double geometry right at edges.
                bool boundary = false;
                foreach (var d in new[] { new Point(.01, 0), new Point(-.01, 0), new Point(0, .01), new Point(0, -.01) })
                    boundary |= field.Contains(p + d) != field.Contains(p) || native(p + d) != native(p);
                if (!boundary) throw new Exception($"{kind} mismatch at {p.X}, {p.Z}");
                nearBoundary++;
            }
            else checks++;
        }
    }
}
