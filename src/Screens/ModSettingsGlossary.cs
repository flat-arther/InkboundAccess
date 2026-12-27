using System.Collections.Generic;
using System.Linq;
using InkboundAccess.Audio;
using InkboundAccess.Events;
using InkboundAccess.Localization;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;

namespace InkboundAccess.Screens
{
    internal static partial class ModSettingsScreen
    {
        private static void BuildGlossary(Panel panel, IReadOnlyList<string> recent)
        {
            var tree = panel.Add(new Tree("modsettings:glossary:tree") { ConsumeNavigationAtBoundary = true });
            var catalog = AudioSounds.All.ToDictionary(sound => sound.Id);
            TreeItem Group(Container parent, string key, string topic) =>
                parent.Add(new TreeItem("modsettings:glossary:" + key) {
                    Label = L(key), Description = L("glossary.help." + topic)
                });

            void Add(Container parent, string id)
            {
                var sound = catalog[id];
                var tones = GlossaryTones(id);
                void Play() => SoundPreview.Play(tones.Max(t => t.Start + t.Seconds),
                    () => panel.Manager?.ActiveRoot == panel, tones);
                var prefix = parent is ListWidget ? "modsettings:glossary:history:" : "modsettings:glossary:";
                var row = parent.Add(new Button(prefix + id, Play) {
                    Label = id == "HazardBedLeft" ? L("glossary.thrum") : new Dynamic<string>(() => SoundPreview.Name(sound)),
                    Description = GlossaryDescription(sound)
                });
                row.OnFocus.Subscribe(e =>
                {
                    if (e.When != EventWhen.After) return;
                    if (e.Direction == FocusDirection.Enter) Play();
                    else SoundPreview.Stop();
                });
            }

            var navigation = Group(tree, "navigation", "navigation");
            var walls = Group(navigation, "walls", "walls");
            foreach (string id in AudioSounds.WallTones) Add(walls, id);
            Add(navigation, "CursorStep");
            Add(navigation, "CursorBlight");
            Add(navigation, "CursorHazard");
            Add(navigation, "ObjectEnter");
            Add(navigation, "ObjectExit");
            Add(navigation, "InBinding");
            Add(navigation, "OutOfBinding");
            Add(navigation, "OutOfBindingRange");

            var hazards = Group(tree, "glossary.hazards", "hazards");
            Add(hazards, "HazardEnter");
            Add(hazards, "HazardLeave");
            Add(hazards, "HazardZone");
            var sizzles = Group(hazards, "glossary.sizzles", "sizzles");
            foreach (string id in AudioSounds.HazardTones) Add(sizzles, id);
            Add(hazards, "HazardBedLeft");
            Add(hazards, "HazardExitPointer");
            Add(hazards, "HazardExitCommitWarning");
            Add(hazards, "AuraEnter");
            Add(hazards, "AuraLeave");
            Add(hazards, "TeamThreat");

            var sonar = Group(tree, "sonar", "sonar");
            var units = Group(sonar, "glossary.units", "units");
            Add(units, "UnitsAlly");
            Add(units, "UnitsEnemy");
            Add(units, "UnitsNeutral");
            var objects = Group(sonar, "glossary.interactables", "interactables");
            Add(objects, "Mechanism");
            Add(objects, "Transition");
            Add(objects, "Passage");
            var loot = Group(sonar, "key.Loot", "loot");
            foreach (var sound in AudioSounds.All.Where(s => s.Id.StartsWith("Loot", System.StringComparison.Ordinal)))
                Add(loot, sound.Id);
            Add(sonar, "ObjectTracking");

            var ui = Group(tree, "ui", "ui");
            Add(ui, "NavigationWrap");
            Add(ui, "ChatLocal");
            Add(ui, "ChatParty");

            // Snapshot on open so incoming sounds never reorder the list under focus.
            var history = panel.Add(new ListWidget("modsettings:glossary:history") {
                Label = L("glossary.history"), ConsumeNavigationAtBoundary = true
            });
            if (recent == null || recent.Count == 0)
                history.Add(new StaticText(history.Id + ":empty") { Label = L("glossary.empty") });
            else
                foreach (string id in recent) Add(history, id);
        }

        // Shared guidance belongs on the branch. Keep only details the label leaves out,
        // including when the same sound is reached through History.
        private static Dynamic<string> GlossaryDescription(SoundDefinition sound)
        {
            switch (sound.Id)
            {
                case "OutOfBinding":
                case "OutOfBindingRange":
                case "HazardEnter":
                case "HazardLeave":
                case "HazardZone":
                case "HazardExitPointer":
                case "HazardExitCommitWarning":
                case "TeamThreat":
                case "UnitsAlly":
                case "UnitsNeutral":
                case "Transition":
                case "LootBinding":
                case "LootGlyphs":
                case "LootCombat":
                case "LootLoose":
                case "ObjectTracking":
                case "NavigationWrap":
                    return new Dynamic<string>(() => Loc.T(sound.Description));
                default:
                    return default;
            }
        }

        private static PreviewTone[] GlossaryTones(string id)
        {
            switch (id)
            {
                case "WallEast": case "HazardEast":
                    return new[] { new PreviewTone { Cue = id, Pan = 1 } };
                case "WallWest": case "HazardWest":
                    return new[] { new PreviewTone { Cue = id, Pan = -1 } };
                case "WallNorth": case "WallSouth": case "HazardNorth": case "HazardSouth":
                    return new[] { new PreviewTone { Cue = id } };
                case "HazardBedLeft":
                    return new[] {
                        new PreviewTone { Cue = "HazardBedLeft", Pan = -.5f },
                        new PreviewTone { Cue = "HazardBedRight", Pan = .5f }
                    };
                case "HazardExitPointer":
                case "HazardExitCommitWarning":
                    return SoundPreview.Sequence(.5f, new[] {
                        new PreviewTone { Cue = id, Pitch = 2 },
                        new PreviewTone { Cue = id, Pan = 1 },
                        new PreviewTone { Cue = id, Pitch = .5f },
                        new PreviewTone { Cue = id, Pan = -1 }
                    });
                default: return new[] { new PreviewTone { Cue = id, Seconds = .65f } };
            }
        }
    }
}
