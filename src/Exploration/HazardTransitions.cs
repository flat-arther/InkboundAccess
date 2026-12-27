using System;
using System.Collections.Generic;

namespace InkboundAccess.Exploration
{
    // Reconcile the latest coverage with what has actually sounded. Unheard, reversed
    // crossings disappear instead of accumulating stale audio behind fast movement.
    internal sealed class HazardTransitions
    {
        private readonly SortedSet<string> _heard = new SortedSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _current = new HashSet<string>(StringComparer.Ordinal);
        private float _next;

        internal void Update(IEnumerable<string> current)
        {
            _current.Clear();
            foreach (string key in current) _current.Add(key);
        }

        internal bool TryNext(float now, out bool entering, out float pitch)
        {
            entering = false; pitch = 1;
            if (now < _next) return false;
            string changed = null;
            foreach (string key in _heard)
                if (!_current.Contains(key)) { changed = key; break; }
            if (changed != null) _heard.Remove(changed);
            else
            {
                foreach (string key in _current)
                    if (!_heard.Contains(key) && (changed == null || string.CompareOrdinal(key, changed) < 0)) changed = key;
                if (changed == null) return false;
                entering = true;
                _heard.Add(changed);
            }
            // Two semitones per level, capped at two octaves to avoid piercing highs.
            // Level zero is reserved for the final departure onto clear ground.
            pitch = StackPitch(_heard.Count);
            _next = now + .1f;
            return true;
        }

        // The cursor cue only plays on danger, so its first layer uses the original pitch.
        internal static float CursorPitch(int layers) => StackPitch(Math.Max(0, layers - 1));

        private static float StackPitch(int layers) => (float)Math.Pow(2, Math.Min(layers, 12) / 6.0);

        internal void Clear()
        {
            _current.Clear(); _heard.Clear(); _next = 0;
        }
    }
}
