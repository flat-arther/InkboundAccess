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

        internal static float Pitch(int id)
        {
            unchecked
            {
                uint hash = (uint)id * 2654435761u; hash ^= hash >> 15; hash *= 2246822519u; hash ^= hash >> 13;
                // +/- 0.75 semitones, much smaller than the four-semitone rear cue.
                return (float)Math.Pow(2, (((hash & 0xffffffu) / (double)0xffffffu) * 1.5 - .75) / 12);
            }
        }
    }

    // Each emitter owns its deadline and random stream; sources never schedule one another.
    internal sealed class SonarField
    {
        internal struct Candidate
        {
            internal int Id;
            internal double Interval;
        }
        private sealed class Slot
        {
            internal double Due, Seen;
            internal Random Random;
        }
        internal double Grace = 1.5;
        private readonly Dictionary<int, Slot> _slots = new Dictionary<int, Slot>();
        private readonly List<int> _fired = new List<int>(), _removed = new List<int>();
        private readonly Random _sessions;
        private int _salt;

        internal SonarField(int? seed = null)
        {
            _sessions = seed.HasValue ? new Random(seed.Value) : new Random();
            _salt = _sessions.Next();
        }

        private int Seed(int id)
        {
            unchecked
            {
                uint hash = (uint)(id ^ _salt);
                hash ^= hash >> 16; hash *= 0x7feb352du;
                hash ^= hash >> 15; hash *= 0x846ca68bu; hash ^= hash >> 16;
                return (int)(hash & 0x7fffffffu);
            }
        }

        internal List<int> Update(List<Candidate> items, double now)
        {
            _fired.Clear();
            foreach (var item in items)
            {
                double interval = Math.Max(.1, item.Interval);
                if (!_slots.TryGetValue(item.Id, out var slot))
                {
                    slot = new Slot { Random = new Random(Seed(item.Id)) };
                    slot.Due = now + slot.Random.NextDouble() * interval;
                    _slots.Add(item.Id, slot);
                }
                else if (now >= slot.Due)
                {
                    _fired.Add(item.Id);
                    // Independent +/-5% variation prevents a repeating shared rhythm.
                    // A stall emits once, then schedules a fresh interval without a backlog.
                    slot.Due = now + interval * (.95 + slot.Random.NextDouble() * .1);
                }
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
            _slots.Clear(); _salt = _sessions.Next();
        }
    }
}
