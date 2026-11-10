using System;

namespace InkboundAccess.Exploration
{
    // World-space motion, independent of keyboard repeat, Unity frame rate, and screen pixels.
    internal sealed class CursorMotion
    {
        internal const double Speed = 4;
        internal const double SmoothingSeconds = .06;
        private double _targetX, _targetZ;
        internal double X { get; private set; }
        internal double Z { get; private set; }

        internal void Reset(double x, double z) { X = _targetX = x; Z = _targetZ = z; }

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

        internal void Advance(double x, double z, double seconds, double speedScale = 1)
        {
            double magnitude = Math.Sqrt(x * x + z * z);
            if (magnitude == 0) { Reset(X, Z); return; }
            if (seconds <= 0) return;
            double vx = x / magnitude * Speed * speedScale, vz = z / magnitude * Speed * speedScale;
            double decay = Math.Exp(-seconds / SmoothingSeconds);
            // Exact exponential interpolation toward a linearly moving target. Unlike fixed
            // per-frame Lerp factors this gives the same trajectory at different frame rates.
            X = _targetX + vx * (seconds - SmoothingSeconds) + (X - _targetX + vx * SmoothingSeconds) * decay;
            Z = _targetZ + vz * (seconds - SmoothingSeconds) + (Z - _targetZ + vz * SmoothingSeconds) * decay;
            _targetX += vx * seconds; _targetZ += vz * seconds;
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
