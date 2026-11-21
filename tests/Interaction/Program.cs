using System;
using System.Collections.Generic;
using System.Linq;
using InkboundAccess.Exploration;
using ShinyShoe;
using ShinyShoe.Ares;

// Exercise the production resolver with native-service doubles. Native distances are deliberately
// opaque here: the adapter must accept native eligibility/separation, never calculate its own range.
internal static class Program
{
    private static int checks;
    private static void Check(bool value, string scenario)
    {
        if (!value) throw new Exception(scenario);
        checks++;
    }
    private static void Target(int? expected, string scenario)
    {
        int before = InteractableSystem.Components.Releases;
        Check(InteractionTarget.Resolve()?.Id == expected, scenario);
        Check(WorldModel.Application.Interactables.NumProximityInteractablesInRange == 73, "native UI count preserved");
        Check(InteractableSystem.Components.Releases == before + 1, "temporary context released");
    }
    public static void Main()
    {
        var app = WorldModel.Application;
        app.Interactables.NumProximityInteractablesInRange = 73;
        InteractableSystem.Candidates.AddRange(new[] { (new EntityHandle(1), EntityType.Interactable),
            (new EntityHandle(2), EntityType.Pickup), (new EntityHandle(3), EntityType.Loot),
            (new EntityHandle(4), EntityType.Interactable) });
        WorldModel.Items.AddRange(Enumerable.Range(1, 4).Select(id => new ScanItem { Id = id }));
        WorldEngineHelper.InRange.UnionWith(new[] { 1, 2, 3 }); // 4 is a native voting sibling outside reach.
        InteractableSystem.Nearest = new EntityHandle(3);
        Target(3, "native separation choice retained, rather than reordered by entity ID or object position");
        Scanner.SelectedId = 2;
        Target(2, "eligible reviewed pickup preferred to nearest");
        app.World.Physics.physicsSystemImpl.Contacts.Add(new EntityHandle(1));
        Target(2, "review takes precedence regardless of cursor contacts");
        app.World.Physics.physicsSystemImpl.Contacts.Add(new EntityHandle(2));
        Target(2, "overlapping cursor contacts do not change review preference");
        WorldEngineHelper.InRange.Remove(2);
        Target(3, "out-of-range review falls back to nearest despite eligible cursor contact");
        app.World.Physics.physicsSystemImpl.Contacts.Clear();
        Target(3, "out-of-range review falls back to native nearest");
        Scanner.SelectedId = 4;
        app.World.Physics.physicsSystemImpl.Contacts.Add(new EntityHandle(4));
        Target(3, "out-of-range voting sibling cannot gain cursor or review preference");
        Scanner.SelectedId = 99;
        app.World.Physics.physicsSystemImpl.Contacts.Clear();
        Target(3, "despawned or synthetic review target ignored");
        Scanner.SelectedId = 1;
        InteractableSystem.Candidates.RemoveAll(c => c.Item1.Handle == 1);
        app.World.Physics.physicsSystemImpl.Contacts.Add(new EntityHandle(1));
        Target(3, "native ineligibility defeats cursor and review even when range passes");
        InteractableSystem.Nearest = EntityHandle.InvalidEntity;
        Target(null, "no native candidate produces no interaction target");
        foreach (Action block in new Action[] { () => NavigationCursor.Active = false,
            () => NavigationCursor.Aiming = true, () => app.Movement.IsMovementAllowed = false,
            () => app.RunSim.IsMovementInputLocked = true, () => app.GamepadUIContextSystem.Mode.Blocked = true,
            () => app.Screens.Blocked = true, () => app.UnityEntities.Player.CutsceneMode = true,
            () => WorldEngineHelper.MovementAllowed = false })
        {
            NavigationCursor.Active = true; NavigationCursor.Aiming = false;
            app.Movement.IsMovementAllowed = true; app.RunSim.IsMovementInputLocked = false;
            app.GamepadUIContextSystem.Mode.Blocked = false; app.Screens.Blocked = false;
            app.UnityEntities.Player.CutsceneMode = false; WorldEngineHelper.MovementAllowed = true;
            block();
            int before = InteractableSystem.Calls;
            Check(InteractionTarget.Resolve() == null && InteractableSystem.Calls == before,
                "focus/aim/movement/modal/cinematic locks prevent selection");
        }
        WorldEngineHelper.MovementAllowed = true;
        InteractableSystem.Throw = true;
        int releases = InteractableSystem.Components.Releases;
        try { InteractionTarget.Resolve(); throw new Exception("Expected native failure"); }
        catch (InvalidOperationException) { }
        Check(app.Interactables.NumProximityInteractablesInRange == 73, "failed native read restores count");
        Check(InteractableSystem.Components.Releases == releases + 1, "failed native read releases context");
        Check(WorldEngineHelper.CheckedTypes.SetEquals(new[] { EntityType.Interactable, EntityType.Pickup }),
            "preferred objects pass type-specific native range checks");
        Console.WriteLine($"PASS: {checks} interaction resolver checks (native-service doubles; no game launch/input)");
    }
}

namespace FixedPointy { public struct Fix { public static Fix MaxValue => default; } }
namespace UnityEngine
{
    public struct Vector3 { }
    public struct Ray { public Vector3 origin, direction; }
    public class Camera
    {
        public static Camera main = new Camera();
        public Vector3 WorldToScreenPoint(Vector3 p) => p;
        public Ray ScreenPointToRay(Vector3 p) => default;
    }
}
namespace ShinyShoe.Ares
{
    public readonly struct EntityHandle
    {
        public readonly int Handle;
        public EntityHandle(int id) { Handle = id; }
        public bool IsValid => Handle >= 0;
        public static EntityHandle InvalidEntity => new EntityHandle(-1);
        public static bool operator ==(EntityHandle a, EntityHandle b) => a.Handle == b.Handle;
        public static bool operator !=(EntityHandle a, EntityHandle b) => !(a == b);
        public override bool Equals(object o) => o is EntityHandle h && this == h;
        public override int GetHashCode() => Handle;
    }
    public enum EntityType { None, Interactable, Pickup, Loot }
    public struct Point { public UnityEngine.Vector3 FixVec2ToVector3() => default; }
    public class WorldStatePhysics
    {
        public Collision physicsSystemImpl = new Collision();
        public class Collision
        {
            public List<EntityHandle> Contacts = new List<EntityHandle>();
            public void RayCast3D(bool selection, UnityEngine.Vector3 origin, UnityEngine.Vector3 direction, List<EntityHandle> into)
            { if (!selection) throw new Exception("Must use native selection shapes"); into.AddRange(Contacts); }
        }
    }
    public class World
    {
        public WorldStatePhysics Physics = new WorldStatePhysics();
        public WorldStatePhysics GetPhysicsRo() => Physics;
        public World GetUnitCombatDBRo() => this;
        public int GetMovementContext(EntityHandle p) => 0;
    }
    public static class WorldEngineHelper
    {
        public static bool MovementAllowed = true;
        public static HashSet<int> InRange = new HashSet<int>();
        public static HashSet<EntityType> CheckedTypes = new HashSet<EntityType>();
        public static bool EvalMovementAllowed(World w, EntityHandle p, int context) => MovementAllowed;
        public static bool AreEntitiesWithinProximityInteractRange(EntityHandle player, EntityHandle target,
            EntityType type, World world, object assets, out int separation)
        { CheckedTypes.Add(type); separation = 0; return InRange.Contains(target.Handle); }
    }
    public static class SelectionHelper
    {
        public static int SortEntityMouseInteractionPriority(object entities, object pickups, EntityHandle a, EntityHandle b)
            => b.Handle.CompareTo(a.Handle);
    }
}
namespace ShinyShoe
{
    public enum GameState { World }
    public class ClientApplicationState
    {
        public class State
        {
            public State Mode => this;
            public bool IsMovementAllowed = true, IsMovementInputLocked, Blocked, CutsceneMode;
            public int NumProximityInteractablesInRange;
            public State Player => this;
            public State GetWorldUnitController(EntityHandle p) => this;
            public bool BlocksWorldInputs() => Blocked;
            public bool IsAnyScreenBlockingInput(State s) => Blocked;
        }
        public State UnityEntities = new State(), Movement = new State(), RunSim = new State(),
            GamepadUIContextSystem = new State(), Screens = new State(), Interactables = new State();
        public World World = new World();
    }
    public class InteractableSystem
    {
        public static List<(EntityHandle, EntityType)> Candidates = new List<(EntityHandle, EntityType)>();
        public static EntityHandle Nearest;
        public static bool Throw;
        public static int Calls;
        public class Components
        {
            public static int Releases;
            public World worldStateRo, worldStateRoPredicted;
            public object assetLibrary, entityDbRo, pickupDbRo;
            public void Init(ClientApplicationState app, GameState state) { worldStateRo = worldStateRoPredicted = app.World; }
            public void Deinit() { Releases++; worldStateRo = worldStateRoPredicted = null; }
        }
        public static EntityHandle FindEntitiesWithinRange(Components comps, EntityHandle player, EntityHandle center,
            FixedPointy.Fix max, EntityHandle initial, List<(EntityHandle, EntityType)> into, ref EntityType type)
        {
            Calls++;
            WorldModel.Application.Interactables.NumProximityInteractablesInRange = Candidates.Count;
            if (Throw) throw new InvalidOperationException();
            into.AddRange(Candidates); return Nearest;
        }
    }
}
namespace InkboundAccess.Exploration
{
    internal class ScanItem { public int Id; }
    internal static class WorldModel
    {
        public static ClientApplicationState Application = new ClientApplicationState();
        public static List<ScanItem> Items = new List<ScanItem>();
        public static List<ScanItem> Collect(out int origin) { origin = 0; return Items; }
    }
    internal static class NavigationCursor
    {
        public static bool Active = true, Aiming;
        public static EntityHandle Player => new EntityHandle(0);
        public static World World => WorldModel.Application.World;
    }
    internal static class Scanner { public static int? SelectedId; }
}
