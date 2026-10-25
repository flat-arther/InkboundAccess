using System;
using System.Collections.Generic;

namespace InkboundAccess.Exploration
{
    // Port of the WotR review cursor's selection behavior, keyed by Inkbound entity identity.
    // Re-sorting by distance must not silently switch the object the player is reviewing.
    internal sealed class ScanSelection
    {
        public int? Selected { get; private set; }
        private int _index;
        private bool _entered;

        public void Reset() { Selected = null; _index = 0; _entered = false; }

        public int Browse(IList<int> ids, int direction)
        {
            if (ids.Count == 0) { Reset(); return -1; }
            int previous = Selected.HasValue ? ids.IndexOf(Selected.Value) : -1;
            if (previous >= 0) _index = previous;
            else _index = Math.Min(_index, ids.Count - 1);
            if (_entered && previous >= 0 && direction != 0)
                _index = (_index + direction + ids.Count) % ids.Count;
            Selected = ids[_index];
            _entered = true;
            return _index;
        }
    }
}