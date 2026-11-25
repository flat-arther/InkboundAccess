using System.Collections.Generic;

namespace InkboundAccess.Combat
{
    // Temporary memberships have independent entry/exit deltas; no zone is put on top.
    internal sealed class ZoneEntries
    {
        private readonly Dictionary<string, ZoneTransitions.Zone> _previous = new Dictionary<string, ZoneTransitions.Zone>();
        private string _context;
        internal readonly List<ZoneTransitions.Zone> Exited = new List<ZoneTransitions.Zone>();

        internal void Reset() { _previous.Clear(); Exited.Clear(); _context = null; }

        internal List<ZoneTransitions.Zone> Read(string context, IList<ZoneTransitions.Zone> zones)
        {
            bool initial = _context != context;
            if (initial) { Reset(); _context = context; }
            Exited.Clear();
            var current = new HashSet<string>();
            var entries = new List<ZoneTransitions.Zone>();
            foreach (var zone in zones)
                if (current.Add(zone.Id) && !initial && !_previous.ContainsKey(zone.Id)) entries.Add(zone);
            foreach (var zone in _previous.Values)
                if (!current.Contains(zone.Id)) Exited.Add(zone);
            entries.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            Exited.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            _previous.Clear();
            foreach (var zone in zones)
                _previous[zone.Id] = new ZoneTransitions.Zone { Id = zone.Id, Name = zone.Name, Speech = zone.Speech };
            return entries;
        }
    }

    // One environment location, independent of every temporary membership.
    internal sealed class ZoneLocation
    {
        private string _context, _id;
        internal void Reset() { _context = _id = null; }
        internal string Read(string context, string id, string name)
        {
            bool changed = _context == context && _id != id;
            _context = context; _id = id;
            return changed ? name : null;
        }
    }
}
