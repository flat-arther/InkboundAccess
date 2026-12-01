using System;
using InkboundAccess.Events;
using InkboundAccess.UI;
using UnityEngine.InputSystem;

namespace InkboundAccess.Input
{
    public enum InputPhase
    {
        Press,
        Release,
        /// <summary>Binding phase only: matches both presses and releases.</summary>
        Change,
    }

    /// <summary>One key transition (or a held-key repeat) delivered to the UI manager.</summary>
    public sealed class InputEvent : EventPayload
    {
        private bool _speechSilenced;

        // A press can pass through several scopes; stop only once, before its first bound action.
        internal void SilenceBeforeAction()
        {
            if (_speechSilenced || Phase != InputPhase.Press || IsRepeat) return;
            _speechSilenced = true;
            Speech.ScreenReader.Silence();
        }

        public Key Key { get; internal set; }
        public InputPhase Phase { get; internal set; }
        public bool IsRepeat { get; internal set; }
        /// <summary>Run from the input binding list as a quick tap, so the key itself is not held.</summary>
        public bool IsTap { get; internal set; }
        public bool Shift { get; internal set; }
        public bool Ctrl { get; internal set; }
        public bool Alt { get; internal set; }
        public bool Gui { get; internal set; }

        /// <summary>Focused widget when dispatch started.</summary>
        public Widget Target { get; internal set; }

        /// <summary>Widget whose bindings are being matched.</summary>
        public Widget CurrentTarget { get; internal set; }

    }

    /// <summary>
    /// One typed character from the OS text input, after the keyboard layout and dead keys are applied. A
    /// surrogate pair arrives as a single two-char string. Prevented when a widget consumed it.
    /// </summary>
    public sealed class CharInputEvent : EventPayload
    {
        public string Text { get; internal set; }
    }

    /// <summary>Standard keys, which focus help leaves out for parents.</summary>
    public static class InputBindingGroups
    {
        public const string Navigation = "navigation", Editing = "editing";
        /// <summary>Listed under its owner, like any other action.</summary>
        public const string Standard = "standard";
    }

    /// <summary>A key chord plus the action it triggers. Description is a "ui" locale key or literal text.</summary>
    public sealed class InputBinding
    {
        public string Id;
        public Key Key;
        /// <summary>Optional second default chord, using the same modifiers and action.</summary>
        public Key AlternateKey;
        public InputPhase Phase = InputPhase.Press;
        public bool Shift;
        public bool Ctrl;
        public bool Alt;
        public bool Gui;
        public Action<InputEvent> Action;
        public Func<InputEvent, bool> When;
        public bool AllowDisabled;
        /// <summary>False for single actions: consume held repeats without running again.</summary>
        public bool AllowRepeat = true;
        public string Description;
        /// <summary>Live description for help, when one action's target is only known at runtime.</summary>
        public Func<string> HelpText;
        /// <summary>Help section, from <see cref="InputBindingGroups"/>. Null lists it under its owner.</summary>
        public string Group;
        /// <summary>An Escape action players would not guess, so focus help includes it even on a parent.</summary>
        public bool Unusual;
        /// <summary>Side-effect-free check: help lists the binding only while true. Handlers keep their own checks.</summary>
        public Func<bool> Available;
        /// <summary>While unavailable, the handler leaves the key for the next scope instead of consuming it.</summary>
        public bool PassThrough;

        public bool Matches(InputEvent e) =>
            Key == e.Key && Shift == e.Shift && Ctrl == e.Ctrl && Alt == e.Alt && Gui == e.Gui
            && (Phase == InputPhase.Change || Phase == e.Phase);

        /// <summary>Same key and modifiers in any phase.</summary>
        public bool MatchesChord(InputEvent e) =>
            Key == e.Key && Shift == e.Shift && Ctrl == e.Ctrl && Alt == e.Alt && Gui == e.Gui;

        public InputBinding Validate()
        {
            if (string.IsNullOrEmpty(Id) || Key == Key.None || Action == null)
                throw new ArgumentException(InkboundAccess.Localization.Loc.T("input.invalid_binding"));
            return this;
        }

        public InputBinding WithChord(Key key, bool shift, bool ctrl, bool alt, bool gui) => new InputBinding
        {
            Id = Id, Key = key, Phase = Phase, Shift = shift, Ctrl = ctrl, Alt = alt, Gui = gui,
            Action = Action, When = When, AllowDisabled = AllowDisabled, AllowRepeat = AllowRepeat, Description = Description,
            HelpText = HelpText, Group = Group, Unusual = Unusual, Available = Available, PassThrough = PassThrough,
        };
    }
}
