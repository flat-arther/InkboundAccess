using System.Collections.Generic;

namespace InkboundAccess.Audio
{
    // One entry per glossary sound, newest first.
    internal sealed class SoundHistory
    {
        private readonly List<string> _recent = new List<string>(10);
        private readonly HashSet<string> _active = new HashSet<string>();
        internal IReadOnlyList<string> Recent => _recent;

        internal void Played(string id)
        {
            if (_recent.Count > 0 && _recent[0] == id) return;
            _recent.Remove(id);
            if (_recent.Count == 10) _recent.RemoveAt(9);
            _recent.Insert(0, id);
        }

        // The squared distance fade can produce tiny positive gains. Ignore its tail
        // and use a lower release level so small movements do not retrigger history.
        internal void DirectionalTone(string id, float gain)
        {
            if (gain >= .02f) Loop(id, true);
            else if (gain <= .01f) Loop(id, false);
        }

        internal void Loop(string id, bool audible)
        {
            if (!audible) _active.Remove(id);
            else if (_active.Add(id)) Played(id);
        }
    }
}
