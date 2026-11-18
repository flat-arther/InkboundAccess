using System;
using System.Globalization;
using InkboundAccess.Localization;

namespace InkboundAccess.Exploration
{
    internal enum PositionReadoutFormat { Compass, CardinalOffsets }

    // WorldEngine uses a horizontal FixVec2 in meters. Its Y maps to Unity Z without scaling.
    // Forward (+Z) is north; right (+X) is east, independent of camera or character rotation.
    internal static class Spatial
    {
        private static readonly string[] Directions =
            { "north", "northeast", "east", "southeast", "south", "southwest", "west", "northwest" };

        public static double Distance(double dx, double dz) => Math.Sqrt(dx * dx + dz * dz);
        public static string Direction(double dx, double dz, bool shortened = false)
        {
            if (Distance(dx, dz) < 0.05) return Loc.T("scanner.here");
            double degrees = Math.Atan2(dx, dz) * 180 / Math.PI;
            int octant = (int)Math.Floor((degrees + 360 + 22.5) / 45) % 8;
            return DirectionName(octant, shortened);
        }

        private static string DirectionName(int octant, bool shortened) =>
            Loc.T((shortened ? "scanner.direction_short." : "scanner.direction.") + Directions[octant]);

        internal static string RelativePosition(double dx, double dz, PositionReadoutFormat format, bool shortened)
        {
            double distance = Distance(dx, dz);
            if (distance < 0.05) return Loc.T("scanner.here");
            if (format == PositionReadoutFormat.Compass)
                return Loc.T("scanner.target_position", new { distance = Meters(distance), direction = Direction(dx, dz, shortened) });

            string northSouth = AxisOffset(dz, 0, 4, shortened);
            string eastWest = AxisOffset(dx, 2, 6, shortened);
            if (northSouth == null) return eastWest ?? Loc.T("scanner.here");
            if (eastWest == null) return northSouth;
            return Loc.T("scanner.cardinal_offsets", new { northSouth, eastWest });
        }

        private static string AxisOffset(double delta, int positive, int negative, bool shortened)
        {
            double magnitude = Math.Round(Math.Abs(delta), 1, MidpointRounding.AwayFromZero);
            if (magnitude == 0) return null;
            return Loc.T("scanner.axis_offset", new
            {
                distance = magnitude.ToString("0.#", CultureInfo.CurrentCulture),
                direction = DirectionName(delta < 0 ? negative : positive, shortened),
            });
        }

        // Preserve sub-meter distances: never round a nearby object down to zero meters.
        public static string Meters(double distance)
        {
            if (distance > 0 && distance < 0.1) return Loc.T("scanner.less_than_tenth_meter");
            return Loc.T("scanner.meters", new { distance = distance.ToString("0.0", CultureInfo.CurrentCulture) });
        }
    }
}
