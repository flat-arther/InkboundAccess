using System;
using System.Collections.Generic;
using FixedPointy;
using ShinyShoe.Ares;
using ShinyShoe.Ares.Navigation;
using Volatile;

namespace InkboundAccess.Exploration
{
    // One game-thread query scope. Search state stores coordinates only, never these services.
    internal sealed class TravelNavigation : IDisposable
    {
        private readonly WorldStateNavigation.IReadonly _navigation;
        private readonly VoltWorld _physics;
        private readonly VoltBody _body;
        private readonly Fix _radius;
        private readonly Dictionary<int, NavigationQuery> _queries = new Dictionary<int, NavigationQuery>();

        internal TravelNavigation(WorldState.IReadonly world, EntityHandle player, WorldStateNavigation.IReadonly navigation)
        {
            _navigation = navigation;
            _physics = ((WorldStatePhysics)world.GetPhysicsRo()).physicsSystemImpl;
            _physics.TryGetCollisionBodyForEntity(player, out _body);
            _radius = world.GetPhysicsRo().GetEntityCollisionRadius(player);
        }

        private bool Locate(FixVec2 p, out NavigationQuery query)
        {
            query = default;
            if (!(_navigation is WorldStateNavigation native)) return false;
            // Authored bounds overlap and can include a margin outside the actual polygons.
            // Test the real surface of every enabled candidate, not just the first rectangle.
            foreach (var mesh in native.RegisteredNavMeshInstances.Values)
            {
                if (!mesh.IsEnabled || !mesh.Bounds.ContainsPoint(p)) continue;
                query = Query(native, mesh);
                if (query.GetLocation(p.ToFixVec3(), .03f.ToFix(), out var nearest)
                    && (nearest.ToFixVec2() - p).GetMagnitude() <= .02f.ToFix()) return true;
            }
            return false;
        }

        private NavigationQuery Query(WorldStateNavigation native, NavMesh mesh)
        {
            if (!_queries.TryGetValue(mesh.NavMeshId, out var query))
            {
                query = new NavigationQuery(mesh, 1024, native.worldStateNavigationHandle);
                _queries.Add(mesh.NavMeshId, query);
            }
            return query;
        }

        internal bool OnMesh(FixVec2 p)
        {
            if (_navigation is WorldStateNavigation) return Locate(p, out var unused);
            return _navigation.GetClosestPointOnNavMesh(p, .03f.ToFix(), out var nearest)
                && (nearest - p).GetMagnitude() <= .02f.ToFix();
        }

        internal bool Free(FixVec2 p) => OnMesh(p) && NavigationCollision.Clear(_physics, _body, _radius, p, p);

        internal bool Link(FixVec2 a, FixVec2 b)
        {
            // Meshes include baked agent clearance; sweep the actual body for live obstacles.
            return _body != null && SurfaceLink(a, b)
                && NavigationCollision.Clear(_physics, _body, _radius, a, b);
        }

        // Cursor inspection follows map geometry without colliding with units or pickups.
        internal bool SurfaceLink(FixVec2 a, FixVec2 b)
        {
            if (!OnMesh(a) || !OnMesh(b)) return false;
            if (_navigation is WorldStateNavigation)
            {
                // Most links stay on one mesh. Its native raycast checks the entire
                // segment at once; sampling is only needed when crossing mesh seams.
                if (Locate(a, out var startQuery) && Locate(b, out var endQuery)
                    && startQuery.NavMeshId == endQuery.NavMeshId)
                {
                    var direct = new DtRaycastResult();
                    startQuery.Raycast(NavQuerySettings.Default, a.ToFixVec3(), b.ToFixVec3(), ref direct);
                    if (!direct.Hit) return true;
                }
                // A query cannot see another room's mesh. Split at short intervals and switch
                // queries at seams. Never infer walkability from overlapping mesh rectangles.
                int steps = Math.Max(1, (int)Math.Ceiling((b - a).GetMagnitude().ToFloat() / .05f));
                var previous = a;
                if (!Locate(a, out var prevQuery)) return false;
                for (int i = 1; i <= steps; i++)
                {
                    var point = a + (b - a) * Fix.Ratio(i, steps);
                    if (!Locate(point, out var query)) return false;
                    if (query.NavMeshId == prevQuery.NavMeshId)
                    {
                        var hit = new DtRaycastResult();
                        query.Raycast(NavQuerySettings.Default, previous.ToFixVec3(), point.ToFixVec3(), ref hit);
                        if (hit.Hit) return false;
                    }
                    previous = point; prevQuery = query;
                }
            }
            else
            {
                var hit = new RaycastResult();
                _navigation.Raycast(a, b, ref hit);
                if (hit.Hit) return false;
            }
            return true;
        }

        internal void Approaches(EntityHandle target, FixVec2 from, List<FixVec2> points)
        {
            if (_body == null || !_physics.TryGetCollisionBodyForEntity(target, out var body) || body == null) return;
            var center = body.Position;
            if (body.IsTrigger || !_body.CanCollide(body) || !body.CanCollide(_body))
            { points.Add(center); return; }
            var bearing = from - center;
            double angle = Math.Atan2(bearing.Y.ToFloat(), bearing.X.ToFloat());
            var extent = body.AABB.Width + body.AABB.Height + _radius + Fix.One;
            for (int i = 0; i < 24; i++)
            {
                double theta = angle + i * Math.PI / 12;
                var direction = new FixVec2(((float)Math.Cos(theta)).ToFix(), ((float)Math.Sin(theta)).ToFix());
                var outside = center + direction * extent;
                var ray = new VoltRayCast(outside, center);
                var local = body.GetState(0).WorldToBodyRay(ref ray);
                var hit = new VoltRayResult();
                for (int s = 0; s < body.shapeCount; s++) body.shapes[s].ShapeCircleCast(ref local, _radius + .08f.ToFix(), ref hit);
                if (hit.IsValid && !hit.IsContained) points.Add(outside + ray.direction * hit.Distance);
            }
        }

        internal void ProjectApproaches(List<FixVec2> points, Fix range)
        {
            // Authored NPCs can stand beyond the walkable surface. Their collider's
            // immediate perimeter is then unreachable even though interaction is allowed
            // from nearby floor. Keep every projected candidate subject to the caller's
            // native interaction range, movement allowance and route checks.
            int count = points.Count;
            for (int i = 0; i < count; i++)
            {
                var point = points[i];
                if (Free(point)) continue;
                if (_navigation is WorldStateNavigation native)
                {
                    foreach (var mesh in native.RegisteredNavMeshInstances.Values)
                    {
                        if (!mesh.IsEnabled) continue;
                        if (Query(native, mesh).GetLocation(point.ToFixVec3(), range, out var nearest))
                            Add(nearest.ToFixVec2());
                    }
                }
                else if (_navigation.GetClosestPointOnNavMesh(point, range, out var nearest)) Add(nearest);

                void Add(FixVec2 nearest)
                {
                    if ((nearest - point).GetMagnitude() <= range && Free(nearest) && !points.Contains(nearest))
                        points.Add(nearest);
                }
            }
        }

        internal void ZonePoints(EntityHandle target, FixVec2 boundary, List<FixVec2> points)
        {
            if (!(_navigation is WorldStateNavigation native)
                || !native.RegisteredNavMeshInstances.TryGetValue(target, out var mesh) || !mesh.IsEnabled) return;
            var query = Query(native, mesh);
            var center = mesh.Bounds.Center.ToFixVec2();
            var delta = center - boundary;
            int steps = Math.Max(1, Math.Min(64, (int)Math.Ceiling(delta.GetMagnitude().ToFloat() / .5f)));
            // Scanner zones describe the nearest rectangle boundary. Travel must enter the
            // actual zone, including moving beyond overlapping room/bridge bounds.
            for (int i = 1; i <= steps; i++)
            {
                var p = boundary + delta * Fix.Ratio(i, steps);
                if (!query.GetLocation(p.ToFixVec3(), .4f.ToFix(), out var nearest)) continue;
                p = nearest.ToFixVec2();
                if (native.TryGetNavMeshInstanceWithPointInBounds(p, out var owner) && owner == target
                    && Free(p)) points.Add(p);
            }
        }

        internal bool InZone(EntityHandle target, FixVec2 point)
            => _navigation.TryGetNavMeshInstanceWithPointInBounds(point, out var owner) && owner == target;

        internal bool NativePath(FixVec2 start, FixVec2 end, List<FixVec2> result)
            => _navigation.TryFindPath(start, end, result);

        public void Dispose()
        {
            foreach (var query in _queries.Values) query.Dispose();
        }
    }
}
