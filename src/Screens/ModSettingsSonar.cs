using System;
using System.Globalization;
using System.Linq;
using BepInEx.Configuration;
using InkboundAccess.Audio;
using InkboundAccess.Events;
using InkboundAccess.Exploration;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using UnityEngine.InputSystem;
using InputBinding = InkboundAccess.Input.InputBinding;

namespace InkboundAccess.Screens
{
    internal static partial class ModSettingsScreen
    {
        private static string ModeText(SonarMode mode) => Loc.T("sonar.mode." + mode);

        private static Dropdown SonarModeControl(ConfigEntry<SonarMode> entry, bool inherit)
        {
            Exposed.Add(entry);
            string Text() => entry.Value == SonarMode.Inherit
                ? Loc.T("sonar.inherit", new { value = ModeText(SonarSettings.GlobalMode.Value) }) : ModeText(entry.Value);
            var options = Enum.GetValues(typeof(SonarMode)).Cast<SonarMode>().Where(m => inherit || m != SonarMode.Inherit)
                .Select(m => new DropdownOption { Id = m.ToString(), Value = m,
                    Label = new Dynamic<string>(() => m == SonarMode.Inherit
                        ? Loc.T("sonar.inherit", new { value = ModeText(SonarSettings.GlobalMode.Value) }) : ModeText(m)) });
            var dropdown = new Dropdown(Id(entry), options) { Label = L("key.Mode"), Description = L("help.sonar_mode"),
                Value = new Dynamic<string>(Text), ValueSetter = value => entry.Value = (SonarMode)value };
            dropdown.SetValue(entry.Value, silent: true);
            dropdown.Listen(dropdown.OnOpened, e => { if (e.When == EventWhen.Before) dropdown.SetValue(entry.Value, silent: true); });
            return dropdown;
        }

        private static void BuildSonar(Container parent)
        {
            parent.Add(SonarModeControl(SonarSettings.GlobalMode, false));
            foreach (var entry in new[] { SonarSettings.GlobalVolume, SonarSettings.GlobalRange, SonarSettings.Near, SonarSettings.Far }) AddEntry(parent, entry);
            foreach (bool combat in new[] { true, false })
            {
                var context = Group(parent, combat ? "combat" : "exploration");
                foreach (var category in SonarSettings.Categories.Where(c => c.Combat == combat))
                {
                    // Assemble locally before attachment, as with Controls, to avoid rescanning
                    // every other setting while adding each category's dropdown and sliders.
                    var group = new TreeItem(context.Id + ":" + category.Name) {
                        Label = L("key." + category.Name),
                        State = new Dynamic<string>(() => category.Mode.Value == SonarMode.Inherit
                            ? Loc.T("sonar.inherit", new { value = ModeText(category.EffectiveMode) }) : ModeText(category.EffectiveMode)) };
                    group.Add(SonarModeControl(category.Mode, true));
                    Exposed.Add(category.Sound);
                    var options = AudioSounds.All.GroupBy(s => s.Tag + "/" + s.File).Select(g => g.First())
                        .Select(sound => new DropdownOption { Id = sound.Id, Label = new Dynamic<string>(() => Loc.T(sound.Name)),
                            Description = new Dynamic<string>(() => Loc.T(sound.Description)) });
                    var choice = group.Add(new Dropdown(Id(category.Sound), options) { Label = L("key.Sound"), Description = L("help.sound"),
                        Value = new Dynamic<string>(() => {
                            string cue = SonarSystem.ResolveCue(category.Name, category.Sound.Value);
                            var sound = Array.Find(AudioSounds.All, s => s.Id == cue);
                            return sound == null ? Loc.T("modsettings.silent") : Loc.T(sound.Name);
                        }),
                        ValueSetter = value => { category.Sound.Value = (string)value; Preview(category.Sound.Value, category.EffectiveVolume); } });
                    void SyncSound() => choice.SetValue(SonarSystem.ResolveCue(category.Name, category.Sound.Value), silent: true);
                    SyncSound();
                    choice.Listen(choice.OnOpened, e => { if (e.When == EventWhen.Before) SyncSound(); });
                    AddSonarOverride(group, category.Volume, () => category.EffectiveVolume, category);
                    AddSonarOverride(group, category.Range, () => category.EffectiveRange, category);
                    context.Add(group);
                }
            }
        }

        private static void AddSonarOverride(Container parent, ConfigEntry<float> entry, Func<float> effective, SonarSettings.Category category)
        {
            Exposed.Add(entry);
            bool volume = entry.Definition.Key == "Volume";
            double scale = volume ? 100 : 1;
            var slider = parent.Add(new Slider(Id(entry)) { Label = L("key." + entry.Definition.Key), Description = L("help.sonar_override"),
                Min = volume ? 0 : 1, Max = volume ? 100 : 60, Step = volume ? 1 : .1, PageStep = volume ? 10 : 1,
                ValueGetter = () => effective() * scale,
                ValueSetter = value => { entry.Value = (float)(value / scale); if (volume && Plugin.Audio != null) Preview(category.Sound.Value, effective()); },
                FormatValue = value => {
                    string text = Loc.T("modsettings." + (volume ? "percent" : "meters"), new { value = value.ToString("0.##", CultureInfo.CurrentCulture) });
                    return entry.Value < 0 ? Loc.T("sonar.default", new { value = text }) : text;
                } });
            slider.Bind(new InputBinding { Id = "Inherit", Key = Key.Delete, AllowRepeat = false, Description = "sonar.reset_override",
                Action = e => { e.Prevent(); entry.Value = -1; slider.Announce(SpeechElement.Value); } });
        }
    }
}
