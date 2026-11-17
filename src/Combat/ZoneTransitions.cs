using System.Collections.Generic;

namespace InkboundAccess.Combat
{
    // Membership is per source, so overlapping zones never replace one another.
    internal sealed class ZoneTransitions
    {
        internal sealed class Zone
        {
            internal string Id, Name, Damage, Speech, ExitSpeech;
            internal bool Danger;
        }

        private readonly Dictionary<string, Zone> _previous = new Dictionary<string, Zone>();
        private string _context;
        private bool _clearCombatArea;

        internal void Reset()
        {
            _previous.Clear(); _context = null; _clearCombatArea = false;
        }

        internal List<string> Read(string context, bool insideArena, IList<Zone> zones, bool repeat, string combatArea)
        {
            if (_context != context) { Reset(); _context = context; }
            var result = new List<string>();
            bool danger = false;
            foreach (var zone in zones)
            {
                danger |= zone.Danger;
                if (repeat || !_previous.TryGetValue(zone.Id, out var previous)
                    || previous.Damage != zone.Damage || previous.Speech != zone.Speech)
                    result.Add(zone.Speech);
            }
            if (!repeat)
                foreach (var previous in _previous.Values)
                {
                    bool remains = false;
                    foreach (var zone in zones) if (zone.Id == previous.Id) { remains = true; break; }
                    if (!remains && !string.IsNullOrEmpty(previous.ExitSpeech)
                        && (danger || !insideArena || !previous.Danger)) result.Add(previous.ExitSpeech);
                }
            bool clearCombatArea = insideArena && !danger;
            if (clearCombatArea && (repeat || !_clearCombatArea)) result.Insert(0, combatArea);
            _previous.Clear();
            foreach (var zone in zones) _previous[zone.Id] = new Zone { Id = zone.Id, Damage = zone.Damage,
                Speech = zone.Speech, ExitSpeech = zone.ExitSpeech, Danger = zone.Danger };
            _clearCombatArea = clearCombatArea;
            return result;
        }
    }
}
