using System;
using System.Globalization;

namespace InkboundAccess.Buffers
{
    // Engine-independent values shared by readouts and regression checks.
    internal static class BufferValues
    {
        // Native Movement stat GUID. Ten Movement points equal one meter of movement radius.
        internal const string MovementStat = "h9srdbWs";
        internal static double MovementMeters(double stat) => Math.Max(0, stat / 10.0);
        internal static double MovementRemaining(double radius, double displacement) => Math.Max(0, radius - displacement);
        internal static string Number(double value) => value.ToString("0.#", CultureInfo.CurrentCulture);
        internal static double Bearing(double x, double z) => (Math.Atan2(x, z) * 180 / Math.PI + 360) % 360;
    }
}
