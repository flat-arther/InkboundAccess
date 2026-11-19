using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using FixedPointy;
using ShinyShoe.Ares;
using ShinyShoe.Ares.Navigation;
using Volatile;

// Real native collision bodies and production query adapter, without launching Unity.
static class HazardNavigationChecks
{
    const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    static int checks;
    static Fix F(double x) => Fix.Ratio((int)Math.Round(x * 10000), 10000);
    static FixVec2 V(double x, double z) => new FixVec2(F(x), F(z));
    static void Check(bool value, string label) { if (!value) throw new Exception(label); checks++; }

    sealed class Navigation : WorldStateNavigation.IReadonly
    {
        internal bool Wall;
        public bool GetClosestPointOnNavMesh(FixVec2 p, Fix extent, out FixVec2 result)
        { result = p; return p.X >= -12 && p.X <= 12 && p.Y >= -12 && p.Y <= 12; }
        public bool GetClosestPointOnNavMesh(EntityHandle mesh, FixVec2 p, Fix extent, out FixVec2 result) => GetClosestPointOnNavMesh(p, extent, out result);
        public bool TryGetNavMeshInstanceWithPointInBounds(FixVec2 p, out EntityHandle mesh) { mesh = new EntityHandle(2); return true; }
        public bool GetRandomPointOnNavMesh(RNG rng, out FixVec2 result) { result = FixVec2.Zero; return false; }
        public bool GetRandomPointOnNavMesh(EntityHandle mesh, out FixVec2 result) { result = FixVec2.Zero; return false; }
        public bool TryFindPath(FixVec2 a, FixVec2 b, List<FixVec2> path) => throw new NotSupportedException();
        public bool TryFindPath(EntityHandle mesh, FixVec2 a, FixVec2 b, List<FixVec2> path) => throw new NotSupportedException();
        public bool TryFindPath(EntityHandle mesh, NavQuerySettings settings, FixVec2 a, FixVec2 b, List<FixVec2> path) => throw new NotSupportedException();
        public bool Raycast(FixVec2 a, FixVec2 b, ref RaycastResult result) { result.Hit = Wall && a.X < F(1.5) && b.X >= F(1.5); return result.Hit; }
        public bool Raycast(EntityHandle mesh, FixVec2 a, FixVec2 b, ref RaycastResult result) => Raycast(a, b, ref result);
        public bool Raycast(EntityHandle mesh, NavQuerySettings settings, FixVec2 a, FixVec2 b, ref RaycastResult result) => Raycast(a, b, ref result);
    }

    public static void Main(string[] args)
    {
        AppDomain.CurrentDomain.AssemblyResolve += (sender, e) => {
            string name = new AssemblyName(e.Name).Name + ".dll";
            foreach (string dir in new[] { "Inkbound_Data/Managed", "BepInEx/plugins/InkboundAccess", "BepInEx/core" }) {
                string path = Path.Combine(args[0], dir, name);
                if (File.Exists(path)) return Assembly.LoadFrom(path);
            }
            return null;
        };
        try { Run(); } catch (Exception e) { Console.Error.WriteLine(e); Environment.ExitCode = 1; }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Run()
    {
        var mod = Assembly.Load("InkboundAccess");
        var type = mod.GetType("InkboundAccess.Exploration.HazardNavigation", true);
        var pointType = mod.GetType("InkboundAccess.Exploration.ZoneBoundary+Point", true);
        object P(double x, double z) => Activator.CreateInstance(pointType, Fields, null, new object[] { x, z }, null);
        var world = new WorldState();
        var player = new EntityHandle(1); var arena = new EntityHandle(2);
        world.GetWorldBoardDB().RegisterEntity(player); world.GetWorldBoardDB().RegisterEntity(arena);
        world.GetUnitCombatDB().RegisterEntity(player); world.GetCombatZoneDB().RegisterEntity(arena);
        world.GetUnitCombatDB().SetStat(player, "nJj1wHLS", 100);
        world.GetUnitCombatDB().SetStat(player, "kvrYgaKv", 100);
        world.GetUnitCombatDB().SetCombatZoneEntityHandle(player, arena);
        var zone = typeof(CombatZoneDB).GetMethod("GetCombatZoneFromEntityHandle", Fields)
            .Invoke(world.GetCombatZoneDB(), new object[] { arena, true });
        typeof(CombatZone).GetField("fenceRadius", Fields).SetValue(zone, F(8));
        ((TurnPhaseStateMachine)((CombatZone)zone).GetCombatState().GetTurnPhaseStateMachineRo()).SetState(TurnPhase.PlayerTurn, 0);
        var physics = (VoltWorld)typeof(WorldStatePhysics).GetField("physicsSystemImpl", Fields).GetValue(world.GetPhysicsRo());
        var body = physics.CreateDynamicBody(V(0, 0), Fix.Zero, player,
            physics.CreateCircleWorldSpace(V(0, 0), F(.5), Fix.One, Fix.Zero, Fix.Zero));
        body.collisionFilterFlags = CollisionFilterFlags.Player | CollisionFilterFlags.InCombat;
        var navigation = new Navigation();
        object Scope() => Activator.CreateInstance(type, Fields, null, new object[] { world, player, arena, navigation }, null);
        var scope = Scope();
        bool Allowed(double x, double z) => (bool)type.GetMethod("Allowed", Fields).Invoke(scope, new[] { P(x, z) });
        bool Link(double x, double z) => (bool)type.GetMethod("Link", Fields).Invoke(scope, new[] { P(0, 0), P(x, z) });
        Check(Allowed(3, 0), "Clear destination inside movement and arena is allowed");
        Check(!Allowed(9, 0), "Arena fence limits exit destinations");
        Check(Link(3, 0), "Clear corridor is reachable despite native Raycast returning false for no hit");
        navigation.Wall = true; Check(!Link(3, 0), "Native navmesh wall blocks exit corridor"); navigation.Wall = false;
        var obstacle = physics.CreateStaticBody(V(2, .8), Fix.Zero, new EntityHandle(3),
            physics.CreateCircleWorldSpace(V(2, .8), F(.5), Fix.One, Fix.Zero, Fix.Zero));
        Check(!Link(4, 0), "Player-sized swept body blocks a center-line-clear corridor");
        obstacle.SetPosition(V(.8, 2));
        Check(!Link(0, 4), "Vertical body sweep also detects a side blocker");
        obstacle.SetPosition(V(-.8, -2));
        Check(!Link(0, -4), "Southward body sweep detects a side blocker");
        obstacle.SetPosition(V(2, 2));
        Check(!Link(4, 4), "Diagonal body sweep detects a blocker");
        obstacle.SetPosition(V(2, .8));
        obstacle.collisionType = CollisionType.Trigger;
        Check(Link(4, 0), "Trigger volumes do not obstruct movement guidance");
        obstacle.collisionType = CollisionType.Static; obstacle.collisionFilterFlags = CollisionFilterFlags.Disabled;
        Check(Link(4, 0), "Disabled native collision filters are respected");
        obstacle.collisionFilterFlags = CollisionFilterFlags.None;
        obstacle.collisionIsFilteredPerUnit = true;
        Check(Link(4, 0), "Per-player collider exclusion is respected");
        obstacle.collisionUnitsAllowedToCollide.Add(player);
        Check(!Link(4, 0), "Per-player collider inclusion is respected");
        world.GetUnitCombatDB().SetStat(player, "kvrYgaKv", 20); scope = Scope();
        Check(!Allowed(3, 0) && Allowed(1, 0), "Native movement radius filters destinations");
        world.GetWorldBoardDB().SetEntityPosition(player, V(2, 0)); scope = Scope();
        Check(Allowed(2, 0), "Actual player may start at native boundary and move inward");
        Check(!Allowed(2, 1), "Boundary exemption does not admit hypothetical out-of-budget cursor positions");
        Check(body.Position == V(2, 0) && body.LinearVelocity == FixVec2.Zero, "Queries preserve native body position and velocity");

        var combatArea = mod.GetType("InkboundAccess.Exploration.CombatArea", true);
        var forPlayer = combatArea.GetMethod("ForPlayer", BindingFlags.Static | BindingFlags.NonPublic);
        var allows = combatArea.GetMethod("Allows", Fields);
        bool IsVisibleAt(double x, double z) => (bool)allows.Invoke(forPlayer.Invoke(null, new object[] { world, player }),
            new object[] { V(x, z) });
        world.GetWorldBoardDB().SetEntityPosition(arena, V(3, 2));
        Check(IsVisibleAt(10, 2), "Combat object visibility uses the native arena center");
        Check(IsVisibleAt(11, 2), "Objects on the combat fence are visible");
        Check(!IsVisibleAt(11.01, 2) && !IsVisibleAt(9, 8), "Objects outside the circular fence are hidden");
        world.GetUnitCombatDB().SetCombatZoneEntityHandle(player, EntityHandle.InvalidEntity);
        Check(IsVisibleAt(11.01, 2), "Combat object filtering ends when the player leaves combat");
        Console.WriteLine("Hazard navigation checks passed: " + checks);
    }
}
