using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using FixedPointy;
using ShinyShoe.Ares;
using ShinyShoe.Ares.Navigation;
using ShinyShoe.Ares.Networking;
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
        public bool Passage, ProjectEdge;
        public bool GetClosestPointOnNavMesh(FixVec2 p, Fix extent, out FixVec2 result)
        {
            result = ProjectEdge && p.X > F(9.98) ? new FixVec2(F(9.98), p.Y) : p;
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

        nav.ProjectEdge = true;
        var ground = new List<FixVec2>();
        type.GetMethod("GroundGoals", Members).Invoke(scope, new object[] { V(9.995, 0), ground });
        Check(ground.Count == 2 && ground[0] == V(9.995, 0) && ground[1] == V(9.98, 0),
            "Cursor within floor tolerance also offers the exact floor for a clear ray");
        nav.ProjectEdge = false;
        Check(link(V(-4, 0), V(4, 0)), "A clear corridor crosses mesh identities without a single-mesh path");
        nav.Passage = true;
        Check(!link(V(-4, 2), V(4, 2)), "A wall between rooms blocks a shortcut");
        Check(link(V(-4, 2), V(-1.1, 0)) && link(V(-1.1, 0), V(1.1, 0)) && link(V(1.1, 0), V(4, 2)),
            "A validated route can cross the narrow passage");
        nav.Passage = false;
        var obstacle = physics.CreateStaticBody(V(0, .8), Fix.Zero, new EntityHandle(4),
            physics.CreateCircleWorldSpace(V(0, .8), F(.5), Fix.One, Fix.Zero, Fix.Zero));
        Check(!link(V(-4, 0), V(4, 0)), "Character width blocks a center-line-clear horizontal shortcut");
        Check(!link(V(0, -4), V(0, 4)), "Cardinal vertical sweep detects collisions");
        Check(!free(V(0, .8)), "A destination inside an obstacle is rejected");
        Check(Clip(V(-4, 0), V(4, 0)) == V(4, 0), "Cursor inspection does not collide with object bodies");
        Check(link(V(-1, .8), V(-2, .8)), "Travel can move away from an existing wall contact");
        Check(!link(V(-1, .8), V(2, .8)), "A wall contact cannot permit crossing through the obstacle");
        var bypass = (Func<FixVec2, FixVec2, Func<FixVec2, bool>, List<FixVec2>, bool>)type.GetMethod("Bypass", Members)
            .CreateDelegate(typeof(Func<FixVec2, FixVec2, Func<FixVec2, bool>, List<FixVec2>, bool>), scope);
        var route = new List<FixVec2>();
        Check(bypass(V(-4, 0), V(4, 0), free, route), "Find a native floor detour around a live body");
        for (int i = 1; i < route.Count; i++) Check(link(route[i - 1], route[i]), "Detour has clearance");
        obstacle.collisionType = CollisionType.Trigger;
        Check(link(V(-4, 0), V(4, 0)), "Trigger objects do not block travel");
        obstacle.collisionType = CollisionType.Static;
        obstacle.collisionFilterFlags = CollisionFilterFlags.Disabled;
        Check(link(V(-4, 0), V(4, 0)), "Disabled collider filters are respected");

        // One metre diameter, with only a centimetre of clearance or overlap per side.
        VoltBody Box(int id, double y) => physics.CreateStaticBody(V(0, y), Fix.Zero, new EntityHandle(id),
            physics.CreatePolygonBodySpace(new[] { V(-1, -1), V(-1, 1), V(1, 1), V(1, -1) },
                Fix.One, Fix.Zero, Fix.Zero));
        foreach (double gap in new[] { .98, 1.02 })
        {
            var upper = Box(70, 1 + gap / 2);
            var lower = Box(71, -1 - gap / 2);
            Check(link(V(-3, 0), V(3, 0)) == (gap > 1), $"Full-width doorway check at {gap}m");
            Check(link(V(3, 0), V(-3, 0)) == (gap > 1), $"Reverse doorway check at {gap}m");
            physics.RemoveBody(upper);
            physics.RemoveBody(lower);
        }
        var box = Box(72, 0);
        foreach (int x in new[] { -1, 1 })
        foreach (int y in new[] { -1, 1 })
        {
            // Distance to the corner at (+/-1, +/-1) is (intercept - 2) / sqrt(2).
            Check(!link(V(0, y * 2.68), V(x * 2.68, 0)), "Diagonal clips the polygon corner");
            Check(link(V(0, y * 2.74), V(x * 2.74, 0)), "Diagonal clears the polygon corner");
        }
        physics.RemoveBody(box);
        foreach (double angle in new[] { 0, .4, -.4 })
        {
            var thin = physics.CreateStaticBody(V(0, 0), F(angle), new EntityHandle(74),
                physics.CreatePolygonBodySpace(new[] { V(-.02, -2), V(-.02, 2), V(.02, 2), V(.02, -2) },
                    Fix.One, Fix.Zero, Fix.Zero));
            Check(free(V(-4, 0)) && free(V(4, 0)) && !link(V(-4, 0), V(4, 0))
                && !link(V(4, 0), V(-4, 0)), "Thin wall blocks both directions despite clear endpoints");
            physics.RemoveBody(thin);
        }

        var moving = physics.CreateDynamicBody(V(0, 3), Fix.Zero, new EntityHandle(73),
            physics.CreateCircleWorldSpace(V(0, 3), F(.5), Fix.One, Fix.Zero, Fix.Zero));
        Check(link(V(-4, 0), V(4, 0)), "Route starts clear of a moving body");
        physics.MovePosition(moving, V(0, 0), SimUpdateRate.UpdateRateFixed);
        Check(!link(V(-2, 0), V(4, 0)), "A fresh check detects a body entering the remaining leg");
        var safeStep = (Func<FixVec2, FixVec2, Fix, bool>)type.GetMethod("SafeStep", Members)
            .CreateDelegate(typeof(Func<FixVec2, FixVec2, Fix, bool>), scope);
        var step = (Func<FixVec2, FixVec2, Fix, FixVec2>)type
            .GetMethod("GoalStep", BindingFlags.NonPublic | BindingFlags.Static)
            .CreateDelegate(typeof(Func<FixVec2, FixVec2, Fix, FixVec2>));
        var waypoint = (Func<InputState, FixVec2, InputState>)mod.GetType("InkboundAccess.Exploration.ScannerMovement")
            .GetMethod("WaypointInput", BindingFlags.NonPublic | BindingFlags.Static)
            .CreateDelegate(typeof(Func<InputState, FixVec2, InputState>));
        var original = new InputState(V(1, 0), Fix.One, false, true, false, V(7, 1), true,
            player, V(9, 1), false, default, false, false, 42);
        var click = waypoint(original, V(0, 0));
        Check(click.GetPointerDown() && click.DoesPointerHaveWorldPos() && click.GetPointerPos() == FixVec2.Zero,
            "World origin is a valid ground waypoint");
        Check(click.GetMoveDir() == FixVec2.Zero && !click.IsPointerMoveDir() && !click.IsPointerOverUI()
            && click.GetPointerOverEntity().IsInvalid, "Waypoints use native ground movement without selecting an entity");
        Check(original.GetMoveDir() == V(1, 0) && click.GetMovementContext() == 42,
            "Waypoint input preserves movement context without mutating native input");
        var nextClick = waypoint(click, V(2, 3));
        Check(nextClick.GetPointerPos() == V(2, 3) && click.GetPointerPos() == FixVec2.Zero,
            "A new waypoint replaces the previous destination");
        foreach (var speed in new[] { F(4), F(8), F(10) })
        {
            var stride = speed * SimUpdateRate.UpdateRateFixed;
            var approach = new FixVec2(stride + stride * Fix.Half, Fix.Zero);
            Check(step(FixVec2.Zero, approach, speed).X == stride, "Native full stride before final step");
            Check(step(new FixVec2(stride, Fix.Zero), approach, speed) == approach, "Final step reaches exact goal");
            foreach (var delta in new[] { V(.12, 0), V(-.08, .07), V(0, -.04) })
            {
                Check(step(FixVec2.Zero, delta, speed) == delta, "Short click finishes in one step");
            }
            Check(!safeStep(V(-1.07, 0), V(-.92, 0), speed),
                "Full corner command cannot cross a dynamic body");
        }
        route.Clear();
        Check(!bypass(V(-2, 0), V(4, 0), p => p.Y == Fix.Zero, route) && route.Count == 0,
            "Restricted bypass cannot escape a movement boundary");
        Check(bypass(V(-2, 0), V(4, 0), free, route), "Replan around a newly arrived dynamic body");
        for (int i = 1; i < route.Count; i++) Check(link(route[i - 1], route[i]), "Replanned leg clears moving body");
        var pos = V(-2, 0);
        var closest = Fix.MaxValue;
        for (int tick = 0; tick < 40; tick++)
        {
            Check(WorldEngineHelper.TestMoveEntityPosition(player, pos, pos + V(.1, 0),
                SimUpdateRate.UpdateRateFixed, nav, world.GetWorldBoardDBRo(), out var actual),
                "Native movement predicts a step toward the new obstacle");
            pos = actual;
            closest = FixMath.Min(closest, (pos - moving.Position).GetMagnitude());
        }
        // Diagnostic baseline only. Native prediction can overlap a dynamic body.
        Console.WriteLine($"Unguarded prediction: closest center distance {closest.ToFloat()}m, final position {pos}");
        pos = V(-2, 0);
        for (int tick = 0; tick < 40; tick++)
        {
            var next = pos + V(.1, 0);
            if (!safeStep(pos, next, F(2))) break;
            if (!WorldEngineHelper.TestMoveEntityPosition(player, pos, next, SimUpdateRate.UpdateRateFixed,
                nav, world.GetWorldBoardDBRo(), out var actual)) throw new Exception("Guarded movement prediction failed");
            pos = actual;
            Check((pos - moving.Position).GetMagnitude() >= Fix.One, "Guarded step keeps the two bodies apart");
        }
        Check(pos.X >= F(-1.11) && pos.X <= F(-1), "Per-step sweep stops just before contact");
        Console.WriteLine($"Guarded prediction: stopped at {pos}");
        physics.MovePosition(moving, V(0, 3), SimUpdateRate.UpdateRateFixed);
        Check(link(pos, V(4, 0)), "Moving the body away restores clearance");
        physics.RemoveBody(moving);

        var target = new EntityHandle(5);
        var targetBody = physics.CreateStaticBody(V(5, 0), Fix.Zero, target,
            physics.CreateCircleWorldSpace(V(5, 0), F(1), Fix.One, Fix.Zero, Fix.Zero));
        var approaches = new List<FixVec2>();
        type.GetMethod("Approaches", Members).Invoke(scope, new object[] { target, V(-4, 0), approaches });
        Check(approaches.Count == 24, "Object approach candidates cover all sides");
        bool valid = true;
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

        Check(body.Position == V(-4, 0) && body.LinearVelocity == FixVec2.Zero, "Planning preserves the actual player body and velocity");
        ((IDisposable)scope).Dispose();
        NativeMeshes(gameDir, world, player, type);
        PickupRanges(mod);
        Console.WriteLine("Travel navigation checks passed: " + checks);
    }
}
