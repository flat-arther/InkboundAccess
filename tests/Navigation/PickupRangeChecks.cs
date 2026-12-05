using System;
using System.Collections.Generic;
using System.Reflection;
using FixedPointy;
using ShinyShoe;
using ShinyShoe.Ares;
using ShinyShoe.Ares.SharedSOs;
using ShinyShoe.SharedDataLoader;
using ShinyShoe.SharedDataLoader.UnityEngine;
using Volatile;
using PickupData = ShinyShoe.Ares.SharedSOs.PickupData;
using GlobalGameData = ShinyShoe.Ares.SharedSOs.GlobalGameData;

static partial class TravelChecks
{
    sealed class PickupLibrary : AssetLibrary
    {
        internal PickupLibrary(PickupData pickup) : base(false)
        {
            typeof(AssetLibrary).GetField("_nameToEntry", Members).SetValue(this,
                new Dictionary<string, AssetLibraryManifest.Entry> {
                    ["GlobalTuning/GlobalGameData"] = new AssetLibraryManifest.Entry { asset = new GlobalGameData() } });
            typeof(AssetLibrary).GetField("_dataIdToEntry", Members).SetValue(this,
                new Dictionary<string, AssetLibraryManifest.Entry> { ["pickup"] = new AssetLibraryManifest.Entry { asset = pickup } });
        }
        protected override AssetLibraryManifest CreateManifest() => throw new NotSupportedException();
        protected override YamlTextResult LoadYamlTextOrBinary(AssetLibraryManifest.Entry entry) => throw new NotSupportedException();
    }

    static void PickupRanges(Assembly mod)
    {
        var world = new WorldState();
        var target = world.GetEntityDB().AddEntity(EntityType.Pickup);
        world.GetWorldBoardDB().RegisterEntity(target);
        world.GetPickupDB().RegisterEntity(target);
        world.GetPickupDB().SetPickupDataGuid(target, "pickup");
        var physics = (VoltWorld)typeof(WorldStatePhysics).GetField("physicsSystemImpl", Members).GetValue(world.GetPhysicsRo());
        var body = physics.CreateStaticBody(V(0, 0), Fix.Zero, target,
            physics.CreateCircleWorldSpace(V(0, 0), F(.45), Fix.One, Fix.Zero, Fix.Zero));
        body.collisionType = CollisionType.Trigger;
        var data = new PickupData();
        var comps = new RunSimSystem.Components {
            worldStateRo = world, entityDbRo = world.GetEntityDBRo(), worldStatePhysicsRo = world.GetPhysicsRo(),
            assetLibrary = new PickupLibrary(data),
        };
        var method = mod.GetType("InkboundAccess.Exploration.ScannerMovement", true)
            .GetMethod("ObjectRange", BindingFlags.Static | BindingFlags.NonPublic);
        bool Range(double x) => (bool)method.Invoke(null, new object[] { comps, target, V(x, 0) });
        Check(Range(1.5), "Default pickup approach is within native pickup activation distance");
        Check(!Range(2.5), "Generic proximity range cannot admit a pickup beyond its own activation distance");
        typeof(PickupData).GetField("hasInteractionDistanceOverride", Members).SetValue(data, true);
        typeof(PickupData).GetField("interactionDistanceOverride", Members).SetValue(data, new FixWrapper(.5f));
        Check(Range(.3) && !Range(1), "Pickup approach honors a stricter per-object range override");
        Check(Range(0), "Orb and cultivated-plant center destinations remain in range");

        var movement = method.DeclaringType;
        var selection = movement.GetField("_target", BindingFlags.Static | BindingFlags.NonPublic);
        var previous = selection.GetValue(null);
        var itemType = mod.GetType("InkboundAccess.Exploration.ScanItem", true);
        var item = Activator.CreateInstance(itemType, true);
        itemType.GetField("Id").SetValue(item, target.Handle);
        try
        {
            selection.SetValue(null, item);
            var reached = movement.GetMethod("ReachedTarget", BindingFlags.Static | BindingFlags.NonPublic);
            bool Reached(double x) => (bool)reached.Invoke(null, new object[] { comps, null, V(x, 0) });
            Check(!Reached(.52), "Arrival tolerance cannot finish 2cm outside pickup activation range");
            Check(Reached(.49), "Finishing the last 3cm enters pickup activation range");
        }
        finally { selection.SetValue(null, previous); }
    }
}
