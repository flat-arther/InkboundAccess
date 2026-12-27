using System;
using System.Collections.Generic;
using System.Linq;
using FixedPointy;
using Loadstar;
using ShinyShoe.Ares.Navigation;

namespace InkboundAccess.Exploration
{
    // Only copied geometry survives a planning call. Dynamic tile rebuilds can keep the same
    // mesh handle, so compare actual geometry on demand, never per movement tick.
    internal static class TravelMesh
    {
        private static MeshContext _mesh;
        private static Geometry _snapshot;

        internal static void Shutdown()
        {
            _mesh?.Dispose();
            _mesh = null;
            _snapshot = null;
        }

        private sealed class Geometry
        {
            internal readonly List<Vec3> Vertices = new List<Vec3>();
            internal readonly List<uint> Counts = new List<uint>();
            internal readonly List<Portal> Portals = new List<Portal>();
            internal readonly Dictionary<(uint, uint), FixVec2> Midpoints = new Dictionary<(uint, uint), FixVec2>();

            internal bool Matches(Geometry other) => other != null && Counts.SequenceEqual(other.Counts)
                && Vertices.SequenceEqual(other.Vertices) && Portals.SequenceEqual(other.Portals);

            // GetTileGeometry lends these buffers only for the current native tile.
            // Detour stores local neighbours one-based. Zero denotes a wall.
            internal unsafe bool Copy(NavMesh surface, WorldStateNavigation world)
            {
                var borders = new List<(int tile, int side, uint node, Vec3 a, Vec3 b)>();
                int tiles = NavMeshEngine.NavMesh.GetMaxTileCount(surface.DtNavMesh);
                for (int tile = 0; tile < tiles; tile++)
                {
                    IntPtr v = default, p = default;
                    if (NavMeshEngine.NavMesh.GetTileGeometry(surface.DtNavMesh, tile, ref v, out int nv,
                        ref p, out int np) != 1) continue;
                    if (v == IntPtr.Zero || p == IntPtr.Zero || nv <= 0 || np <= 0) return false;
                    uint offset = (uint)Counts.Count;
                    for (int i = 0; i < np; i++)
                    {
                        var poly = ((DtPoly*)p)[i];
                        int n = poly.VertexCount;
                        if (n < 3 || n > 6) return false;
                        uint node = (uint)Counts.Count;
                        Counts.Add((uint)n);
                        int first = Vertices.Count;
                        for (int j = 0; j < n; j++)
                        {
                            int index = poly.Vertices[j];
                            if (index >= nv) return false;
                            var point = ((FixVec3*)v)[index];
                            Vertices.Add(new Vec3(point.X.ToFloat(), point.Y.ToFloat(), point.Z.ToFloat()));
                        }
                        for (int j = 0; j < n; j++)
                        {
                            int neighbour = poly.Neighbours[j];
                            if (neighbour == 0) continue;
                            var a = Vertices[first + j];
                            var b = Vertices[first + (j + 1) % n];
                            if ((neighbour & 0x8000) != 0)
                                borders.Add((tile, neighbour & 0xff, node, a, b));
                            else if (neighbour <= np)
                                Portals.Add(new Portal { From = node, To = offset + (uint)(neighbour - 1), A = a, B = b });
                            else return false;
                        }
                    }
                }
                if (borders.Count == 0) return true;
                // The game exposes external side markers but no link array. Match only
                // opposite tile edges within this surface and confirm each direction.
                using (var query = new NavigationQuery(surface, 1024, world.worldStateNavigationHandle))
                foreach (var x in borders)
                foreach (var y in borders)
                {
                    if (x.tile == y.tile || x.side > 6 || (x.side & 1) != 0 || (x.side ^ 4) != y.side
                        || !Overlap(x.a, x.b, y.a, y.b, out var a, out var b)) continue;
                    if ((x.side == 0 || x.side == 4) != (a.X == b.X)) continue;
                    var mid = new FixVec3(((a.X + b.X) / 2).ToFix(), ((a.Y + b.Y) / 2).ToFix(), ((a.Z + b.Z) / 2).ToFix());
                    var step = .01f.ToFix();
                    var delta = new FixVec3(x.side == 0 ? step : x.side == 4 ? -step : Fix.Zero,
                        Fix.Zero, x.side == 2 ? step : x.side == 6 ? -step : Fix.Zero);
                    var hit = new DtRaycastResult();
                    query.Raycast(NavQuerySettings.Default, mid - delta, mid + delta, ref hit);
                    if (!hit.Hit) Portals.Add(new Portal { From = x.node, To = y.node, A = a, B = b });
                }
                return true;
            }

            private static bool Overlap(Vec3 a, Vec3 b, Vec3 c, Vec3 d, out Vec3 lo, out Vec3 hi)
            {
                lo = hi = default;
                bool alongZ = a.X == b.X && a.X == c.X && a.X == d.X;
                if (!alongZ && !(a.Z == b.Z && a.Z == c.Z && a.Z == d.Z)) return false;
                float Axis(Vec3 p) => alongZ ? p.Z : p.X;
                if (Axis(a) > Axis(b)) (a, b) = (b, a);
                if (Axis(c) > Axis(d)) (c, d) = (d, c);
                lo = Axis(a) > Axis(c) ? a : c;
                hi = Axis(b) < Axis(d) ? b : d;
                if (Axis(lo) >= Axis(hi)) return false;
                // A tile boundary can slope. Check both ends of the shared interval
                // on both edges, including when one tile subdivides the other.
                float Height(Vec3 u, Vec3 v, Vec3 p) =>
                    u.Y + (v.Y - u.Y) * ((Axis(p) - Axis(u)) / (Axis(v) - Axis(u)));
                bool Matches(Vec3 p) => Math.Abs(Height(a, b, p) - Height(c, d, p)) < .000005f;
                return Matches(lo) && Matches(hi);
            }
        }

        private static bool Refresh(WorldStateNavigation world)
        {
            var geometry = new Geometry();
            foreach (var surface in world.RegisteredNavMeshInstances.Values)
                if (surface.IsEnabled && surface.IsValid() && !geometry.Copy(surface, world)) return false;
            if (geometry.Counts.Count == 0) return false;
            if (geometry.Matches(_snapshot)) return true;
            foreach (var gate in geometry.Portals)
                geometry.Midpoints.Add((gate.From, gate.To),
                    new FixVec2(((gate.A.X + gate.B.X) / 2).ToFix(), ((gate.A.Z + gate.B.Z) / 2).ToFix()));
            Shutdown();
            _mesh = MeshContext.FromPolygons(geometry.Vertices.ToArray(), geometry.Counts.ToArray(), geometry.Portals.ToArray());
            _snapshot = geometry;
            return true;
        }

        // The game's movement plane has no height component. Use the native movement
        // projection's vertical extent while keeping horizontal snapping within 2 cm.
        private static bool Project(FixVec2 p, out uint node, out Vec3 point)
            => _mesh.ProjectPoint(new Vec3(p.X.ToFloat(), 0, p.Y.ToFloat()), .02f, .5f, out node, out point);

        // Tight funnel corners can graze a wall, and live bodies aren't baked into the
        // floor. Try interior crossings along the same corridor before leaving the mesh.
        private static bool InteriorRoute(uint[] nodes, FixVec2 start, FixVec2 goal,
            Func<FixVec2, bool> allowed, Func<FixVec2, FixVec2, bool> clear, List<FixVec2> candidate,
            TravelNavigation navigation = null)
        {
            var crossings = new List<FixVec2>();
            for (int i = 1; i < nodes.Length; i++)
                crossings.Add(_snapshot.Midpoints[(nodes[i - 1], nodes[i])]);
            crossings.Add(goal);
            candidate.Clear();
            candidate.Add(start);
            int next = 0;
            while (next < crossings.Count)
            {
                int j = Math.Min(next + 8, crossings.Count - 1);
                for (; j >= next; j--)
                {
                    var end = crossings[j];
                    if (!allowed(end)) continue;
                    if (clear(start, end)) { candidate.Add(end); break; }
                    if (navigation == null || !navigation.SurfaceLink(start, end)) continue;
                    // A live collider may block an intermediate leg even though both
                    // endpoints and the rest of the corridor are reachable.
                    var detour = new List<FixVec2>();
                    if (!navigation.Bypass(start, end, allowed, detour)) continue;
                    for (int i = 1; i < detour.Count; i++) candidate.Add(detour[i]);
                    break;
                }
                if (j < next) return false;
                start = crossings[j];
                next = j + 1;
            }
            return true;
        }

        internal static bool Plan(WorldStateNavigation world, FixVec2 start, List<FixVec2> goals,
            Func<FixVec2, bool> allowed, Func<FixVec2, FixVec2, bool> clear, List<FixVec2> path,
            TravelNavigation navigation)
        {
            if (world == null) return false;
            try
            {
                if (!Refresh(world) || !Project(start, out var from, out var a)) return false;
                var targets = new Dictionary<uint, List<(FixVec2 goal, Vec3 point)>>();
                foreach (var goal in goals)
                {
                    if (!Project(goal, out var node, out var q)) continue;
                    if (!targets.TryGetValue(node, out var list))
                        targets[node] = list = new List<(FixVec2, Vec3)>();
                    list.Add((goal, q));
                }
                while (targets.Count != 0)
                {
                    var route = _mesh.FindPathToNodes(from, new List<uint>(targets.Keys).ToArray());
                    if (route == null) break;
                    uint end = route.Nodes[route.Nodes.Length - 1];
                    foreach (var target in targets[end])
                    {
                        var points = _mesh.Funnel(route, a, target.point);
                        var candidate = new List<FixVec2> { start };
                        for (int i = 1; i < points.Length - 1; i++)
                        {
                            var p = new FixVec2(points[i].X.ToFix(), points[i].Z.ToFix());
                            if (p != candidate[candidate.Count - 1]) candidate.Add(p);
                        }
                        candidate.Add(target.goal);
                        int j = 1;
                        for (; j < candidate.Count; j++)
                            if (!allowed(candidate[j]) || !clear(candidate[j - 1], candidate[j])) break;
                        // A follower turns within arrival tolerance. A mathematically exact
                        // funnel vertex may be unsafe to round even a few centimetres early.
                        bool tight = false;
                        for (int i = 1; j == candidate.Count && i + 1 < candidate.Count; i++)
                        {
                            var back = candidate[i - 1] - candidate[i];
                            var turn = candidate[i] + back.Normalize() * FixMath.Min(back.GetMagnitude(), .035f.ToFix());
                            if (!clear(turn, candidate[i + 1])) { tight = true; break; }
                        }
                        if (j != candidate.Count || tight)
                        {
                            var interior = new List<FixVec2>();
                            if (InteriorRoute(route.Nodes, start, target.goal, allowed, clear, interior)
                                || (j != candidate.Count && navigation != null
                                    && InteriorRoute(route.Nodes, start, target.goal, allowed, clear, interior, navigation)))
                                candidate = interior;
                            else if (j != candidate.Count) continue;
                        }
                        path.AddRange(candidate);
                        if (ModLog.Tracing) ModLog.Trace($"[movement] Loadstar corridor={route.Nodes.Length}, points={path.Count}");
                        return true;
                    }
                    targets.Remove(end);
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"[movement] Mesh unavailable: {e}");
                Shutdown();
            }
            return false;
        }
    }
}
