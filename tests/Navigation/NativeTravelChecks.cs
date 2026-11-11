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
        var registry = (IDictionary)typeof(WorldStateNavigation).GetField("worldStateNavigations", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
        registry.Add(handle, navigation);
        var meshes = (IDictionary)typeof(WorldStateNavigation).GetField("RegisteredNavMeshInstances", Members).GetValue(navigation);

        NavMesh Load(int id, FixVec3 offset)
        {
            using (var reader = new BinaryReader(File.OpenRead(Path.Combine(gameDir, "Inkbound_Data/StreamingAssets/Navigation/dFrcI7p7_NavMeshTiles.bytes"))))
            {
                var header = new NavMeshCachedTileSetHeader(); header.FromFile(reader);
                Check(header.IsValidFormat(), "Installed log bridge has valid native tile data");
                var bounds = header.geomBounds; bounds.Offset(offset);
                var nm = DtNavMeshParams.Default(); nm.Origin += offset;
                var tc = DtTileCacheParams.Default(); tc.Origin += offset;
                var mesh = new NavMesh(nm, tc, bounds, "dFrcI7p7", new EntityHandle(id), true);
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
        var zones = new System.Collections.Generic.List<FixVec2>();
        adapter.GetMethod("ZonePoints", Members).Invoke(scope, new object[] { new EntityHandle(51), new FixVec2(first.Bounds.max.X - F(.6), center.Z), zones });
        Check(zones.Count > 0 && zones.TrueForAll(p => navigation.TryGetNavMeshInstanceWithPointInBounds(p, out var owner) && owner == new EntityHandle(51)),
            "Passage destinations enter the requested native zone beyond overlapping mesh bounds");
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
        meshes.Clear(); first.Dispose(); second.Dispose(); registry.Remove(handle);
    }
}
