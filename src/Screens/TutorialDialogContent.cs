using System;
using System.Linq;
using InkboundAccess.UI.Widgets;

namespace InkboundAccess.Screens
{
    // Each localized line is one navigable explanation, following the shared dialog controls.
    internal static class TutorialDialogContent
    {
        internal static StaticText[] Create(string id, string text) => Lines(text)
            .Select((line, index) => new StaticText(id + ":text:" + index) { Label = line }).ToArray();

        internal static void Refresh(Dialog dialog, string text)
        {
            var manager = dialog.Manager;
            var focus = manager?.CaptureFocus(dialog);
            var lines = Lines(text);
            var rows = dialog.GetContent().Cast<StaticText>().ToArray();
            for (int i = 0; i < Math.Max(lines.Length, rows.Length); i++)
            {
                if (i >= lines.Length) dialog.RemoveChild(rows[i], destroy: true);
                else if (i >= rows.Length)
                    dialog.AddChild(new StaticText(dialog.Id + ":text:" + i) { Label = lines[i] }, i);
                else if (rows[i].Label.Get() != lines[i])
                { rows[i].Label = lines[i]; rows[i].Refresh(); }
            }
            if (focus != null) manager.RestoreFocus(dialog, focus, announce: false);
        }

        private static string[] Lines(string text) => text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
    }
}
