using System;

namespace InkboundAccess.Exploration
{
    internal static class CursorMotion
    {
        internal static void GridOffset(int direction, bool fine, out float x, out float z)
        {
            float step = fine ? .1f : .5f;
            x = direction == 3 ? step : direction == 2 ? -step : 0;
            z = direction == 0 ? step : direction == 1 ? -step : 0;
        }

        internal static bool ClampRadius(ref double x, ref double z, double originX, double originZ,
            double min, double max, double heading)
        {
            double dx = x - originX, dz = z - originZ;
            double radius = Math.Sqrt(dx * dx + dz * dz);
            double clamped = Math.Max(min, Math.Min(max, radius));
            if (clamped == radius) return false;
            if (radius > .00001) heading = Math.Atan2(dx, dz);
            x = originX + Math.Sin(heading) * clamped;
            z = originZ + Math.Cos(heading) * clamped;
            return true;
        }

        internal static bool CircleEntry(double ax, double az, double bx, double bz,
            double cx, double cz, double radius, out double fraction)
        {
            fraction = 0;
            double ox = ax - cx, oz = az - cz;
            double c = ox * ox + oz * oz - radius * radius;
            if (c <= 0) return true;
            double dx = bx - ax, dz = bz - az, a = dx * dx + dz * dz;
            if (a == 0) return false;
            double b = ox * dx + oz * dz;
            double discriminant = b * b - a * c;
            if (discriminant < 0) return false;
            fraction = (-b - Math.Sqrt(discriminant)) / a;
            return fraction >= 0 && fraction <= 1;
        }
    }
}
