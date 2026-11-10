using System;
using System.Collections.Generic;

namespace InkboundAccess.Exploration
{
    // Engine-free pulse scheduler: stable entity phases, actual same-cue spacing, no catch-up bursts.
    internal sealed class SonarField
    {
        internal struct Candidate { internal int Id; internal string Cue; internal double Distance; }
        private sealed class Slot { internal double Due, Seen; internal Candidate Item; }
        internal double NearPeriod = .5, FarPeriod = 1.6, NearDistance = 1, FarDistance = 25;
        internal double Grace = 1.5, Gap = .06;
        private readonly Dictionary<int, Slot> _slots = new Dictionary<int, Slot>();
        private readonly Dictionary<string, double> _lastCue = new Dictionary<string, double>();
        private readonly List<Slot> _due = new List<Slot>();
        private readonly List<int> _remove = new List<int>();
        private readonly List<int> _fired = new List<int>();

        internal double PeriodFor(double distance)
        {
            double lo = Math.Max(.01, NearDistance), hi = Math.Max(lo + .01, FarDistance);
            double u = Math.Log(Math.Max(lo, Math.Min(hi, distance)) / lo) / Math.Log(hi / lo);
            return Math.Max(.05, NearPeriod) + u * (Math.Max(NearPeriod, FarPeriod) - Math.Max(.05, NearPeriod));
        }

        private static double Phase(int id)
        {
            unchecked
            {
                uint h = (uint)id * 2654435761u; h ^= h >> 15; h *= 2246822519u; h ^= h >> 13;
                return (h & 0xffffffu) / (double)0x1000000u;
            }
        }

        internal List<int> Update(List<Candidate> items, double now)
        {
            _fired.Clear(); _due.Clear(); _remove.Clear();
            foreach (var item in items)
            {
                if (!_slots.TryGetValue(item.Id, out var slot) || slot.Item.Cue != item.Cue)
                {
                    _slots[item.Id] = new Slot { Item = item, Seen = now, Due = now + Phase(item.Id) * PeriodFor(item.Distance) };
                    continue;
                }
                slot.Item = item; slot.Seen = now;
                if (slot.Due <= now) _due.Add(slot);
            }
            _due.Sort((a, b) => { int order = a.Due.CompareTo(b.Due); return order != 0 ? order : a.Item.Id.CompareTo(b.Item.Id); });
            foreach (var slot in _due)
            {
                if (_lastCue.TryGetValue(slot.Item.Cue, out double last) && now - last < Gap)
                    continue; // Keep its original due time: oldest first prevents starvation in a dense pack.
                _fired.Add(slot.Item.Id); _lastCue[slot.Item.Cue] = now;
                double period = PeriodFor(slot.Item.Distance);
                slot.Due += (Math.Floor((now - slot.Due) / period) + 1) * period;
            }
            foreach (var entry in _slots) if (now - entry.Value.Seen > Grace) _remove.Add(entry.Key);
            foreach (int id in _remove) _slots.Remove(id);
            return _fired;
        }

        internal void Reset() { _slots.Clear(); _lastCue.Clear(); _due.Clear(); _fired.Clear(); }
    }
}
