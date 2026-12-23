using System;
using System.Collections.Generic;
using System.Linq;
using InkboundAccess.Localization;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;

namespace InkboundAccess.Screens
{
    // One line of text, or a button that plays sounds described just before it.
    internal sealed class TutorialRow
    {
        internal string Label, SoundId, Description;
        // Read on each press, so previews use the current volumes.
        internal Func<PreviewTone[]> Tones;

        internal static IEnumerable<TutorialRow> Text(string text) =>
            TutorialDialogContent.Lines(text).Select(line => new TutorialRow { Label = line });

        internal static TutorialRow Sound(string id, Func<PreviewTone[]> tones) =>
            new TutorialRow { SoundId = id, Label = Loc.T("tutorial.sound." + id), Tones = tones };

        internal static string PreviewTooltip => Loc.T("tutorial.preview_sound");

        internal void Play() => SoundPreview.PlayTutorial(Tones());
    }

    // Each localized line is one navigable explanation, following the shared dialog controls.
    internal static class TutorialDialogContent
    {
        internal static Widget[] Create(string id, IEnumerable<TutorialRow> rows) =>
            Identify(id, rows).Select(row => Make(row.Key, row.Value)).ToArray();

        internal static void Refresh(Dialog dialog, IEnumerable<TutorialRow> rows)
        {
            var manager = dialog.Manager;
            var focus = manager?.CaptureFocus(dialog);
            var wanted = Identify(dialog.Id, rows);
            var existing = dialog.GetContent().ToDictionary(row => row.Id);
            foreach (var row in existing.Values.Where(row => wanted.All(w => w.Key != row.Id)))
                dialog.RemoveChild(row, destroy: true);
            for (int i = 0; i < wanted.Count; i++)
            {
                if (!existing.TryGetValue(wanted[i].Key, out var row))
                { dialog.AddChild(Make(wanted[i].Key, wanted[i].Value), i); continue; }
                if (row.IndexInParent != i) dialog.ReorderChild(row, i);
                if (row.Label.Get() != wanted[i].Value.Label)
                { row.Label = wanted[i].Value.Label; row.Refresh(); }
            }
            if (focus != null) manager.RestoreFocus(dialog, focus, announce: false);
        }

        internal static string[] Lines(string text) => text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);

        // Text is numbered separately, so adding or removing sounds doesn't change its IDs.
        private static List<KeyValuePair<string, TutorialRow>> Identify(string id, IEnumerable<TutorialRow> rows)
        {
            int text = 0;
            return rows.Select(row => new KeyValuePair<string, TutorialRow>(
                id + (row.Tones == null ? ":text:" + text++ : ":sound:" + row.SoundId), row)).ToList();
        }

        private static Widget Make(string id, TutorialRow row) => row.Tones == null
            ? (Widget)new StaticText(id) { Label = row.Label }
            : new Button(id, row.Play) { Label = row.Label, Description = TutorialRow.PreviewTooltip };
    }
}
