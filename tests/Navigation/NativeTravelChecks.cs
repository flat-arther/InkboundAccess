using System;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using FixedPointy;
using ShinyShoe.Ares;
using ShinyShoe.Ares.Navigation;

static partial class TravelChecks
{
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr LoadLibrary(string file);

    static void NativeMeshes(string gameDir, WorldState world, EntityHandle player, Type adapter)
    {
        Check(LoadLibrary(Path.Combine(gameDir, "Inkbound_Data/Plugins/x86_64/NavMeshEngine.dll")) != IntPtr.Zero,
            "Installed native navigation engine loads without launching Unity");
        var ctor = typeof(WorldStateNavigation).GetConstructors()[0];
        var handle = Activator.CreateInstance(ctor.GetParameters()[0].ParameterType, new object[] { 99 });
        var navigation = (WorldStateNavigation)ctor.Invoke(new[] { handle });
        CursorMapReset(adapter.Assembly, navigation);
        var registry = (IDictionary)typeof(WorldStateNavigation).GetField("worldStateNavigations", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
        registry.Add(handle, navigation);
        var meshes = (IDictionary)typeof(WorldStateNavigation).GetField("RegisteredNavMeshInstances", Members).GetValue(navigation);

        NavMesh Load(int id, FixVec3 offset, string asset = "dFrcI7p7")
        {
            using (var reader = new BinaryReader(File.OpenRead(Path.Combine(gameDir, "Inkbound_Data/StreamingAssets/Navigation/" + asset + "_NavMeshTiles.bytes"))))
            {
                var header = new NavMeshCachedTileSetHeader(); header.FromFile(reader);
                Check(header.IsValidFormat(), $"Installed {asset} has valid native tile data");
                var bounds = header.geomBounds; bounds.Offset(offset);
                var nm = DtNavMeshParams.Default(); nm.Origin += offset;
                var tc = DtTileCacheParams.Default(); tc.Origin += offset;
                var mesh = new NavMesh(nm, tc, bounds, asset, new EntityHandle(id), true);
                for (int i = 0; i < header.numTiles; i++)
                {
                    var tile = new NavMeshCachedTile(); tile.FromFile(reader);
                    tile.BMin += offset; tile.BMax += offset;
                    if (!mesh.AddOrReplaceCachedTile(tile)) throw new Exception("Failed to load bridge tile");
                }
                meshes.Add(mesh.NavMeshHandle, mesh);
                return mesh;
            }
        }

        var first = Load(50, FixVec3.Zero);
        var second = Load(51, new FixVec3(first.Bounds.Size.X - F(.6), Fix.Zero, Fix.Zero));
        var scope = Activator.CreateInstance(adapter, Members, null, new object[] { world, player, navigation }, null);
        var onMesh = (Func<FixVec2, bool>)adapter.GetMethod("OnMesh", Members).CreateDelegate(typeof(Func<FixVec2, bool>), scope);
        var link = (Func<FixVec2, FixVec2, bool>)adapter.GetMethod("Link", Members).CreateDelegate(typeof(Func<FixVec2, FixVec2, bool>), scope);
        var center = first.Bounds.Center;
        var a = new FixVec2(first.Bounds.max.X - F(1), center.Z);
        var b = new FixVec2(first.Bounds.max.X + F(1), center.Z);
        Check(onMesh(a) && onMesh(b), "Real native bridge meshes locate both sides of a seam");
        Check(link(a, b), "Production adapter connects independently loaded native bridge meshes");
        const BindingFlags statics = BindingFlags.Static | BindingFlags.NonPublic;
        var meshAdapter = adapter.Assembly.GetType("InkboundAccess.Exploration.TravelMesh", true);
        var refresh = meshAdapter.GetMethod("Refresh", statics);
        var snapshot = meshAdapter.GetField("_mesh", statics);
        Check((bool)refresh.Invoke(null, new object[] { navigation }), "Import the installed native bridges into Loadstar");
        var both = snapshot.GetValue(null);
        Check((bool)refresh.Invoke(null, new object[] { navigation }) && ReferenceEquals(both, snapshot.GetValue(null)),
            "Unchanged geometry reuses the mesh context");
        var plan = meshAdapter.GetMethod("Plan", statics);
        var candidates = new System.Collections.Generic.List<FixVec2> { a };
        var result = new System.Collections.Generic.List<FixVec2>();
        var near = a - V(1, 0);
        Check((bool)plan.Invoke(null, new object[] { navigation, near, candidates, new Func<FixVec2,bool>(_ => true), link, result, null })
            && result[0] == near && result[result.Count - 1] == a, "Loadstar follows the installed bridge to the exact endpoint");
        result.Clear();
        Check(!(bool)plan.Invoke(null, new object[] { navigation, near, candidates, new Func<FixVec2,bool>(_ => false), link, result, null })
            && result.Count == 0, "A rejected movement boundary publishes no partial route");
        var clip = adapter.Assembly.GetType("InkboundAccess.Exploration.CursorNavigation", true)
            .GetMethod("Clip", BindingFlags.Static | BindingFlags.NonPublic);
        Check((FixVec2)clip.Invoke(null, new object[] { scope, a, b }) == b,
            "Cursor crosses connected native mesh seams");
        var farEdge = new FixVec2(second.Bounds.max.X + F(3), center.Z);
        var clipped = (FixVec2)clip.Invoke(null, new object[] { scope, a, farEdge });
        Check(clipped != farEdge && onMesh(clipped) && link(a, clipped),
            "Cursor stops on native floor before an off-mesh destination");
        var zones = new System.Collections.Generic.List<FixVec2>();
        adapter.GetMethod("ZonePoints", Members).Invoke(scope, new object[] { new EntityHandle(51), new FixVec2(first.Bounds.max.X - F(.6), center.Z), zones });
        Check(zones.Count > 0 && zones.TrueForAll(p => navigation.TryGetNavMeshInstanceWithPointInBounds(p, out var owner) && owner == new EntityHandle(51)),
            "Passage destinations enter the requested native zone beyond overlapping mesh bounds");
        var movement = adapter.Assembly.GetType("InkboundAccess.Exploration.ScannerMovement", true);
        var selection = movement.GetField("_target", BindingFlags.Static | BindingFlags.NonPublic);
        var oldTarget = selection.GetValue(null);
        var itemType = adapter.Assembly.GetType("InkboundAccess.Exploration.ScanItem", true);
        var item = Activator.CreateInstance(itemType, true);
        itemType.GetField("Id").SetValue(item, 51);
        itemType.GetField("IsZone").SetValue(item, true);
        try
        {
            selection.SetValue(null, item);
            var reached = movement.GetMethod("ReachedTarget", BindingFlags.Static | BindingFlags.NonPublic);
            var beforeBoundary = new FixVec2(first.Bounds.max.X - F(.01), center.Z);
            var afterBoundary = new FixVec2(first.Bounds.max.X + F(.01), center.Z);
            Check(!(bool)reached.Invoke(null, new object[] { null, scope, beforeBoundary }),
                "Arrival tolerance cannot finish 2cm before entry into the requested zone");
            Check((bool)reached.Invoke(null, new object[] { null, scope, afterBoundary }),
                "Crossing the last 2cm reaches the requested native zone");
        }
        finally { selection.SetValue(null, oldTarget); }
        var oldPosition = world.GetWorldBoardDBRo().GetEntityPosition(player);
        var position = a;
        for (int step = 0; step < 20 && (b - position).GetMagnitude() > F(.03); step++)
        {
            var direction = (b - position).Normalize();
            var end = position + direction * FixMath.Min(F(.5), (b - position).GetMagnitude());
            if (!WorldEngineHelper.TestMoveEntityPosition(player, position, end, SimUpdateRate.UpdateRateFixed,
                navigation, world.GetWorldBoardDBRo(), out var actual)) break;
            position = actual;
        }
        Check((position - b).GetMagnitude() < F(.03), "Native collision and movement projection can walk across the tested seam");
        world.GetWorldBoardDB().SetEntityPosition(player, oldPosition);
        second.IsEnabled = false;
        Check((bool)refresh.Invoke(null, new object[] { navigation }) && !ReferenceEquals(both, snapshot.GetValue(null)),
            "Disabling one bridge refreshes the mesh snapshot");
        meshAdapter.GetMethod("Shutdown", statics).Invoke(null, null);
        Check(!link(a, b), "Disabled native mesh cannot form a passage");
        second.IsEnabled = true;
        Check(!onMesh(new FixVec2(first.Bounds.max.X + F(100), center.Z)), "Native adapter rejects off-mesh points");
        ((IDisposable)scope).Dispose();
        meshes.Remove(second.NavMeshHandle);
        second.Dispose();
        var spaced = Load(54, new FixVec3(first.Bounds.Size.X, Fix.Zero, Fix.Zero));
        var generation = world.GetWorldGenerationDB();
        generation.RegisterEntity(first.NavMeshHandle);
        generation.RegisterEntity(spaced.NavMeshHandle);
        generation.SetChunkIsUnlocked(first.NavMeshHandle, true);
        generation.AddOutgoingBridgeToChunk(first.NavMeshHandle, spaced.NavMeshHandle, StageWalkDirection.East);
        var seam = new FixVec2(first.Bounds.max.X, center.Z);
        FixVec2 Step(FixVec2 from, FixVec2 to) => (FixVec2)clip.Invoke(null, new object[] { scope, from, to });
        scope = Activator.CreateInstance(adapter, Members, null, new object[] { world, player, navigation }, null);
        Check(Step(a, seam) != seam, "Locked passage leaves the cursor at the room edge");
        ((IDisposable)scope).Dispose();
        generation.SetChunkIsUnlocked(spaced.NavMeshHandle, true);
        scope = Activator.CreateInstance(adapter, Members, null, new object[] { world, player, navigation }, null);
        Check(!(bool)adapter.GetMethod("OnMesh", Members).Invoke(scope, new object[] { seam }),
            "Passage fixture has a real gap between exports");
        foreach (int sign in new[] { 1, -1 })
        {
            var at = sign == 1 ? a : b;
            for (int i = 1; i <= 20; i++)
            {
                var next = seam + V(sign * (i - 10) / 10.0, 0);
                Check(Step(at, next) == next, "Short cursor step crosses an unlocked passage in either direction");
                at = next;
            }
        }
        var tone = adapter.Assembly.GetType("InkboundAccess.Exploration.WallToneSystem", true)
            .GetMethod("CursorDistance", statics);
        Check((float)tone.Invoke(null, new object[] { scope, a, V(1, 0), 2f }) == 2f,
            "Cursor wall tones trace through the open seam");
        ((IDisposable)scope).Dispose();
        meshes.Clear(); first.Dispose(); spaced.Dispose();

        var prologue = Load(52, FixVec3.Zero, "jsPUJRAY");
        scope = Activator.CreateInstance(adapter, Members, null, new object[] { world, player, navigation }, null);
        var prologueFloor = (Func<FixVec2, FixVec2, bool>)adapter.GetMethod("SurfaceLink", Members)
            .CreateDelegate(typeof(Func<FixVec2, FixVec2, bool>), scope);
        var west = V(13.31, -11.71);
        var east = V(21, -10);
        foreach (var origin in new[] { west, east })
        {
            candidates.Clear(); candidates.Add(origin == west ? east : west);
            result.Clear();
            Check(!prologueFloor(origin, candidates[0]), "Prologue shortcut crosses a floor hole");
            Check((bool)plan.Invoke(null, new object[] { navigation, origin, candidates,
                new Func<FixVec2, bool>(_ => true), prologueFloor, result, null }) && result.Count > 2,
                "Sloped tile boundaries connect both ways around the prologue hole");
            for (int i = 1; i < result.Count; i++)
                Check(prologueFloor(result[i - 1], result[i]), "Prologue detour stays on the floor");
        }
        onMesh = (Func<FixVec2, bool>)adapter.GetMethod("OnMesh", Members).CreateDelegate(typeof(Func<FixVec2, bool>), scope);
        var npc = V(31.340088, 3.51001);
        var approaches = new System.Collections.Generic.List<FixVec2> { V(30.611084, 3.286377), V(31.338379, 2.52124) };
        Check(approaches.TrueForAll(p => !onMesh(p)), "Nib & Bin collider-perimeter approaches are outside the authored floor");
        var project = adapter.GetMethod("ProjectApproaches", Members);
        project.Invoke(scope, new object[] { approaches, F(.1) });
        Check(approaches.Count == 2, "Projection does not accept floor beyond its bounded search range");
        project.Invoke(scope, new object[] { approaches, F(3) });
        Check(approaches.Exists(p => onMesh(p) && (p - npc).GetMagnitude() < F(3)),
            "Prologue NPC gains a walkable approach inside native interaction range");
        Check(approaches.TrueForAll(p => !onMesh(p) || (p - npc).GetMagnitude() < F(3)),
            "Projected prologue approaches remain near the selected NPC");
        ((IDisposable)scope).Dispose();
        meshes.Clear(); prologue.Dispose();

        var hub = Load(53, FixVec3.Zero, "Deqtrd5P");
        scope = Activator.CreateInstance(adapter, Members, null, new object[] { world, player, navigation }, null);
        var floor = (Func<FixVec2, FixVec2, bool>)adapter.GetMethod("SurfaceLink", Members)
            .CreateDelegate(typeof(Func<FixVec2, FixVec2, bool>), scope);
        var start = V(-22.518, -42.470);
        foreach (var goal in new[] { V(-16.861, -36.813), V(-26.344, -33.231) })
        {
            // The installed tile has no live bodies. Reject the direct leg to reproduce
            // the collision sweep and use the real native floor for every other leg.
            Func<FixVec2, FixVec2, bool> clear = (x, y) => !(x == start && y == goal) && floor(x, y);
            candidates.Clear(); candidates.Add(goal);
            result.Clear();
            Check((bool)plan.Invoke(null, new object[] { navigation, start, candidates,
                new Func<FixVec2, bool>(_ => true), clear, result, null }) && result.Count >= 3
                && result[0] == start && result[result.Count - 1] == goal,
                $"Atheneum polygon corridor bypasses a rejected leg to {goal}, map center {hub.Bounds.Center}");
            for (int i = 1; i < result.Count; i++)
                Check(clear(result[i - 1], result[i]), "Interior crossing respects native floor and collision veto");
        }
        result.Clear();
        Check(!(bool)plan.Invoke(null, new object[] { navigation, start, candidates,
            new Func<FixVec2, bool>(_ => true), new Func<FixVec2, FixVec2, bool>((x, y) => false), result, null })
            && result.Count == 0, "Fully obstructed corridor publishes no partial route");
        var corner = V(-26.713867, -35.377197);
        candidates.Clear(); candidates.Add(V(-22.5, -42.5));
        Check((bool)plan.Invoke(null, new object[] { navigation, corner, candidates,
            new Func<FixVec2, bool>(_ => true), floor, result, null }), "Recover from the Atheneum return corner");
        for (int i = 1; i + 1 < result.Count; i++)
        {
            var back = result[i - 1] - result[i];
            var turn = result[i] + back.Normalize() * FixMath.Min(back.GetMagnitude(), F(.035));
            Check(floor(turn, result[i + 1]), "Return route has room to turn within arrival tolerance");
        }
        // The Ranked run entrance needs both a floor detour and a mid-route
        // collider bypass. Recreate the observed blocker on the installed hub.
        var physics = (Volatile.VoltWorld)typeof(WorldStatePhysics).GetField("physicsSystemImpl", Members).GetValue(world.GetPhysicsRo());
        var centerPoint = V(29.946289, -25.072021);
        var blocker = physics.CreateStaticBody(centerPoint, Fix.Zero, new EntityHandle(90),
            physics.CreateCircleWorldSpace(centerPoint, F(1.25), Fix.One, Fix.Zero, Fix.Zero));
        var rankedStart = V(64.19751, -25.534668);
        var rankedGoal = V(-.224609, -18.799805);
        link = (Func<FixVec2, FixVec2, bool>)adapter.GetMethod("Link", Members)
            .CreateDelegate(typeof(Func<FixVec2, FixVec2, bool>), scope);
        candidates.Clear(); candidates.Add(rankedGoal);
        result.Clear();
        Check(!link(rankedStart, rankedGoal), "Ranked entrance has no straight shortcut");
        Check(!(bool)plan.Invoke(null, new object[] { navigation, rankedStart, candidates,
            new Func<FixVec2, bool>(_ => true), link, result, null }) && result.Count == 0,
            "The original corridor without a collider bypass reproduces the failed route");
        Check((bool)plan.Invoke(null, new object[] { navigation, rankedStart, candidates,
            new Func<FixVec2, bool>(_ => true), link, result, scope }) && result.Count > 2
            && result[0] == rankedStart && result[result.Count - 1] == rankedGoal,
            "Ranked entrance remains reachable around a mid-route collider");
        for (int i = 1; i < result.Count; i++)
            Check(link(result[i - 1], result[i]), "Ranked entrance bypass preserves clearance");
        physics.RemoveBody(blocker);
        meshAdapter.GetMethod("Shutdown", statics).Invoke(null, null);
        ((IDisposable)scope).Dispose();
        meshes.Clear(); hub.Dispose(); registry.Remove(handle);
    }

    static void CursorMapReset(Assembly mod, WorldStateNavigation navigation)
    {
        // Use native service identities without constructing Unity or touching the desktop.
        var app = (ShinyShoe.ClientApplicationState)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(ShinyShoe.ClientApplicationState));
        var client = (WorldClient)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(WorldClient));
        typeof(ShinyShoe.ClientApplicationState).GetField("<WorldClient>k__BackingField", Members).SetValue(app, client);
        typeof(WorldClient).GetField("navigation", Members).SetValue(client, navigation);
        var application = mod.GetType("InkboundAccess.Exploration.WorldModel", true).GetField("Application", BindingFlags.Static | BindingFlags.NonPublic);
        var cursor = mod.GetType("InkboundAccess.Exploration.NavigationCursor", true);
        var initialized = cursor.GetField("_initialized", BindingFlags.Static | BindingFlags.NonPublic);
        var reset = cursor.GetNestedType("MapResetPatch", BindingFlags.NonPublic).GetMethod("After", BindingFlags.Static | BindingFlags.NonPublic);
        var previous = application.GetValue(null);
        var wasInitialized = initialized.GetValue(null);
        var follow = cursor.GetField("_cameraFollow", BindingFlags.Static | BindingFlags.NonPublic);
        var previousFollow = follow.GetValue(null);
        var path = Path.Combine(AppContext.BaseDirectory, "camera-" + Guid.NewGuid().ToString("N") + ".cfg");
        bool LoadFollow()
        {
            var config = new BepInEx.Configuration.ConfigFile(path, false);
            cursor.GetMethod("InitializeCameraFollow", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { config });
            return (bool)config[new BepInEx.Configuration.ConfigDefinition("Navigation", "FollowCursor")].BoxedValue;
        }
        try
        {
            application.SetValue(null, app);
            Check(!LoadFollow(), "New settings follow the character");
            File.WriteAllText(path, "[Navigation]\nCameraFollow = WhileAiming\n");
            Check(!LoadFollow(), "Aiming-only mode defaults to character follow");
            File.WriteAllText(path, "[Navigation]\nCameraFollow = Always\n");
            Check(LoadFollow() && LoadFollow(), "Manual preference migrates and persists");
            initialized.SetValue(null, true);
            reset.Invoke(null, new object[] { null });
            Check((bool)initialized.GetValue(null), "Unrelated navigation teardown preserves the cursor");
            reset.Invoke(null, new object[] { navigation });
            Check(!(bool)initialized.GetValue(null), "Current map teardown forces character-position initialization even for the same stage");
            application.SetValue(null, null);
            cursor.GetMethod("Tick").Invoke(null, null);
            Check((bool)cursor.GetProperty("FollowCursor").GetValue(null), "Loading preserves cursor camera follow");
            cursor.GetMethod("ToggleCameraFollow", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
            Check(!LoadFollow(), "Shift+C saves character follow");
            cursor.GetMethod("Tick").Invoke(null, null);
            Check(!(bool)cursor.GetProperty("FollowCursor").GetValue(null), "Loading preserves character camera follow");
        }
        finally
        {
            application.SetValue(null, previous);
            initialized.SetValue(null, wasInitialized);
            follow.SetValue(null, previousFollow);
            if (File.Exists(path)) File.Delete(path);
        }
    }
}
