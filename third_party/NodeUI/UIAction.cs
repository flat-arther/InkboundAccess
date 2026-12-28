#nullable enable
using System;

namespace NodeUI
{
    public enum ActionPhase { Started, Repeated, Released }

    public class InputEvent : EventPayload
    {
        public string ActionId { get; internal set; } = "";
        public ActionPhase ActionPhase { get; internal set; }
        /// <summary>Focused widget when dispatch started.</summary>
        public Widget? Target { get; set; }

        /// <summary>Widget whose bindings are being matched.</summary>
        public Widget? CurrentTarget { get; set; }

    }

    /// <summary>
    /// One typed character from the OS text input, after the keyboard layout and dead keys are applied. A
    /// surrogate pair arrives as a single two-char string. Prevented when a widget consumed it.
    /// </summary>
    public sealed class CharInputEvent : EventPayload
    {
        public string Text { get; set; } = "";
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
        public string Id { get; init; } = "";
        public string? Description { get; set; }
        public string? Group { get; set; }
        public Func<string>? HelpText { get; set; }
        public Func<bool>? Available { get; set; }
        public Func<InputEvent,bool>? When { get; set; }
        public Action<InputEvent> Action { get; set; } = null!;
        public bool AllowDisabled { get; set; }
        public bool PassThrough { get; set; }
        public bool Unusual { get; set; }
        public int Priority { get; set; }
        public bool Global { get; set; }
        public bool AllowRepeat { get; set; } = true;
        public ActionPhase Phase { get; set; } = ActionPhase.Started;
        internal bool Accepts(ActionPhase phase) => Phase == phase ||
            phase == ActionPhase.Repeated && Phase == ActionPhase.Started && AllowRepeat;
    }
}

#if NETSTANDARD2_0 || NETFRAMEWORK
namespace System.Runtime.CompilerServices
{
    internal static class IsExternalInit { }
}
#endif
