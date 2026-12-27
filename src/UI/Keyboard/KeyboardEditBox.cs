#nullable disable warnings
using System;
using System.Linq;
using System.Collections.Generic;
namespace NodeUI.Widgets
{
    public partial class EditBox
    {
        public bool EnterToCommit { get => CommitOnActivation; set => CommitOnActivation = value; }

        partial void AttachAdapter() => OnInput.Subscribe(ClaimCharacterKey);
        /// <summary>
        /// While editing, presses of keys that type characters are claimed so the game never sees them; the
        /// character itself arrives as text input. AltGr (Ctrl+Alt) chords type characters on many layouts.
        /// </summary>
        private void ClaimCharacterKey(InputEvent e)
        {
            if (ClaimsInput(e)) e.Prevent();
        }

        internal override bool ClaimsInput(InputEvent e) =>
            _active && e.Phase == InputPhase.Press && !e.Gui && e.Ctrl == e.Alt && IsCharacterKey(e.Key);

        private static bool IsCharacterKey(Key key) =>
            key == Key.Space
            || (key >= Key.Backquote && key <= Key.Digit0)
            || (key >= Key.NumpadDivide && key <= Key.Numpad9)
            || (key >= Key.OEM1 && key <= Key.OEM5);


    }
}
