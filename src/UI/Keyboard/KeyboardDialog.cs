#nullable disable warnings
using System;
using System.Linq;
using System.Collections.Generic;
namespace NodeUI.Widgets
{
    public static class DialogKeys
    {
        /// <summary>Assign Alt shortcuts in action-row order, scoped to the whole dialog. None leaves a button unbound.</summary>
        public static void SetActionShortcuts(this Dialog dialog, params Key[] keys)
        {
            var buttons = dialog.ButtonRow?.Children ?? Array.Empty<Widget>();
            if (keys.Length != buttons.Count) throw new ArgumentException("Expected one key per dialog action.", nameof(keys));
            // A reused dialog can move the same key between buttons.
            foreach (var button in buttons) button.ClearQuickNav();
            for (int i = 0; i < keys.Length; i++)
                if (keys[i] != Key.None) buttons[i].QuickNav(keys[i], dialog);
        }


    }
}
