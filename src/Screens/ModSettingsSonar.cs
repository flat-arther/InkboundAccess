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
        private static SonarProfile _sonarProfile;
        private static Dynamic<string> SL(string key) => new Dynamic<string>(() => Loc.T("sonar." + key));

        private static void BuildSonar(Container parent)
        {
            Exposed.AddRange(SonarSettings.Entries);
            var options = Enum.GetValues(typeof(SonarProfile)).Cast<SonarProfile>().Select(profile => new DropdownOption {
                Id = profile.ToString(), Value = profile, Label = SL("profile." + profile), Description = SL("profile_help." + profile) });
            var selector = parent.Add(new Dropdown("modsettings:sonar:profile", options) { Label = SL("profile"), Description = SL("profile_help") });
            selector.SetValue(_sonarProfile, silent: true);
            selector.ValueSetter = value =>
            {
                _sonarProfile = (SonarProfile)value;
                var manager = parent.Manager;
                var capture = manager?.CaptureFocus(parent);
                void Refresh() {
                    foreach (var child in parent.GetChildren().Where(c => c != selector)) parent.RemoveChild(child);
                    BuildSonarProfile(parent, SonarSettings.Profiles[(int)_sonarProfile]);
                    if (capture != null) manager.RestoreFocus(parent, capture, announce: false);
                }
                if (manager != null) manager.Batch(Refresh, announce: false);
                else Refresh();
            };
            BuildSonarProfile(parent, SonarSettings.Profiles[(int)_sonarProfile]);
        }

        private static void BuildSonarProfile(Container parent, SonarSettings.Profile profile)
        {
            foreach (var pair in profile.Numbers)
                AddSonarNumber(parent, pair.Value, () => profile.Number(pair.Key), profile.Id != SonarProfile.Global,
                    pair.Key == "Volume" ? (Action)(() => Preview("LootChest", profile.Number("Volume"))) : null);
            foreach (var category in profile.Categories)
            {
                var group = new TreeItem("modsettings:sonar:" + profile.Id + ":" + category.Name) { Label = L("key." + category.Name),
                    Description = category.Name == "QuestObjectives" ? SL("help.QuestObjectives") : default };
                bool inherit = profile.Id != SonarProfile.Global;
                AddSonarSwitch(group, category.Focus, () => category.FocusEnabled, inherit);
                AddSonarSwitch(group, category.Loop, () => category.LoopEnabled, inherit);
                AddSonarSwitch(group, category.Tracking, () => category.TrackingEnabled, inherit);
                if (category.Sound != null)
                {
                    var sounds = AudioSounds.All.GroupBy(s => s.Tag + "/" + s.File).Select(g => g.First())
                        .Select(sound => new DropdownOption { Id = sound.Id, Value = sound.Id,
                            Label = new Dynamic<string>(() => Loc.T(sound.Name)), Description = new Dynamic<string>(() => Loc.T(sound.Description)) }).ToList();
                    if (inherit) sounds.Insert(0, new DropdownOption { Id = "inherit", Value = "", Label = SL("switch.Inherit"), Description = SL("switch_help.Inherit") });
                    sounds.Add(new DropdownOption { Id = "silent", Value = "silent", Label = L("silent"), Description = SL("sound_help.silent") });
                    var choice = group.Add(new Dropdown(Id(category.Sound), sounds) { Label = L("key.Sound"), Description = L("help.sound"),
                        Value = new Dynamic<string>(() => {
                            string cue = SonarSystem.ResolveCue(category.Name, category.EffectiveSound);
                            var sound = Array.Find(AudioSounds.All, s => s.Id == cue);
                            string text = sound == null ? Loc.T("modsettings.silent") : Loc.T(sound.Name);
                            return string.IsNullOrEmpty(category.Sound.Value) ? Loc.T("sonar.inherit", new { value = text }) : text;
                        }),
                        ValueSetter = value => { category.Sound.Value = (string)value; Preview(SonarSystem.ResolveCue(category.Name, category.EffectiveSound), category.EffectiveVolume); } });
                    void SyncSound() => choice.SetValue(category.Sound.Value == "" ? "" : SonarSystem.ResolveCue(category.Name, category.Sound.Value), silent: true);
                    SyncSound();
                    choice.Listen(choice.OnOpened, e => { if (e.When == EventWhen.Before) SyncSound(); });
                }
                AddSonarNumber(group, category.Volume, () => category.EffectiveVolume, true,
                    category.Sound == null ? null : (Action)(() => Preview(SonarSystem.ResolveCue(category.Name, category.EffectiveSound), category.EffectiveVolume)));
                AddSonarNumber(group, category.Range, () => category.EffectiveRange, true);
                if (category.LoopInterval != null)
                    AddSonarNumber(group, category.LoopInterval, () => category.EffectiveLoopInterval, inherit);
                parent.Add(group);
            }
        }

        private static void AddSonarSwitch(Container parent, ConfigEntry<SonarSwitch> entry, Func<bool> effective, bool inherit)
        {
            if (!inherit)
            {
                parent.Add(new Checkbox(Id(entry)) { Label = SL("key." + entry.Definition.Key), Description = SL("help." + entry.Definition.Key),
                    ValueGetter = effective, ValueSetter = value => entry.Value = value ? SonarSwitch.On : SonarSwitch.Off });
                return;
            }
            var options = Enum.GetValues(typeof(SonarSwitch)).Cast<SonarSwitch>().Select(value => new DropdownOption {
                Id = value.ToString(), Value = value, Label = SL("switch." + value), Description = SL("switch_help." + value) });
            var choice = parent.Add(new Dropdown(Id(entry), options) { Label = SL("key." + entry.Definition.Key), Description = SL("help." + entry.Definition.Key),
                Value = new Dynamic<string>(() => entry.Value == SonarSwitch.Inherit
                    ? Loc.T("sonar.inherit", new { value = Loc.T("sonar.switch." + (effective() ? "On" : "Off")) }) : Loc.T("sonar.switch." + entry.Value)),
                ValueSetter = value => entry.Value = (SonarSwitch)value });
            choice.SetValue(entry.Value, silent: true);
            choice.Listen(choice.OnOpened, e => { if (e.When == EventWhen.Before) choice.SetValue(entry.Value, silent: true); });
        }

        private static void AddSonarNumber(Container parent, ConfigEntry<float> entry, Func<float> effective, bool inherit, Action preview = null)
        {
            string key = entry.Definition.Key;
            bool volume = key == "Volume", seconds = key.EndsWith("Interval");
            double scale = volume ? 100 : 1;
            var range = (AcceptableValueRange<float>)entry.Description.AcceptableValues;
            var slider = parent.Add(new Slider(Id(entry)) { Label = key == "Volume" ? L("key." + key) : SL("key." + key),
                Description = key == "TrackingResponseDistance" ? SL("help.TrackingResponseDistance") : inherit ? SL("help.override") : default,
                Min = volume ? 0 : seconds ? .1 : 1, Max = range.MaxValue * scale,
                Step = volume ? 1 : seconds ? .05 : .5, PageStep = volume ? 10 : seconds ? .25 : 5,
                ValueGetter = () => effective() * scale,
                ValueSetter = value => { entry.Value = (float)(value / scale); preview?.Invoke(); },
                FormatValue = value => {
                    string text = Loc.T("modsettings." + (volume ? "percent" : seconds ? "seconds" : "meters"),
                        new { value = value.ToString("0.##", CultureInfo.CurrentCulture) });
                    return entry.Value < 0 ? Loc.T("sonar.default", new { value = text }) : text;
                } });
            if (inherit) slider.Bind(new InputBinding { Id = "Inherit", Key = Key.Delete, AllowRepeat = false, Description = "sonar.reset_override",
                Action = e => { e.Prevent(); entry.Value = -1; slider.Announce(SpeechElement.Value); } });
        }
    }
}
