using System;
using System.Collections.Generic;
using FixedPointy;
using ShinyShoe;
using ShinyShoe.Ares;
using ShinyShoe.Ares.Navigation;
using Volatile;
using Point = InkboundAccess.Exploration.ZoneBoundary.Point;

namespace InkboundAccess.Exploration
{
    // Short-lived, read-only native query scope. Never moves a collision body or spends movement.
    internal sealed class HazardNavigation : IDisposable
    {
        private readonly ShinyShoe.Ares.Navigation.WorldStateNavigation.IReadonly _navigation;
        private readonly VoltWorld _physics;
        private readonly VoltBody _body;
        private readonly FixVec2 _anchor, _arena, _actual;
        private readonly Fix _movementRadius, _maxMovementRadius, _fenceRadius, _bodyRadius;
        private readonly bool _canMove;
        private readonly Dictionary<int, NavigationQuery> _queries = new Dictionary<int, NavigationQuery>();

        internal HazardNavigation(WorldState.IReadonly world, EntityHandle local, EntityHandle zone)
            : this(world, local, zone, WorldModel.Application.GetWorldClientRo().GetNavigationRo()) { }

        internal HazardNavigation(WorldState.IReadonly world, EntityHandle local, EntityHandle zone,
            ShinyShoe.Ares.Navigation.WorldStateNavigation.IReadonly navigation)
        {
            _navigation = navigation;
            _physics = ((WorldStatePhysics)world.GetPhysicsRo()).physicsSystemImpl;
            _physics.TryGetCollisionBodyForEntity(local, out _body);
            _bodyRadius = world.GetPhysicsRo().GetEntityCollisionRadius(local);
            var units = world.GetUnitCombatDBRo();
            _canMove = _body != null && WorldEngineHelper.EvalMovementAllowed(world, local, units.GetMovementContext(local));
            WorldEngineHelper.CalculateMaxMovementRadiusForPlayer(local, units, out var radius, out var unused);
            _maxMovementRadius = radius;
            _movementRadius = FixMath.Max(Fix.Zero, radius - .11f.ToFix());
            _anchor = units.GetLastWorldPositionInCombat(local);
            _actual = world.GetWorldBoardDBRo().GetEntityPosition(local);
            _arena = world.GetWorldBoardDBRo().GetEntityPosition(zone);
            _fenceRadius = FixMath.Max(Fix.Zero, world.GetCombatZoneDBRo().GetFenceRadius(zone) - .11f.ToFix());
        }

        private static FixVec2 Fixed(Point p) => new FixVec2(((float)p.X).ToFix(), ((float)p.Z).ToFix());

        internal bool Allowed(Point point)
        {
            if (!_canMove) return false;
            var p = Fixed(point);
            // A real character at the native movement boundary may still move inward.
            // Exempt only that starting point from the conservative planning margin.
            if ((p - _actual).GetMagnitude() < .01f.ToFix() && OnMesh(point)) return true;
            return (p - _anchor).GetMagnitude() <= _movementRadius && (p - _arena).GetMagnitude() < _fenceRadius
                && OnMesh(point);
        }

        internal bool AllowedAfterCommit(Point point, Point origin)
        {
            if (!_canMove) return false;
            var center = Fixed(origin);
            var p = Fixed(point);
            // Match native binding/pickup movement commitment: floor displacement to tenths.
            var spent = FixMath.Floor((center - _anchor).GetMagnitude() * 10) / (Fix)10;
            var remaining = FixMath.Max(Fix.Zero, _maxMovementRadius - spent - .11f.ToFix());
            if ((p - center).GetMagnitude() < .01f.ToFix() && OnMesh(point)) return true;
            return (p - center).GetMagnitude() <= remaining && (p - _arena).GetMagnitude() < _fenceRadius
                && OnMesh(point);
        }

        internal bool OnMesh(Point point)
        {
            var p = Fixed(point);
            return _body != null && OnMesh(p);
        }

        private bool TryQuery(FixVec2 p, out NavigationQuery query)
        {
            query = default;
            if (!(_navigation is WorldStateNavigation native)
                || !native.TryGetNavMeshWithPointInBounds(p, out var mesh)) return false;
            if (!_queries.TryGetValue(mesh.NavMeshId, out query))
            {
                query = new NavigationQuery(mesh, 10, native.worldStateNavigationHandle);
                _queries.Add(mesh.NavMeshId, query);
            }
            return true;
        }

        private bool OnMesh(FixVec2 p)
        {
            if (_navigation is WorldStateNavigation)
                return TryQuery(p, out var query) && query.GetLocation(p.ToFixVec3(), .1f.ToFix(), out var nearest)
                    && (nearest.ToFixVec2() - p).GetMagnitude() <= .03f.ToFix();
            return _navigation.GetClosestPointOnNavMesh(p, .1f.ToFix(), out var fallback)
                && (fallback - p).GetMagnitude() <= .03f.ToFix();
        }

        internal bool Link(Point start, Point end)
        {
            if (_body == null) return false;
            var a = Fixed(start); var b = Fixed(end);
            var delta = b - a;
            if (delta.GetMagnitude() <= .001f.ToFix()) return true;
            var side = new FixVec2(-delta.Y, delta.X).Normalize() * _bodyRadius;
            // Trace the full body corridor, including both edges on the native navmesh.
            for (int i = -1; i <= 1; i++)
            {
                var offset = side * (Fix)i;
                if (!OnMesh(a + offset) || !OnMesh(b + offset)) return false;
                if (_navigation is WorldStateNavigation)
                {
                    if (!TryQuery(a + offset, out var query)) return false;
                    var hit = new DtRaycastResult();
                    query.Raycast(NavQuerySettings.Default, (a + offset).ToFixVec3(), (b + offset).ToFixVec3(), ref hit);
                    if (hit.Hit) return false;
                }
                else
                {
                    var hit = new RaycastResult();
                    _navigation.Raycast(a + offset, b + offset, ref hit);
                    if (hit.Hit) return false;
                }
            }
            return NavigationCollision.Clear(_physics, _body, _bodyRadius, a, b);
        }

        public void Dispose()
        {
            foreach (var query in _queries.Values) query.Dispose();
            _queries.Clear();
        }
    }
}
