using System;
using System.Collections.Generic;
using System.Linq;

namespace InkboundAccess.Events
{
    internal static class EventTypes
    {
        internal static readonly LogCategory[] All = (LogCategory[])Enum.GetValues(typeof(LogCategory));
        internal static readonly LogPeople[] Participants = { LogPeople.Self, LogPeople.Allies, LogPeople.Enemies };
        internal static readonly string[] Legacy = { "Combat", "Status", "Binding", "Consumable", "Equipment", "Resources", "Progression", "Quests", "Stats" };
        internal static EventOutput Migrate(LogCategory type, Func<string, EventOutput> old)
        {
            switch (type)
            {
                case LogCategory.Turns: return old("Combat");
                case LogCategory.Actions: return Minimum(old("Binding"), old("Consumable"));
                case LogCategory.Effects: return old("Status");
                case LogCategory.Resources: return Minimum(old("Combat"), old("Binding"));
                case LogCategory.Currency: return old("Resources");
                case LogCategory.Items: return Minimum(old("Equipment"), old("Consumable"));
                case LogCategory.Upgrades: return Minimum(old("Equipment"), old("Stats"));
                case LogCategory.Progression: return Minimum(old("Progression"), old("Quests"));
                case LogCategory.Exploration: return old("Progression");
                default: return old("Combat");
            }
        }
        private static EventOutput Minimum(EventOutput a, EventOutput b) => (EventOutput)Math.Min((int)a, (int)b);
    }

    // Session review preferences, independent of saved output settings and retention.
    internal sealed class EventViewFilters
    {
        private readonly HashSet<LogCategory> _hiddenTypes = new HashSet<LogCategory>();
        private readonly HashSet<LogPeople> _hiddenPeople = new HashSet<LogPeople>();
        internal int Revision { get; private set; }
        internal bool Shows(LogCategory type) => !_hiddenTypes.Contains(type);
        internal bool Shows(LogPeople person) => !_hiddenPeople.Contains(person);
        internal void Set(LogCategory type, bool show) { if (show ? _hiddenTypes.Remove(type) : _hiddenTypes.Add(type)) Revision++; }
        internal void Set(LogPeople person, bool show) { if (show ? _hiddenPeople.Remove(person) : _hiddenPeople.Add(person)) Revision++; }
        internal bool Matches(LogEntry entry) => Shows(entry.Category)
            && EventTypes.Participants.Any(p => (entry.People & p) != 0 && Shows(p));
    }
}
