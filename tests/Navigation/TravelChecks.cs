using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using FixedPointy;
using ShinyShoe.Ares;
using ShinyShoe.Ares.Navigation;
using Volatile;

static partial class TravelChecks
{
    const BindingFlags Members = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
    static int checks;
    static Fix F(double x) => Fix.Ratio((int)Math.Round(x * 10000), 10000);
    static FixVec2 V(double x, double y) => new FixVec2(F(x), F(y));
    static void Check(bool ok, string label) { if (!ok) throw new Exception(label); checks++; }

    // Two independently selected mesh regions, with a narrow walkable passage between rooms.
    // No single native path request can connect them. Physics still uses real game shapes.
    sealed class Navigation : WorldStateNavigation.IReadonly
    {
        public bool Passage;
        public bool GetClosestPointOnNavMesh(FixVec2 p, Fix extent, out FixVec2 result)
        {
            result = p;
            return Math.Abs(p.X.ToFloat()) <= 10 && Math.Abs(p.Y.ToFloat()) <= 10
                && (!Passage || Math.Abs(p.X.ToFloat()) >= 1 || Math.Abs(p.Y.ToFloat()) <= .3);
        }
        public bool GetClosestPointOnNavMesh(EntityHandle m, FixVec2 p, Fix extent, out FixVec2 result) => GetClosestPointOnNavMesh(p, extent, out result);
        public bool TryGetNavMeshInstanceWithPointInBounds(FixVec2 p, out EntityHandle m) { m = new EntityHandle(p.X < 0 ? 2 : 3); return true; }
        public bool GetRandomPointOnNavMesh(RNG rng, out FixVec2 p) { p = default; return false; }
        public bool GetRandomPointOnNavMesh(EntityHandle m, out FixVec2 p) { p = default; return false; }
        public bool TryFindPath(FixVec2 a, FixVec2 b, List<FixVec2> points) { points.Clear(); return false; }
        public bool TryFindPath(EntityHandle m, FixVec2 a, FixVec2 b, List<FixVec2> points) => TryFindPath(a, b, points);
        public bool TryFindPath(EntityHandle m, NavQuerySettings s, FixVec2 a, FixVec2 b, List<FixVec2> points) => TryFindPath(a, b, points);
        public bool Raycast(FixVec2 a, FixVec2 b, ref RaycastResult hit)
        {
            for (int i = 0; i <= 100; i++)
                if (!GetClosestPointOnNavMesh(a + (b - a) * Fix.Ratio(i, 100), Fix.Zero, out var unused))
                { hit.Hit = true; return true; }
            hit.Hit = false; return false;
        }
        public bool Raycast(EntityHandle m, FixVec2 a, FixVec2 b, ref RaycastResult hit) => Raycast(a, b, ref hit);
        public bool Raycast(EntityHandle m, NavQuerySettings s, FixVec2 a, FixVec2 b, ref RaycastResult hit) => Raycast(a, b, ref hit);
    }

    public static void Main(string[] args)
    {
        AppDomain.CurrentDomain.AssemblyResolve += (sender, e) => {
            string file = new AssemblyName(e.Name).Name + ".dll";
            foreach (string dir in new[] { "Inkbound_Data/Managed", "BepInEx/plugins/InkboundAccess", "BepInEx/core" }) {
                string path = Path.Combine(args[0], dir, file);
                if (File.Exists(path)) return Assembly.LoadFrom(path);
            }
            return null;
        };
        try { Run(args[0]); } catch (Exception e) { Console.Error.WriteLine(e); Environment.ExitCode = 1; }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Run(string gameDir)
    {
        var mod = Assembly.Load("InkboundAccess");
        var type = mod.GetType("InkboundAccess.Exploration.TravelNavigation", true);
        var searchType = mod.GetType("InkboundAccess.Exploration.TravelSearch", true);
        var world = new WorldState();
        var player = new EntityHandle(1);
        world.GetWorldBoardDB().RegisterEntity(player);
        var physics = (VoltWorld)typeof(WorldStatePhysics).GetField("physicsSystemImpl", Members).GetValue(world.GetPhysicsRo());
        var body = physics.CreateDynamicBody(V(-4, 0), Fix.Zero, player,
            physics.CreateCircleWorldSpace(V(-4, 0), F(.5), Fix.One, Fix.Zero, Fix.Zero));
        body.collisionFilterFlags = CollisionFilterFlags.Player | CollisionFilterFlags.InCombat;
        var nav = new Navigation();
        var scope = Activator.CreateInstance(type, Members, null, new object[] { world, player, nav }, null);
        var free = (Func<FixVec2, bool>)type.GetMethod("Free", Members).CreateDelegate(typeof(Func<FixVec2, bool>), scope);
        var link = (Func<FixVec2, FixVec2, bool>)type.GetMethod("Link", Members).CreateDelegate(typeof(Func<FixVec2, FixVec2, bool>), scope);
        var cursorClip = mod.GetType("InkboundAccess.Exploration.CursorNavigation", true)
            .GetMethod("Clip", BindingFlags.Static | BindingFlags.NonPublic);
        FixVec2 Clip(FixVec2 a, FixVec2 b) => (FixVec2)cursorClip.Invoke(null, new object[] { scope, a, b });
        Check(Clip(V(-4, 0), V(4, 0)) == V(4, 0), "Cursor reaches an unobstructed destination");
        var edge = Clip(V(9, 0), V(12, 0));
        Check(edge.X <= F(10) && edge.X > F(9.99), "Cursor stops at the floor edge");
        nav.Passage = true;
        var wall = Clip(V(-4, 2), V(4, 2));
        Check(wall.X <= F(-1) && wall.X > F(-1.01), "Cursor cannot jump across a wall to valid floor");
        Check(Clip(wall, V(-4, 2)) == V(-4, 2), "Cursor can immediately reverse away from a wall");
        Check(Clip(V(-4, 0), V(4, 0)) == V(4, 0), "Cursor passes through a clear doorway");
        nav.Passage = false;

        List<FixVec2> Search(FixVec2 start, List<FixVec2> goals, Func<FixVec2, bool> canStand, Func<FixVec2, FixVec2, bool> canLink)
        {
            var search = Activator.CreateInstance(searchType, Members, null, new object[] { start, goals }, null);
            var advance = searchType.GetMethod("Advance", Members);
            advance.Invoke(search, new object[] { canStand, canLink, 1 });
            Check(!(bool)searchType.GetProperty("Done", Members).GetValue(search), "Search yields after its per-frame work budget");
            int ticks = 0;
            while (!(bool)searchType.GetProperty("Done", Members).GetValue(search) && ++ticks < 1000)
                advance.Invoke(search, new object[] { canStand, canLink, 64 });
            Check(ticks < 1000, "Search completes within its total bound");
            return (List<FixVec2>)searchType.GetField("Result", Members).GetValue(search);
        }

        Check(link(V(-4, 0), V(4, 0)), "A clear corridor crosses mesh identities without a single-mesh path");
        nav.Passage = true;
        Check(!link(V(-4, 2), V(4, 2)), "A wall between rooms blocks a shortcut");
        var route = Search(V(-4, 2), new List<FixVec2> { V(4, 2) }, free, link);
        Check(route.Count > 2 && route[0] == V(-4, 2) && route[route.Count - 1] == V(4, 2), "Route crosses the narrow passage and reaches the exact destination");
        bool valid = true;
        for (int i = 1; i < route.Count; i++) valid &= free(route[i]) && link(route[i - 1], route[i]);
        Check(valid, "All passage route segments have native navigation and full collider clearance");

        nav.Passage = false;
        var obstacle = physics.CreateStaticBody(V(0, .8), Fix.Zero, new EntityHandle(4),
            physics.CreateCircleWorldSpace(V(0, .8), F(.5), Fix.One, Fix.Zero, Fix.Zero));
        Check(!link(V(-4, 0), V(4, 0)), "Character width blocks a center-line-clear horizontal shortcut");
        Check(!link(V(0, -4), V(0, 4)), "Cardinal vertical sweep detects collisions");
        Check(!free(V(0, .8)), "A destination inside an obstacle is rejected");
        Check(Clip(V(-4, 0), V(4, 0)) == V(4, 0), "Cursor inspection does not collide with object bodies");
        Check(link(V(-1, .8), V(-2, .8)), "Travel can move away from an existing wall contact");
        Check(!link(V(-1, .8), V(2, .8)), "A wall contact cannot permit crossing through the obstacle");
        route = Search(V(-4, 0), new List<FixVec2> { V(4, 0) }, free, link);
        valid = route.Count > 2;
        for (int i = 1; i < route.Count; i++) valid &= free(route[i]) && link(route[i - 1], route[i]);
        Check(valid, "Fallback detours around a collider instead of following an unreachable corner");
        obstacle.collisionType = CollisionType.Trigger;
        Check(link(V(-4, 0), V(4, 0)), "Trigger objects do not block travel");
        obstacle.collisionType = CollisionType.Static;
        obstacle.collisionFilterFlags = CollisionFilterFlags.Disabled;
        Check(link(V(-4, 0), V(4, 0)), "Disabled collider filters are respected");

        var target = new EntityHandle(5);
        var targetBody = physics.CreateStaticBody(V(5, 0), Fix.Zero, target,
            physics.CreateCircleWorldSpace(V(5, 0), F(1), Fix.One, Fix.Zero, Fix.Zero));
        var approaches = new List<FixVec2>();
        type.GetMethod("Approaches", Members).Invoke(scope, new object[] { target, V(-4, 0), approaches });
        Check(approaches.Count == 24, "Object approach candidates cover all sides");
        valid = true;
        foreach (var p in approaches)
            valid &= free(p) && Math.Abs((p - V(5, 0)).GetMagnitude().ToFloat() - 1.58) < .005;
        Check(valid, "Approaches stop near the surface with character radius and a small clearance");
        Check(Math.Abs(approaches[0].X.ToFloat() - 3.42) < .005, "Nearest surface approach does not stop at interaction range");
        targetBody.collisionType = CollisionType.Trigger;
        approaches.Clear();
        type.GetMethod("Approaches", Members).Invoke(scope, new object[] { target, V(-4, 0), approaches });
        Check(approaches.Count == 1 && approaches[0] == V(5, 0), "Noncolliding targets use their actual point");

        var rectangle = new EntityHandle(6);
        physics.CreateStaticBody(V(4, -4), F(.4), rectangle, physics.CreatePolygonBodySpace(
            new[] { V(-1.5, -.5), V(-1.5, .5), V(1.5, .5), V(1.5, -.5) }, Fix.One, Fix.Zero, Fix.Zero));
        approaches.Clear();
        type.GetMethod("Approaches", Members).Invoke(scope, new object[] { rectangle, V(-4, 0), approaches });
        Check(approaches.Count == 24, "Rotated rectangular objects have approaches on all sides");
        valid = true;
        foreach (var p in approaches) valid &= free(p);
        Check(valid, "Rotated polygon approaches preserve actual shape clearance");

        route = Search(V(0, 0), new List<FixVec2> { V(3, 0), V(0, 3) },
            p => Math.Abs(p.X.ToFloat()) < 1 && p.Y >= 0 && p.Y <= 4, (a, b) => Math.Abs(b.X.ToFloat()) < 1);
        Check(route.Count > 1 && route[route.Count - 1] == V(0, 3), "Search selects a reachable alternative approach");
        route = Search(V(0, 0), new List<FixVec2> { V(5, 5) }, p => p.GetMagnitude() < Fix.One, (a, b) => b.GetMagnitude() < Fix.One);
        Check(route.Count == 0, "Unreachable destination is not reported as arrival");

        int links = 0;
        bool LongFloor(FixVec2 p) => p.X >= F(-5) && p.X <= F(101) && p.Y >= F(-3) && p.Y <= F(3)
            && (Math.Abs(p.X.ToFloat()) >= .5 || p.Y >= F(1.5));
        bool LongLink(FixVec2 a, FixVec2 b)
        {
            links++;
            // Exact intersection with the blocked strip, including long shortcut edges.
            if (!LongFloor(a) || !LongFloor(b)) return false;
            if (a.X > b.X) { var swap = a; a = b; b = swap; }
            if (a.X == b.X) return true;
            foreach (var x in new[] { F(-.5), F(.5) })
                if (a.X < x && b.X > x && (a + (b - a) * ((x - a.X) / (b.X - a.X))).Y < F(1.5)) return false;
            return true;
        }
        route = Search(V(-4, 0), new List<FixVec2> { V(100, 0) }, LongFloor, LongLink);
        Check(route.Count > 1 && route[route.Count - 1] == V(100, 0), "Distant destination is reached after a short wall detour");
        int searchLinks = links;
        valid = true;
        for (int i = 1; i < route.Count; i++) valid &= LongLink(route[i - 1], route[i]);
        Check(valid, "Long search shortcuts cannot cut through the wall");
        Check(searchLinks < 2000, "Distant detour avoids thousands of grid connection queries");
        Console.WriteLine("Distant detour connection queries: " + searchLinks);
        Check(body.Position == V(-4, 0) && body.LinearVelocity == FixVec2.Zero, "Planning preserves the actual player body and velocity");
        ((IDisposable)scope).Dispose();
        NativeMeshes(gameDir, world, player, type);
        PickupRanges(mod);
        Console.WriteLine("Travel navigation checks passed: " + checks);
    }
}
