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
        var library = new PickupLibrary(data);
        var itemType = mod.GetType("InkboundAccess.Exploration.ScanItem", true);
        var item = Activator.CreateInstance(itemType, true);
        var travel = itemType.GetProperty("TravelTarget", Members);
        Check(ReferenceEquals(travel.GetValue(item), item), "Ordinary objects retain approach routing");
        void SetRadius()
        {
            var radius = InteractableHelper.GetInteractionDistance(target, EntityType.Pickup, true, world, library);
            itemType.GetField("PickupRadius", Members).SetValue(item, radius);
        }
        SetRadius();
        Check(travel.GetValue(item) == null, "Hovering a pickup uses the cursor ground destination");
        typeof(PickupData).GetField("hasInteractionDistanceOverride", Members).SetValue(data, true);
        typeof(PickupData).GetField("interactionDistanceOverride", Members).SetValue(data, new FixWrapper(.5f));
        SetRadius();
        Check((Fix)itemType.GetField("PickupRadius", Members).GetValue(item) == F(.5), "Native pickup radius override");
        Check(travel.GetValue(item) == null, "A custom radius cannot redirect travel to the edge");
        itemType.GetField("IsZone").SetValue(item, true);
        Check(travel.GetValue(item) == null, "A scanner pickup is a ground destination even when marked as a zone");
    }
}
