using Point = InkboundAccess.Exploration.ZoneBoundary.Point;

namespace InkboundAccess.Exploration
{
    // Room numbers come from the native run-wide layer counter, not scanner visit order.
    internal static class PassageDestination
    {
        internal static int RoomNumber(int layer) => layer < 0 ? 0 : layer + 1;

        internal static int Resolve(int source, int destination, int current, double? bridgeProgress)
        {
            if (source <= 0 || destination <= source) return 0;
            if (current == source) return destination;
            if (current == destination) return source;
            // On the bridge, positive progress is the destination half of the connection.
            if (current == 0 && bridgeProgress.HasValue) return bridgeProgress.Value > 0 ? source : destination;
            return 0;
        }

        internal readonly struct AudioEnds
        {
            internal readonly Point? Start, End;
            internal readonly Point Beacon;

            // The player selects the audible ends. Cursor follow only changes the listener.
            internal AudioEnds(Point min, Point max, int east, int north, bool onBridge, bool atTarget, bool back)
            {
                var center = (min + max) * .5;
                var offset = new Point((max.X - min.X) * east * .5, (max.Z - min.Z) * north * .5);
                var start = center - offset;
                var end = center + offset;
                Start = onBridge || !atTarget ? start : (Point?)null;
                End = onBridge || atTarget ? end : (Point?)null;
                Beacon = (onBridge ? !back : atTarget) ? end : start;
            }
        }

        internal static int Owner(int entity, System.Collections.Generic.IEnumerable<int> chunks)
        {
            int owner = -1;
            foreach (int chunk in chunks)
                if (chunk <= entity && chunk > owner) owner = chunk;
            return owner;
        }
    }
}
