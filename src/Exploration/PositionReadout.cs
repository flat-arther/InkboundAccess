using BepInEx.Configuration;
using FixedPointy;

namespace InkboundAccess.Exploration
{
    internal enum CardinalDirectionsMode { Off, GridAimingOnly, Always }

    internal static class PositionReadout
    {
        private static ConfigEntry<CardinalDirectionsMode> _cardinalDirections;
        private static ConfigEntry<bool> _shortenDirections;

        internal static void Initialize(ConfigFile config)
        {
            _cardinalDirections = config.Bind("Navigation", "CardinalDirections", CardinalDirectionsMode.GridAimingOnly,
                "Use cardinal offsets for relative position readouts only while grid aiming, always, or never.");
            _shortenDirections = config.Bind("Navigation", "ShortenDirections", true,
                "Use compass abbreviations such as N and SW in navigation readouts.");
        }

        // Every relative position shares one format, so scanner, hazard and cursor readouts stay comparable while aiming.
        internal static string Describe(double dx, double dz) =>
            Describe(dx, dz, NavigationCursor.Aiming && !NavigationCursor.PolarMode);

        private static string Describe(double dx, double dz, bool gridAiming)
        {
            var mode = _cardinalDirections.Value;
            bool cardinalOffsets = mode == CardinalDirectionsMode.Always
                || (mode == CardinalDirectionsMode.GridAimingOnly && gridAiming);
            return Spatial.RelativePosition(dx, dz, cardinalOffsets, _shortenDirections.Value);
        }

        internal static string Describe(FixVec2 delta) =>
            Describe(delta.X.ToFloat(), delta.Y.ToFloat());

        internal static string Direction(double dx, double dz) => Spatial.Direction(dx, dz, _shortenDirections.Value);
    }
}
