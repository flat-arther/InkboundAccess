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

        internal static float Pitch(int id)
        {
            // +/- 0.75 semitones, much smaller than the four-semitone rear cue.
            return (float)Math.Pow(2, (IdentityHash(id) / (double)0xffffffu * 1.5 - .75) / 12);
        }
    }

    internal sealed class SonarField
    {
        internal struct Candidate
        {
            internal int Id;
            internal double Interval;
            internal string SoundFile, Category;
        }

        private sealed class Slot
        {
            internal double Due, Seen;
        }

        private const double Grace = 1.5, Separation = .2;
        private readonly Dictionary<int, Slot> _slots = new Dictionary<int, Slot>();
        private readonly List<int> _fired = new List<int>(), _removed = new List<int>();
        private readonly List<Candidate> _ready = new List<Candidate>();
        private readonly Dictionary<string, double> _fileAvailable = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, double> _categoryAvailable = new Dictionary<string, double>();

        private int CompareDeadline(Candidate a, Candidate b)
        {
            int order = _slots[a.Id].Due.CompareTo(_slots[b.Id].Due);
            return order != 0 ? order : a.Id.CompareTo(b.Id);
        }

        internal List<int> Update(List<Candidate> items, double now)
        {
            _fired.Clear();
            _ready.Clear();
            foreach (var item in items)
            {
                if (!_slots.TryGetValue(item.Id, out var slot))
                {
                    double phase = SonarTrackingClock.IdentityHash(item.Id) / (double)0x1000000u;
                    slot = new Slot { Due = now + phase * Math.Max(.1, item.Interval) };
                    _slots.Add(item.Id, slot);
                }
                else if (now >= slot.Due) _ready.Add(item);
                slot.Seen = now;
            }

            // Oldest deadline wins both constraints. Blocked objects retain their place.
            if (_ready.Count > 1) _ready.Sort(CompareDeadline);
            foreach (var item in _ready)
            {
                _fileAvailable.TryGetValue(item.SoundFile, out double file);
                _categoryAvailable.TryGetValue(item.Category, out double category);
                double available = Math.Max(file, category);
                if (now < available) continue;
                _fired.Add(item.Id);
                _fileAvailable[item.SoundFile] = _categoryAvailable[item.Category] = now + Separation;
                var slot = _slots[item.Id];
                double interval = Math.Max(.1, item.Interval);
                slot.Due = Math.Max(slot.Due, available) + interval;
                if (slot.Due <= now) slot.Due = now + interval;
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
            _fileAvailable.Clear();
            _categoryAvailable.Clear();
        }
    }
}
