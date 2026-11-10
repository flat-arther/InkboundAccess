using System;
using System.Globalization;

namespace InkboundAccess.Buffers
{
    // Engine-independent values shared by readouts and regression checks.
    internal static class BufferValues
    {
        internal static double MovementRemaining(double radius, double displacement) => Math.Max(0, radius - displacement);
        internal static string Number(double value) => value.ToString("0.#", CultureInfo.CurrentCulture);
        internal static double Bearing(double x, double z) => (Math.Atan2(x, z) * 180 / Math.PI + 360) % 360;
    }
}
