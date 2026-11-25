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
                "Use cardinal offsets for grid aiming only, for all relative position readouts, or turn them off.");
            _shortenDirections = config.Bind("Navigation", "ShortenDirections", true,
                "Use compass abbreviations such as N and SW in navigation readouts.");
        }

        internal static string Describe(double dx, double dz, bool gridAiming = false)
        {
            var mode = _cardinalDirections.Value;
            bool cardinalOffsets = mode == CardinalDirectionsMode.Always
                || (mode == CardinalDirectionsMode.GridAimingOnly && gridAiming);
            return Spatial.RelativePosition(dx, dz, cardinalOffsets, _shortenDirections.Value);
        }

        internal static string Describe(FixVec2 delta, bool gridAiming = false) =>
            Describe(delta.X.ToFloat(), delta.Y.ToFloat(), gridAiming);

        internal static string Direction(double dx, double dz) => Spatial.Direction(dx, dz, _shortenDirections.Value);
    }
}
