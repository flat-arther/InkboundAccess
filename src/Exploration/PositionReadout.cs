using BepInEx.Configuration;
using FixedPointy;

namespace InkboundAccess.Exploration
{
    internal static class PositionReadout
    {
        private static ConfigEntry<PositionReadoutFormat> _format;
        private static ConfigEntry<bool> _shortenDirections;

        internal static void Initialize(ConfigFile config)
        {
            _format = config.Bind("Navigation", "PositionReadoutFormat", PositionReadoutFormat.Compass,
                "Read positions as a compass direction and straight-line distance, or as separate cardinal offsets in meters.");
            _shortenDirections = config.Bind("Navigation", "ShortenDirections", true,
                "Use compass abbreviations such as N and SW in navigation readouts.");
        }

        internal static string Describe(double dx, double dz) =>
            Spatial.RelativePosition(dx, dz, _format.Value, _shortenDirections.Value);

        internal static string Describe(FixVec2 delta) => Describe(delta.X.ToFloat(), delta.Y.ToFloat());

        internal static string Direction(double dx, double dz) => Spatial.Direction(dx, dz, _shortenDirections.Value);
    }
}
