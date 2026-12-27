using System;
using System.Collections.Generic;

namespace InkboundAccess.Exploration
{
    // Scanner selection is keyed by Inkbound entity identity.
    // Re-sorting by distance must not silently switch the object the player is reviewing.
    internal sealed class ScanSelection
    {
        public int? Selected { get; private set; }
        /// <summary>The last Browse/Review stepped past an end and continued from the other.</summary>
        public bool Wrapped { get; private set; }
        private int _index;
        private bool _entered;

        public void Reset() { Selected = null; _index = 0; _entered = false; }

        public int Review(IList<int> ids, int direction)
        {
            if (!Selected.HasValue || ids.IndexOf(Selected.Value) < 0)
            {
                Reset();
                _index = direction < 0 ? Math.Max(0, ids.Count - 1) : 0;
            }
            return Browse(ids, direction);
        }

        public int Browse(IList<int> ids, int direction)
        {
            Wrapped = false;
            if (ids.Count == 0) { Reset(); return -1; }
            int previous = Selected.HasValue ? ids.IndexOf(Selected.Value) : -1;
            if (previous >= 0) _index = previous;
            else _index = Math.Min(_index, ids.Count - 1);
            if (_entered && previous >= 0 && direction != 0)
            {
                int next = _index + direction;
                Wrapped = next < 0 || next >= ids.Count;
                _index = (next + ids.Count) % ids.Count;
            }
            SelectAt(ids, _index);
            return _index;
        }

        public void SelectAt(IList<int> ids, int index)
        {
            _index = index;
            Selected = ids[index];
            _entered = true;
        }
    }
}
