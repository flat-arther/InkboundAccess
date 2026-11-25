using System.Collections.Generic;
using FixedPointy;
using ShinyShoe;
using ShinyShoe.Ares;
using UnityEngine;
using Volatile;

namespace InkboundAccess.Exploration
{
    /// <summary>
    /// The ground outline of a scanned object, relative to its anchor (the item's position), so
    /// distances and sonar measure to the nearest part of the object rather than its centre.
    /// Units use their native targeting radius, which the game's hit and range tests use; other
    /// objects copy their blocking collider. Copied values only: no native body is retained.
    /// </summary>
    internal sealed class ScanFootprint
    {
        private readonly List<Vector2> _centres = new List<Vector2>();
        private readonly List<float> _radii = new List<float>();
        private readonly List<Vector2[]> _polygons = new List<Vector2[]>();

        private bool Empty => _centres.Count == 0 && _polygons.Count == 0;

        internal static ScanFootprint Circle(float radius)
        {
            if (radius <= 0) return null;
            var footprint = new ScanFootprint();
            footprint._centres.Add(Vector2.zero);
            footprint._radii.Add(radius);
            return footprint;
        }

        /// <summary>The entity's non-trigger collider shapes, anchored at its body position.</summary>
        internal static ScanFootprint Collider(WorldState.IReadonly world, EntityHandle handle)
        {
            if (!(world.GetPhysicsRo() is WorldStatePhysics physics)
                || !physics.physicsSystemImpl.TryGetCollisionBodyForEntity(handle, out VoltBody body)
                || body == null || body.IsTrigger) return null;
            var anchor = body.Position.ToVector2();
            var footprint = new ScanFootprint();
            for (int i = 0; i < body.shapeCount; i++)
            {
                if (body.shapes[i] is VoltCircle circle && circle.radius > Fix.Zero)
                {
                    footprint._centres.Add(circle.worldSpaceOrigin.ToVector2() - anchor);
                    footprint._radii.Add(circle.radius.ToFloat());
                }
                else if (body.shapes[i] is VoltPolygon polygon && polygon.countWorld >= 3)
                {
                    var points = new Vector2[polygon.countWorld];
                    for (int v = 0; v < points.Length; v++) points[v] = polygon.worldVertices[v].ToVector2() - anchor;
                    footprint._polygons.Add(points);
                }
            }
            return footprint.Empty ? null : footprint;
        }

        /// <summary>The closest point of the outline to <paramref name="local"/>; the point itself when inside.</summary>
        internal Vector2 Nearest(Vector2 local)
        {
            var best = local;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < _centres.Count; i++)
            {
                var offset = local - _centres[i];
                float length = offset.magnitude;
                if (length <= _radii[i]) return local;
                var candidate = _centres[i] + offset / length * _radii[i];
                Keep(candidate, local, ref best, ref bestDistance);
            }
            foreach (var polygon in _polygons)
            {
                if (Inside(polygon, local)) return local;
                for (int i = 0; i < polygon.Length; i++)
                    Keep(OnSegment(polygon[i], polygon[(i + 1) % polygon.Length], local), local, ref best, ref bestDistance);
            }
            return best;
        }

        private static void Keep(Vector2 candidate, Vector2 local, ref Vector2 best, ref float bestDistance)
        {
            float distance = (candidate - local).sqrMagnitude;
            if (distance < bestDistance) { best = candidate; bestDistance = distance; }
        }

        private static Vector2 OnSegment(Vector2 a, Vector2 b, Vector2 point)
        {
            var edge = b - a;
            float length = edge.sqrMagnitude;
            if (length <= 1e-12f) return a;
            return a + edge * Mathf.Clamp01(Vector2.Dot(point - a, edge) / length);
        }

        // Volt polygons are convex; accept either winding.
        private static bool Inside(Vector2[] polygon, Vector2 point)
        {
            bool positive = false, negative = false;
            for (int i = 0; i < polygon.Length; i++)
            {
                var a = polygon[i];
                var b = polygon[(i + 1) % polygon.Length];
                float cross = (b.x - a.x) * (point.y - a.y) - (b.y - a.y) * (point.x - a.x);
                if (cross > 0) positive = true;
                else if (cross < 0) negative = true;
                if (positive && negative) return false;
            }
            return true;
        }
    }
}
