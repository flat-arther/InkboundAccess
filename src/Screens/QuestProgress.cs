using System;

namespace InkboundAccess.Screens
{
    internal readonly struct QuestProgress
    {
        // Null while the objective is simply under way: the native HUD shows no status then.
        internal readonly string StatusKey;
        internal readonly bool ShowCount;
        internal readonly int Current, Required;

        internal QuestProgress(int current, int required, bool blocked, bool hidden, bool showCount)
        {
            Required = Math.Max(0, required);
            Current = Math.Max(0, Math.Min(current, Required));
            StatusKey = blocked ? "quests.blocked" : current >= required ? "quests.complete" : null;
            // A finished count reads as Complete, like the native HUD.
            ShowCount = showCount && !hidden && !blocked && current < required;
        }
    }
}
