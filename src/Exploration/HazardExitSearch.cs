using System;
using System.Collections.Generic;
using System.Linq;
using Point = InkboundAccess.Exploration.ZoneBoundary.Point;

namespace InkboundAccess.Exploration
{
    // Bounded one-meter survey, like Grimdark. Native navigation supplies point eligibility only.
    // Only copied grid identities and points survive a search; no native state is retained.
    internal sealed class HazardExitSearch
    {
        internal sealed class Exit
        {
            internal HashSet<Cell> Cells;
            internal Cell Entry;
            internal Point Destination;
            internal double Distance;
        }

        internal readonly struct Cell : IEquatable<Cell>
        {
            internal readonly int X, Z;
            internal Cell(int x, int z) { X = x; Z = z; }
            internal Point Point => new Point(X, Z);
            public bool Equals(Cell other) => X == other.X && Z == other.Z;
            public override bool Equals(object obj) => obj is Cell other && Equals(other);
            public override int GetHashCode() => unchecked(X * 397 ^ Z);
        }

        internal readonly List<Exit> Exits = new List<Exit>();
        private static readonly Cell[] Steps = { new Cell(1, 0), new Cell(0, 1), new Cell(-1, 0), new Cell(0, -1) };
        internal void Clear() => Exits.Clear();

        internal void Update(HazardField field, Point origin, double radius,
            Func<Point, bool> allowed)
        {
            radius = Math.Min(15, Math.Max(1, radius));
            var kinds = new Dictionary<Cell, int>(); // 0 wall, 1 danger, 2 clear
            var walks = new Dictionary<Cell, double>();
            var exits = new List<Cell>();
            var queue = new Queue<Cell>();
            int Kind(Cell c)
            {
                if (kinds.TryGetValue(c, out var value)) return value;
                var p = c.Point;
                value = ZoneBoundary.Length(p - origin) > radius || !allowed(p) ? 0 : field.Contains(p) ? 1 : 2;
                kinds.Add(c, value); return value;
            }
            // Seed surrounding grid vertices without obstacle or route checks. The listener
            // must still be on-mesh and within movement limits.
            if (!allowed(origin)) { Clear(); return; }
            int ox = (int)Math.Floor(origin.X), oz = (int)Math.Floor(origin.Z);
            for (int x = ox; x <= ox + 1; x++)
                for (int z = oz; z <= oz + 1; z++)
                {
                    var c = new Cell(x, z);
                    if (Kind(c) == 0) continue;
                    walks[c] = ZoneBoundary.Length(c.Point - origin);
                    if (Kind(c) == 1) queue.Enqueue(c); else exits.Add(c);
                }
            while (queue.Count > 0)
            {
                var c = queue.Dequeue();
                foreach (var step in Steps)
                {
                    var n = new Cell(c.X + step.X, c.Z + step.Z);
                    if (walks.ContainsKey(n) || Kind(n) == 0) continue;
                    walks[n] = walks[c] + 1;
                    if (Kind(n) == 1) queue.Enqueue(n); else exits.Add(n);
                }
            }

            var labels = new Dictionary<Cell, int>();
            var fresh = new List<Exit>();
            foreach (var seed in exits)
            {
                if (labels.ContainsKey(seed)) continue;
                var island = new Exit { Cells = new HashSet<Cell>(), Entry = seed, Distance = walks[seed] };
                int id = fresh.Count; fresh.Add(island); labels[seed] = id; queue.Enqueue(seed);
                while (queue.Count > 0)
                {
                    var c = queue.Dequeue(); island.Cells.Add(c);
                    if (walks.TryGetValue(c, out double walk) && walk < island.Distance)
                    { island.Entry = c; island.Distance = walk; }
                    foreach (var step in Steps)
                    {
                        var n = new Cell(c.X + step.X, c.Z + step.Z);
                        if (labels.ContainsKey(n) || Kind(n) != 2
                            || !field.ClearSegment(c.Point, n.Point)) continue;
                        labels[n] = id; queue.Enqueue(n);
                    }
                }
            }
            // Preserve island slots and entries while they remain competitive. Clear areas
            // separated by even a thin marked strip cannot merge across sampled clean cells.
            var ordered = new List<Exit>();
            foreach (var old in Exits)
            {
                var current = fresh.FirstOrDefault(e => e.Cells.Overlaps(old.Cells));
                if (current == null) continue;
                if (current.Cells.Contains(old.Entry) && walks.TryGetValue(old.Entry, out double walk)
                    && walk <= current.Distance + 1)
                { current.Entry = old.Entry; current.Distance = walk; }
                ordered.Add(current); fresh.Remove(current);
            }
            ordered.AddRange(fresh.OrderBy(e => e.Distance));
            for (int i = 1; i < ordered.Count; i++)
                for (int j = i; j > 0 && ordered[j].Distance + 2 < ordered[j - 1].Distance; j--)
                { var swap = ordered[j]; ordered[j] = ordered[j - 1]; ordered[j - 1] = swap; }
            Exits.Clear();
            foreach (var exit in ordered.Take(4))
            {
                exit.Destination = exit.Entry.Point;
                Exits.Add(exit);
            }
        }
    }
}
