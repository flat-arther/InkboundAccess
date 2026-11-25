using System;
using ShinyShoe;
using ShinyShoe.Ares.Networking;

namespace InkboundAccess.Events
{
    /// <summary>Native progression/quest notices delivered through chat, owned by Events.</summary>
    internal static class ChatNotices
    {
        internal static MsgLocalizedText Find(MsgLocalizedText text, int depth = 0)
        {
            if (text == null || depth > 16) return null;
            if (text.textKey == MsgLocKey.LeveledUp.GetKey()
                || text.textKey == MsgLocKey.FriendshipIncreased.GetKey()
                || text.textKey == MsgLocKey.MutatorActivated.GetKey()
                || text.textKey == MsgLocKey.RunQuestAbandoned.GetKey()) return text;
            if (text.textArgs != null)
                foreach (var arg in text.textArgs)
                {
                    var found = Find(arg?.valueLoc, depth + 1);
                    if (found != null) return found;
                }
            return null;
        }

        internal static LogFact Describe(MsgLocalizedText notice, string localPlayerName, Func<MsgLocalizedText, string> localize)
        {
            bool level = notice.textKey == MsgLocKey.LeveledUp.GetKey();
            // Party level-up notifications carry only a display name, not a player/entity ID.
            // The local level-up already has an authoritative Events entry from its banner.
            if (level && !string.IsNullOrEmpty(localPlayerName) && notice.textArgs != null)
                foreach (var arg in notice.textArgs)
                    if (arg != null && arg.name == MsgLocArg.PlayerName.GetArgName()
                        && string.Equals(arg.value, localPlayerName, StringComparison.Ordinal)) return null;
            return new LogFact {
                Kind = "notification", Effect = TextUtil.StripRichText(localize(notice)),
                Category = notice.textKey == MsgLocKey.MutatorActivated.GetKey() ? LogCategory.Exploration : LogCategory.Progression,
                People = level ? LogPeople.Allies : LogPeople.Self,
            };
        }
    }
}
