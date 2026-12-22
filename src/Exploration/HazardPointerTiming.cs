using System;

namespace InkboundAccess.Exploration
{
    internal static class HazardPointerTiming
    {
        internal static float Next(float now, float due, float period, float pitch, bool warning)
        {
            // Keep small frame delays from accumulating. After a stall start a fresh beat.
            float late = now - due;
            float start = due > 0 && late >= 0 && late <= .025f ? due : now;
            float duration = warning ? .22f / pitch + .025f : .09f / pitch;
            return Math.Max(start + period, now + duration);
        }
    }
}
