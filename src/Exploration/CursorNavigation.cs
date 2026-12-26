using FixedPointy;

namespace InkboundAccess.Exploration
{
    internal static class CursorNavigation
    {
        // Test the entire segment, not just its endpoint: long steps
        // can otherwise land on valid floor on the far side of a wall or gap.
        internal static FixVec2 Clip(TravelNavigation navigation, FixVec2 start, FixVec2 end)
        {
            if (start == end || navigation.CursorLink(start, end, out var last)) return end;
            start = last;
            var delta = end - start;
            Fix low = Fix.Zero, high = Fix.One;
            for (int i = 0; i < 16 && (delta * (high - low)).GetMagnitude() > .001f.ToFix(); i++)
            {
                var middle = (low + high) * Fix.Half;
                if (navigation.CursorLink(start, start + delta * middle, out _)) low = middle;
                else high = middle;
            }
            return start + delta * low;
        }
    }
}
