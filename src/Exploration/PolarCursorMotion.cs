using System;

namespace InkboundAccess.Exploration
{
    internal enum CursorStep { Normal, Fine, Precise }

    // Fixed polar steps about the casting origin; retain the line's heading at zero radius.
    internal sealed class PolarCursorMotion
    {
        internal const double TurnStep = Math.PI / 6;
        internal const double DistanceStep = 1;
        internal const double FineTurnStep = Math.PI / 36;
        internal const double FineDistanceStep = .5;
        internal const double PreciseTurnStep = Math.PI / 180;
        internal const double PreciseDistanceStep = .1;
        private double _heading;
        internal double X { get; private set; }
        internal double Z { get; private set; }
        internal double Heading => _heading;

        internal bool Step(double turn, double outward, double originX, double originZ, CursorStep step,
            double minRadius = 0, double maxRadius = double.PositiveInfinity)
        {
            double turnStep = step == CursorStep.Precise ? PreciseTurnStep : step == CursorStep.Fine ? FineTurnStep : TurnStep;
            double distanceStep = step == CursorStep.Precise ? PreciseDistanceStep
                : step == CursorStep.Fine ? FineDistanceStep : DistanceStep;
            double oldX = X, oldZ = Z, oldHeading = _heading;
            double dx = X - originX, dz = Z - originZ;
            double radius = Math.Sqrt(dx * dx + dz * dz);
            if (radius > .00001) _heading = Math.Atan2(dx, dz);
            _heading += turn * turnStep;
            _heading = Math.Atan2(Math.Sin(_heading), Math.Cos(_heading));
            radius = Math.Max(minRadius, Math.Min(maxRadius, radius + outward * distanceStep));
            X = originX + Math.Sin(_heading) * radius;
            Z = originZ + Math.Cos(_heading) * radius;
            return X != oldX || Z != oldZ || _heading != oldHeading;
        }

        internal void Reset(double x, double z)
        {
            X = x; Z = z;
        }

        internal void Constrain(double originX, double originZ,
            double minRadius = 0, double maxRadius = double.PositiveInfinity)
        {
            double dx = X - originX, dz = Z - originZ;
            double radius = Math.Sqrt(dx * dx + dz * dz);
            if (radius > .00001) _heading = Math.Atan2(dx, dz);
            if (radius >= minRadius && radius <= maxRadius) return;
            radius = Math.Max(minRadius, Math.Min(maxRadius, radius));
            X = originX + Math.Sin(_heading) * radius;
            Z = originZ + Math.Cos(_heading) * radius;
        }

        internal void RelativeDirection(double sideways, double forward, out double x, out double z)
        {
            x = Math.Sin(_heading) * forward + Math.Cos(_heading) * sideways;
            z = Math.Cos(_heading) * forward - Math.Sin(_heading) * sideways;
        }

    }
}
