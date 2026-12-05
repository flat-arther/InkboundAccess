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
                Check(header.IsValidFormat(), "Installed log bridge has valid native tile data");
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
        Check(!link(a, b), "Disabled native mesh cannot form a passage");
        second.IsEnabled = true;
        Check(!onMesh(new FixVec2(first.Bounds.max.X + F(100), center.Z)), "Native adapter rejects off-mesh points");
        ((IDisposable)scope).Dispose();
        meshes.Clear(); first.Dispose(); second.Dispose();

        var prologue = Load(52, FixVec3.Zero, "jsPUJRAY");
        scope = Activator.CreateInstance(adapter, Members, null, new object[] { world, player, navigation }, null);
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
        meshes.Clear(); prologue.Dispose(); registry.Remove(handle);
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
        try
        {
            application.SetValue(null, app);
            initialized.SetValue(null, true);
            reset.Invoke(null, new object[] { null });
            Check((bool)initialized.GetValue(null), "Unrelated navigation teardown preserves the cursor");
            reset.Invoke(null, new object[] { navigation });
            Check(!(bool)initialized.GetValue(null), "Current map teardown forces character-position initialization even for the same stage");
        }
        finally { application.SetValue(null, previous); initialized.SetValue(null, wasInitialized); }
    }
}
