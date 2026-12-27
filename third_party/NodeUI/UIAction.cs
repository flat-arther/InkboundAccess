#nullable disable warnings
using System;

namespace NodeUI
{
    public enum ActionPhase { Started, Repeated, Released }

    public sealed partial class InputEvent : EventPayload
    {
        public string ActionId { get; internal set; }
        public ActionPhase ActionPhase { get; internal set; }
        /// <summary>Focused widget when dispatch started.</summary>
        public Widget Target { get; set; }

        /// <summary>Widget whose bindings are being matched.</summary>
        public Widget CurrentTarget { get; set; }

    }

    /// <summary>
    /// One typed character from the OS text input, after the keyboard layout and dead keys are applied. A
    /// surrogate pair arrives as a single two-char string. Prevented when a widget consumed it.
    /// </summary>
    public sealed class CharInputEvent : EventPayload
    {
        public string Text { get; set; }
    }

    /// <summary>Action categories, which focus help leaves out for parents.</summary>
    public static class ActionGroups
    {
        public const string Navigation = "navigation", Editing = "editing";
        /// <summary>Listed under its owner, like any other action.</summary>
        public const string Standard = "standard";
    }

    public sealed class UIAction
    {
        public string Id;
        public string Description;
        public string Group;
        public Func<string> HelpText;
        public Func<bool> Available;
        public Func<InputEvent,bool> When;
        public Action<InputEvent> Action;
        public bool AllowDisabled, PassThrough, Unusual;
        public bool AllowRepeat = true;
        public ActionPhase Phase = ActionPhase.Started;
        internal bool Accepts(ActionPhase phase) => Phase == phase ||
            phase == ActionPhase.Repeated && Phase == ActionPhase.Started && AllowRepeat;
    }
}
