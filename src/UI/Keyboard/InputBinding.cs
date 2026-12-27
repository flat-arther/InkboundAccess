#nullable disable warnings
using System;
using System.Linq;
using System.Collections.Generic;
namespace NodeUI
{
    public enum InputPhase
    {
        Press,
        Release,
        /// <summary>Binding phase only: matches both presses and releases.</summary>
        Change,
    }

    /// <summary>One key transition (or a held-key repeat) delivered to the UI manager.</summary>
    public sealed class KeyboardInput : InputEvent
    {
        private bool _speechSilenced;

        // A press can pass through several scopes; stop only once, before its first bound action.
        public void SilenceBeforeAction()
        {
            if (_speechSilenced || Phase != InputPhase.Press || IsRepeat) return;
            _speechSilenced = true;
            KeyboardHost.Silence();
        }

        public Key Key { get; set; }
        public InputPhase Phase { get; set; }
        public bool IsRepeat { get; set; }
        /// <summary>Run from the input binding list as a quick tap, so the key itself is not held.</summary>
        public bool IsTap { get; set; }
        public bool Shift { get; set; }
        public bool Ctrl { get; set; }
        public bool Alt { get; set; }
        public bool Gui { get; set; }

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
        internal UIAction Source;
        public string Id;
        public Key Key;
        /// <summary>Optional second default chord, using the same modifiers and action.</summary>
        public Key AlternateKey;
        public InputPhase Phase = InputPhase.Press;
        public bool Shift;
        public bool Ctrl;
        public bool Alt;
        public bool Gui;
        public Action<KeyboardInput> Action;
        public Func<KeyboardInput, bool> When;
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

        public bool Matches(KeyboardInput e) =>
            Key == e.Key && Shift == e.Shift && Ctrl == e.Ctrl && Alt == e.Alt && Gui == e.Gui
            && (Phase == InputPhase.Change || Phase == e.Phase);

        /// <summary>Same key and modifiers in any phase.</summary>
        public bool MatchesChord(KeyboardInput e) =>
            Key == e.Key && Shift == e.Shift && Ctrl == e.Ctrl && Alt == e.Alt && Gui == e.Gui;

        public InputBinding Validate()
        {
            if (string.IsNullOrEmpty(Id) || Key == Key.None || Action == null)
                throw new ArgumentException(Host.T("input.invalid_binding"));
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
