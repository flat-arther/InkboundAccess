namespace InkboundAccess.Exploration
{
    internal enum QuestMarkerKind { None, TurnIn, Available, Objective, SpecialDialogue, Dialogue, Interaction }

    internal static class QuestMarkerPriority
    {
        // The native overhead display chooses one marker in this order.
        internal static QuestMarkerKind Select(bool turnIn, bool available, bool objective, bool specialDialogue, bool dialogue, bool interaction) =>
            turnIn ? QuestMarkerKind.TurnIn : available ? QuestMarkerKind.Available : objective ? QuestMarkerKind.Objective
            : specialDialogue ? QuestMarkerKind.SpecialDialogue : dialogue ? QuestMarkerKind.Dialogue
            : interaction ? QuestMarkerKind.Interaction : QuestMarkerKind.None;
    }
}
