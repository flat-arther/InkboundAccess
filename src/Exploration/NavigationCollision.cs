using FixedPointy;
using Volatile;

namespace InkboundAccess.Exploration
{
    // Exact native shape sweeps, bypassing the cardinal-axis AABB ray rejection.
    internal static class NavigationCollision
    {
        internal static bool Clear(VoltWorld physics, VoltBody mover, Fix radius, FixVec2 a, FixVec2 b)
            => Clear(physics, mover, radius, a, b, out _);

        internal static bool Clear(VoltWorld physics, VoltBody mover, Fix radius, FixVec2 a, FixVec2 b,
            out VoltAABB obstacle)
        {
            obstacle = default;
            if (mover == null) return false;
            VoltBodyFilter filter = body => body != mover && !body.IsTrigger
                && mover.CanCollide(body) && body.CanCollide(mover);
            var delta = b - a;
            var candidates = physics.QueryCircle((a + b) * Fix.Half, radius + delta.GetMagnitude() * Fix.Half, filter);
            var ray = new VoltRayCast(a, b);
            for (int i = 0; i < candidates.Count; i++)
            {
                var body = candidates[i];
                obstacle = body.AABB;
                if (body.QueryCircle(b, radius, 0, true)) return false;
                if (delta.GetMagnitude() <= .001f.ToFix()) continue;
                var local = body.GetState(0).WorldToBodyRay(ref ray);
                for (int s = 0; s < body.shapeCount; s++)
                {
                    var hit = new VoltRayResult();
                    if (!body.shapes[s].ShapeCircleCast(ref local, radius, ref hit)) continue;
                    // A valid character may already touch a wall. Permit departure from a
                    // shallow contact, never a sweep through the obstacle to its other side.
                    var reverse = new VoltRayCast(b, a);
                    reverse = body.GetState(0).WorldToBodyRay(ref reverse);
                    var back = new VoltRayResult();
                    if (!body.shapes[s].ShapeCircleCast(ref reverse, radius, ref back)
                        || back.IsContained || back.Distance < delta.GetMagnitude() - .025f.ToFix()) return false;
                }
            }
            return true;
        }
    }
}
