using System;
using System.Globalization;
using InkboundAccess.Localization;

namespace InkboundAccess.Exploration
{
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

        internal static string RelativePosition(double dx, double dz, bool coordinates, bool shortened)
        {
            if (coordinates)
            {
                double x = Math.Round(dx, 1, MidpointRounding.AwayFromZero);
                double y = Math.Round(dz, 1, MidpointRounding.AwayFromZero);
                if (x == 0 && y == 0) return Loc.T("scanner.here");
                return Loc.T("scanner.relative_coordinates", new { x = FormatCoordinate(x), y = FormatCoordinate(y) });
            }

            double distance = Distance(dx, dz);
            if (distance < 0.05) return Loc.T("scanner.here");
            return Loc.T("scanner.target_position", new { distance = Meters(distance), direction = Direction(dx, dz, shortened) });
        }

        private static string FormatCoordinate(double value) =>
            (value == 0 ? 0 : value).ToString("0.#", CultureInfo.CurrentCulture);

        // Preserve sub-meter distances: never round a nearby object down to zero meters.
        public static string Meters(double distance)
        {
            if (distance > 0 && distance < 0.1) return Loc.T("scanner.less_than_tenth_meter");
            return Loc.T("scanner.meters", new { distance = distance.ToString("0.0", CultureInfo.CurrentCulture) });
        }
    }
}
