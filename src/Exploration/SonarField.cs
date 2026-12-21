using System;
using System.Collections.Generic;

namespace InkboundAccess.Exploration
{
    // Apply distance-based frequency immediately while retaining pending pulse progress.
    internal sealed class SonarTrackingClock
    {
        private double _last, _progress;
        internal double CurrentPeriod { get; private set; }
        internal void Restart(double now) { _last = now; _progress = 0; CurrentPeriod = 0; }
        internal void Pause(double now) { _last = now; }
        internal bool Update(double now, double period)
        {
            double elapsed = Math.Max(0, now - _last);
            CurrentPeriod = Math.Max(.1, period);
            _progress += elapsed / CurrentPeriod;
            _last = now;
            if (_progress < 1) return false;
            _progress %= 1;
            return true;
        }

        internal static double Period(double distance, double near, double far, double responseDistance)
        {
            near = Math.Max(.1, near); far = Math.Max(near, far);
            // Cover 90% of the frequency change by the configured response distance,
            // then approach the slowest rate smoothly without a fixed-speed outer zone.
            double u = 1 - Math.Exp(-Math.Log(10) * Math.Max(0, distance) / Math.Max(1, responseDistance));
            // Interpolate pulses per second. Interpolating seconds instead concentrates the
            // largest frequency changes near the object, especially with a 0.1 s minimum.
            return 1 / ((1 - u) / near + u / far);
        }

        internal static uint IdentityHash(int id)
        {
            unchecked
            {
                uint hash = (uint)id * 2654435761u; hash ^= hash >> 15; hash *= 2246822519u; hash ^= hash >> 13;
                return hash & 0xffffffu;
            }
        }
    }

    internal sealed class SonarField
    {
        internal struct Candidate
        {
            internal int Id;
            internal double Interval;
            internal string Category;
        }

        private sealed class Slot
        {
            internal double Due, Seen;
            internal string Category;
        }

        private const double Grace = 1.5, Separation = .08;
        private readonly Dictionary<int, Slot> _slots = new Dictionary<int, Slot>();
        private readonly List<int> _fired = new List<int>(), _removed = new List<int>();
        private double _lastUpdate;
        private bool _suspended;

        internal void Remove(int id) => _slots.Remove(id);
        internal void Suspend() => _suspended = true;

        // Stagger deadlines when scheduling, not when playing overdue pulses.
        private double PushClear(double due, Candidate item)
        {
            for (int pass = 0; pass < 16; pass++)
            {
                double start = due;
                foreach (var pair in _slots)
                {
                    var other = pair.Value;
                    if (pair.Key == item.Id || other.Category != item.Category) continue;
                    if (Math.Abs(other.Due - due) < Separation) due = other.Due + Separation;
                }
                if (due == start) break;
            }
            return due;
        }

        internal List<int> Update(List<Candidate> items, double now)
        {
            if (_suspended)
            {
                // Freeze both the remaining beat and the visibility grace period.
                double elapsed = now - _lastUpdate;
                foreach (var slot in _slots.Values)
                {
                    slot.Due += elapsed;
                    slot.Seen += elapsed;
                }
                _suspended = false;
            }
            _lastUpdate = now;
            _fired.Clear();
            foreach (var item in items)
            {
                double interval = Math.Max(.1, item.Interval);
                if (!_slots.TryGetValue(item.Id, out var slot))
                {
                    double phase = SonarTrackingClock.IdentityHash(item.Id) / (double)0x1000000u;
                    slot = new Slot { Due = PushClear(now + phase * interval, item) };
                    _slots.Add(item.Id, slot);
                }
                else if (now >= slot.Due)
                {
                    _fired.Add(item.Id);
                    // Skip missed beats while retaining the original timing grid.
                    double beats = Math.Floor((now - slot.Due) / interval) + 1;
                    slot.Due = PushClear(slot.Due + beats * interval, item);
                }
                slot.Category = item.Category;
                slot.Seen = now;
            }

            _removed.Clear();
            foreach (var entry in _slots)
                if (now - entry.Value.Seen > Grace) _removed.Add(entry.Key);
            foreach (int id in _removed) _slots.Remove(id);
            return _fired;
        }

        internal void Reset()
        {
            _slots.Clear();
            _suspended = false;
        }
    }
}
