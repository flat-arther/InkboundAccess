using System.Collections.Generic;
using System.Linq;
using InkboundAccess.Exploration;
using InkboundAccess.Localization;

namespace InkboundAccess.Screens
{
    internal static class HelpGuide
    {
        internal static readonly (string Id, string[] Topics)[] Categories =
        {
            ("interface", new[] { "interface", "typeahead", "review", "settings" }),
            ("world", new[] { "scanner", "exploration", "travel" }),
            ("combat", new[] { "combat", "preview", "danger", "movement", "turns" }),
            ("audio", new[] { "walltones", "sonar", "hazard" }),
            ("run", new[] { "run", "quests", "upgrades" }),
            ("party", new[] { "party", "chat", "revival" }),
        };

        internal static IEnumerable<TutorialRow> Rows(string id)
        {
            yield return new TutorialRow { Label = Loc.T("help.guide.text." + id, TutorialText.Arguments()) };
            if (id == "walltones") yield return WallToneSystem.TutorialSound();
            if (id == "sonar")
                foreach (var sound in SonarSystem.ReferenceSounds())
                    yield return new TutorialRow
                    {
                        SoundId = sound.Id, Label = SoundPreview.Name(sound), Description = Loc.T(sound.Description),
                        Tones = () => new[] { new PreviewTone { Cue = sound.Id } },
                    };
            if (id == "hazard")
                foreach (var sound in HazardAudioSystem.TutorialRows().Where(row => row.Tones != null))
                    yield return sound;
        }
    }
}
