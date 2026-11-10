using System;

namespace InkboundAccess.Events
{
    internal enum EventOutput { Disabled, LogOnly, LogAndSpeech }

    internal static class EventDelivery
    {
        // Category and participant gates both apply. Source/recipient matching retains the
        // existing any-participant rule: the most permissive matching participant wins.
        internal static EventOutput Resolve(EventOutput category, LogPeople people, Func<LogPeople, EventOutput> setting)
        {
            var participant = EventOutput.Disabled;
            foreach (var person in new[] { LogPeople.Self, LogPeople.Allies, LogPeople.Enemies })
                if ((people & person) != 0 && setting(person) > participant) participant = setting(person);
            return (EventOutput)Math.Min((int)category, (int)participant);
        }
    }
}
