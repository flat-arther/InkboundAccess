using System;
using System.Collections.Generic;

namespace InkboundAccess.Exploration
{
    // Grimdark's per-entity phase grids, logarithmic cadence and bounded same-category staggering.
    internal sealed class SonarField
    {
        internal struct Candidate
        {
            internal int Id;
            internal string Cue, Group;
            internal double Distance, Range;
            internal string Kind => Group ?? Cue;
        }
        private sealed class Slot { internal double Due, Seen; internal Candidate Item; }
        internal double NearPeriod = .5, FarPeriod = 1.6;
        internal double Grace = 1.5, Gap = .04;
        private Dictionary<int, Slot> _slots = new Dictionary<int, Slot>();
        private readonly List<int> _fired = new List<int>();

        internal double PeriodFor(double distance)
        {
            double d = Math.Max(2, Math.Min(25, distance));
            double u = Math.Log(d / 2) / Math.Log(25d / 2);
            return Math.Max(.01, NearPeriod + u * (Math.Max(NearPeriod, FarPeriod) - NearPeriod));
        }

        private static double Phase(int id)
        {
            unchecked
            {
                uint h = (uint)id * 2654435761u; h ^= h >> 15; h *= 2246822519u; h ^= h >> 13;
                return (h & 0xffffffu) / (double)0x1000000u;
            }
        }

        private double PushClear(double due, Candidate item, Dictionary<int, Slot> keep)
        {
            if (Gap <= 0) return due;
            for (int pass = 0; pass < 16; pass++)
            {
                bool moved = false;
                foreach (var entry in keep)
                    if (entry.Key != item.Id && entry.Value.Item.Kind == item.Kind && Math.Abs(entry.Value.Due - due) < Gap)
                    { due = entry.Value.Due + Gap; moved = true; }
                foreach (var entry in _slots)
                    if (entry.Key != item.Id && !keep.ContainsKey(entry.Key) && entry.Value.Item.Kind == item.Kind
                        && Math.Abs(entry.Value.Due - due) < Gap)
                    { due = entry.Value.Due + Gap; moved = true; }
                if (!moved) break;
            }
            return due;
        }

        internal List<int> Update(List<Candidate> items, double now)
        {
            _fired.Clear();
            var keep = new Dictionary<int, Slot>();
            foreach (var item in items)
            {
                double period = PeriodFor(item.Distance);
                double due;
                if (!_slots.TryGetValue(item.Id, out var slot))
                    due = PushClear(now + Phase(item.Id) * period, item, keep);
                else
                {
                    due = slot.Due;
                    if (now >= due)
                    {
                        _fired.Add(item.Id);
                        due += (Math.Floor((now - due) / period) + 1) * period;
                        due = PushClear(due, item, keep);
                    }
                }
                keep[item.Id] = new Slot { Item = item, Seen = now, Due = due };
            }
            foreach (var entry in _slots)
                if (!keep.ContainsKey(entry.Key) && now - entry.Value.Seen <= Grace) keep.Add(entry.Key, entry.Value);
            _slots = keep;
            return _fired;
        }

        internal void Played(int id, string cue, double distance, double range, double now, string group = null)
        {
            var item = new Candidate { Id = id, Cue = cue, Group = group, Distance = distance, Range = range };
            _slots[id] = new Slot { Item = item, Seen = now,
                Due = PushClear(now + PeriodFor(distance), item, new Dictionary<int, Slot>()) };
        }

        internal void Reset() { _slots.Clear(); _fired.Clear(); }
    }
}
