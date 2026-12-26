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
        private readonly WorldState.IReadonly _world;
        private readonly VoltWorld _physics;
        private readonly VoltBody _body;
        private readonly Fix _radius;
        private readonly Dictionary<int, NavigationQuery> _queries = new Dictionary<int, NavigationQuery>();

        internal TravelNavigation(WorldState.IReadonly world, EntityHandle player, WorldStateNavigation.IReadonly navigation)
        {
            _navigation = navigation;
            _world = world;
            _physics = ((WorldStatePhysics)world.GetPhysicsRo()).physicsSystemImpl;
            _physics.TryGetCollisionBodyForEntity(player, out _body);
            _radius = world.GetPhysicsRo().GetEntityCollisionRadius(player);
        }

        private bool Locate(FixVec2 p, out NavigationQuery query)
            => LocateFloor(p, out query, out _, .02f.ToFix());

        private bool LocateFloor(FixVec2 p, out NavigationQuery query, out FixVec2 floor, Fix tolerance)
        {
            query = default;
            floor = p;
            if (!(_navigation is WorldStateNavigation native)) return false;
            // Authored bounds overlap and can include a margin outside the actual polygons.
            // Test the real surface of every enabled candidate, not just the first rectangle.
            foreach (var mesh in native.RegisteredNavMeshInstances.Values)
            {
                if (!mesh.IsEnabled || !mesh.Bounds.ContainsPoint(p)) continue;
                query = Query(native, mesh);
                if (!query.GetLocation(p.ToFixVec3(), .03f.ToFix(), out var nearest)) continue;
                floor = nearest.ToFixVec2();
                if ((floor - p).GetMagnitude() <= tolerance) return true;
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

        // A position just outside the floor can pass Locate's 2 cm tolerance but fail
        // every raycast ending there. Keep the exact request and also try the floor.
        internal void GroundGoals(FixVec2 destination, List<FixVec2> goals)
        {
            bool exact = Free(destination);
            if (exact) goals.Add(destination);
            Fix limit = (exact ? .02f : .1f).ToFix();
            if (_navigation.GetClosestPointOnNavMesh(destination, .1f.ToFix(), out var floor)
                && floor != destination && (floor - destination).GetMagnitude() <= limit && Free(floor))
                goals.Add(floor);
        }

        internal bool Link(FixVec2 a, FixVec2 b)
        {
            // Meshes include baked agent clearance; sweep the actual body for live obstacles.
            return _body != null && SurfaceLink(a, b)
                && NavigationCollision.Clear(_physics, _body, _radius, a, b);
        }

        // Mirror EvalMovement's goal branch for the safety sweep only. Native movement
        // snaps to the destination when the remaining distance fits in one step.
        internal static FixVec2 GoalStep(FixVec2 current, FixVec2 goal, Fix speed)
        {
            var delta = goal - current;
            return delta.GetMagnitude() <= speed * SimUpdateRate.UpdateRateFixed
                ? goal : current + delta.Normalize() * speed * SimUpdateRate.UpdateRateFixed;
        }

        internal bool SafeStep(FixVec2 current, FixVec2 goal, Fix speed)
        {
            var end = GoalStep(current, goal, speed);
            if (Link(current, end)) return true;
            // Native movement projects the command onto the destination chunk before
            // committing it. At a bridge lip the raw command can land in the seam.
            return _navigation is WorldStateNavigation
                && _navigation.TryGetNavMeshInstanceWithPointInBounds(current, out var owner)
                && _navigation.GetClosestPointOnNavMesh(owner, end, Fix.Half, out var projected)
                && (projected - end).GetMagnitude() <= Fix.Half
                && (projected - current).Dot(goal - current) >= Fix.Zero
                && NavigationCollision.Clear(_physics, _body, _radius, current, end)
                && Link(current, projected);
        }

        private bool BridgeSeam(FixVec2 a, FixVec2 b)
        {
            if ((b - a).GetMagnitude() > Fix.One
                || !_navigation.TryGetNavMeshInstanceWithPointInBounds(a, out var left)
                || !_navigation.TryGetNavMeshInstanceWithPointInBounds(b, out var right)
                || left == right) return false;
            var generation = _world.GetWorldGenerationDBRo();
            if (!generation.GetChunkIsUnlocked(left) || !generation.GetChunkIsUnlocked(right)) return false;
            foreach (var source in generation.GetActiveStageChunks())
            foreach (var bridge in generation.GetOutgoingBridgesForChunk(source))
            {
                var handle = bridge.GetChunkHandle();
                if (handle != left && handle != right) continue;
                var room = handle == left ? right : left;
                if (source == room) return true;
                foreach (var target in generation.GetOutgoingChunksForChunk(source))
                    if (target.GetDirection() == bridge.GetDirection() && target.GetChunkHandle() == room) return true;
            }
            return false;
        }

        // Separate room exports have no shared polygon edges. Use the unlocked
        // connection's axis to find floor on either side, then plan each room leg.
        internal bool AcrossBridge(FixVec2 start, List<FixVec2> goals, Func<FixVec2, bool> allowed,
            List<FixVec2> path)
        {
            if (!(_navigation is WorldStateNavigation native)
                || !native.TryGetNavMeshInstanceWithPointInBounds(start, out var from)) return false;
            var generation = _world.GetWorldGenerationDBRo();
            foreach (var source in generation.GetActiveStageChunks())
            foreach (var bridge in generation.GetOutgoingBridgesForChunk(source))
            {
                var id = bridge.GetChunkHandle();
                if (!generation.GetChunkIsUnlocked(id)
                    || !native.RegisteredNavMeshInstances.TryGetValue(id, out var mesh) || !mesh.IsEnabled) continue;
                var center = mesh.Bounds.Center.ToFixVec2();
                var size = mesh.Bounds.Size;
                var direction = bridge.GetDirection();
                bool horizontal = direction == StageWalkDirection.East || direction == StageWalkDirection.West;
                var extent = (horizontal ? size.X : size.Z) * Fix.Half + Fix.One;
                if (direction == StageWalkDirection.West || direction == StageWalkDirection.South) extent = -extent;
                var offset = horizontal ? new FixVec2(extent, Fix.Zero) : new FixVec2(Fix.Zero, extent);
                foreach (var connection in generation.GetOutgoingChunksForChunk(source))
                {
                    var target = connection.GetChunkHandle();
                    if (connection.GetDirection() != direction || (from != source && from != id && from != target)) continue;
                    FixVec2 Anchor(EntityHandle h) => h == source ? center - offset : h == target ? center + offset : center;
                    var entry = from == id ? start : Anchor(from);
                    if (!allowed(entry) || !InZone(from, entry)) continue;
                    foreach (var to in new[] { source, id, target })
                    {
                        if (to == from || !generation.GetChunkIsUnlocked(to)) continue;
                        var ends = goals.FindAll(p => InZone(to, p));
                        if (ends.Count == 0) continue;
                        var exit = Anchor(to);
                        if (!allowed(exit) || !InZone(to, exit) || !Link(entry, exit)) continue;
                        var route = new List<FixVec2> { start };
                        bool Append(FixVec2 a, List<FixVec2> destinations)
                        {
                            int direct = destinations.FindIndex(p => Link(a, p));
                            if (direct >= 0) { route.Add(destinations[direct]); return true; }
                            var leg = new List<FixVec2>();
                            if (!TravelMesh.Plan(native, a, destinations, allowed, Link, leg, this)) return false;
                            for (int i = 1; i < leg.Count; i++) route.Add(leg[i]);
                            return true;
                        }
                        if (entry != start && !Append(start, new List<FixVec2> { entry })) continue;
                        route.Add(exit);
                        if (!Append(exit, ends)) continue;
                        path.AddRange(route);
                        return true;
                    }
                }
            }
            return false;
        }

        // A live body can obstruct even a single convex polygon. Try the shortest
        // visible bypass around its expanded bounds, checking every leg on native floor.
        internal bool Bypass(FixVec2 start, FixVec2 end, Func<FixVec2, bool> allowed, List<FixVec2> path)
        {
            if (_body == null || !allowed(end) || !Free(end)
                || NavigationCollision.Clear(_physics, _body, _radius, start, end, out var box)) return false;
            var pad = _radius + .08f.ToFix();
            var corners = new[] { box.TopLeft + new FixVec2(-pad, pad), box.TopRight + new FixVec2(pad, pad),
                box.BottomRight + new FixVec2(pad, -pad), box.BottomLeft + new FixVec2(-pad, -pad) };
            var best = Fix.MaxValue;
            int first = -1, last = -1;
            for (int i = 0; i < 4; i++)
            {
                var a = corners[i];
                if (!allowed(a) || !Link(start, a)) continue;
                for (int j = 0; j < 4; j++)
                {
                    if (Math.Abs(i - j) == 2) continue;
                    var b = corners[j];
                    var length = (start - a).GetMagnitude() + (a - b).GetMagnitude() + (b - end).GetMagnitude();
                    if (length >= best || !allowed(b) || !Link(b, end) || (i != j && !Link(a, b))) continue;
                    best = length; first = i; last = j;
                }
            }
            if (first < 0) return false;
            path.Add(start);
            path.Add(corners[first]);
            if (first != last) path.Add(corners[last]);
            path.Add(end);
            return true;
        }

        // A cursor step can end between two floor exports. Only fill the strip directly
        // between facing edges of a connected, unlocked room and bridge.
        private bool PassageFloor(WorldStateNavigation native, FixVec2 point)
        {
            var generation = _world.GetWorldGenerationDBRo();
            bool Floor(EntityHandle id, out FixVec2 floor)
            {
                floor = default;
                if (!native.RegisteredNavMeshInstances.TryGetValue(id, out var mesh) || !mesh.IsEnabled
                    || !generation.GetChunkIsUnlocked(id)
                    || !Query(native, mesh).GetLocation(point.ToFixVec3(), Fix.One, out var nearest)) return false;
                floor = nearest.ToFixVec2();
                return (floor - point).GetMagnitude() <= Fix.One;
            }

            foreach (var source in generation.GetActiveStageChunks())
            foreach (var bridge in generation.GetOutgoingBridgesForChunk(source))
            {
                if (!Floor(bridge.GetChunkHandle(), out var edge)) continue;
                var direction = bridge.GetDirection();
                bool horizontal = direction == StageWalkDirection.East || direction == StageWalkDirection.West;
                bool Between(EntityHandle room)
                {
                    if (!Floor(room, out var other) || (edge - other).GetMagnitude() > Fix.One) return false;
                    var a = edge - point;
                    var b = other - point;
                    var tolerance = .002f.ToFix();
                    return horizontal
                        ? FixMath.Abs(a.Y) <= tolerance && FixMath.Abs(b.Y) <= tolerance && a.X * b.X <= Fix.Zero
                        : FixMath.Abs(a.X) <= tolerance && FixMath.Abs(b.X) <= tolerance && a.Y * b.Y <= Fix.Zero;
                }
                if (Between(source)) return true;
                foreach (var target in generation.GetOutgoingChunksForChunk(source))
                    if (target.GetDirection() == direction && Between(target.GetChunkHandle())) return true;
            }
            return false;
        }

        internal bool CursorFloor(FixVec2 p) => OnMesh(p)
            || (_navigation is WorldStateNavigation native && PassageFloor(native, p));

        // Return the last verified sample so clipping a long wall-tone ray only needs
        // to refine its final interval. Walking still requires real floor at both ends.
        internal bool CursorLink(FixVec2 a, FixVec2 b, out FixVec2 last)
        {
            last = a;
            if (!(_navigation is WorldStateNavigation native)) return SurfaceLink(a, b);
            var tolerance = .001f.ToFix();
            bool onFloor = LocateFloor(a, out var previous, out var from, tolerance);
            if (!onFloor && !PassageFloor(native, a)) return false;
            if (onFloor && LocateFloor(b, out var end, out var to, tolerance) && previous.NavMeshId == end.NavMeshId)
            {
                var direct = new DtRaycastResult();
                previous.Raycast(NavQuerySettings.Default, from.ToFixVec3(), b.ToFixVec3(), ref direct);
                if (!direct.Hit) return true;
            }
            int steps = Math.Max(1, (int)Math.Ceiling((b - a).GetMagnitude().ToFloat() / .05f));
            for (int i = 1; i <= steps; i++)
            {
                var p = a + (b - a) * Fix.Ratio(i, steps);
                bool found = LocateFloor(p, out var query, out var floor, tolerance);
                if (!found && !PassageFloor(native, p)) return false;
                if (found && onFloor && previous.NavMeshId == query.NavMeshId)
                {
                    var hit = new DtRaycastResult();
                    query.Raycast(NavQuerySettings.Default, from.ToFixVec3(), p.ToFixVec3(), ref hit);
                    if (hit.Hit && !PassageFloor(native, p)) return false;
                }
                last = p;
                onFloor = found;
                previous = query;
                from = floor;
            }
            return true;
        }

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
                bool gap = false;
                if (!Locate(a, out var prevQuery)) return false;
                for (int i = 1; i <= steps; i++)
                {
                    var point = a + (b - a) * Fix.Ratio(i, steps);
                    if (!LocateFloor(point, out var query, out var floor, (i < steps ? .001f : .02f).ToFix()))
                    {
                        if (i == steps || (point - previous).GetMagnitude() > Fix.One) return false;
                        gap = true;
                        continue;
                    }
                    // A rounded sample can sit just outside a bridge lip. Raycast
                    // between actual floor samples, preserving the requested endpoints.
                    if (i < steps) point = floor;
                    if (gap && !BridgeSeam(previous, point)) return false;
                    gap = false;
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

        public void Dispose()
        {
            foreach (var query in _queries.Values) query.Dispose();
        }
    }
}
