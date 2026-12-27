using System;
using System.Collections.Generic;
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

        private static string CategoryLabel(SonarSettings.Definition type)
        {
            string key = "modsettings.key." + type.Name;
            if (type.Cue == null || Loc.Has(key)) return Loc.T(key);
            return SoundPreview.Name(Array.Find(AudioSounds.All, sound => sound.Id == type.Cue));
        }

        private static void BuildSonarProfile(Container parent, SonarSettings.Profile profile)
        {
            var entries = new List<ConfigEntryBase>(profile.Numbers.Values);
            foreach (var pair in profile.Numbers)
                AddSonarNumber(parent, pair.Value, () => profile.Number(pair.Key), profile.Id != SonarProfile.Global,
                    pair.Key.EndsWith("Volume") ? (Action)(() => {
                        float level = profile.Number("Volume");
                        if (pair.Key != "Volume") level *= profile.Number(pair.Key);
                        Preview(pair.Key == "TrackingVolume" ? "ObjectTracking" : "LootVault", level);
                    }) : null);
            foreach (var category in profile.Categories)
            {
                var group = new TreeItem("modsettings:sonar:" + profile.Id + ":" + category.Name)
                {
                    Label = new Dynamic<string>(() => CategoryLabel(category.Type)),
                    Description = category.Name == "QuestObjectives" ? SL("help.QuestObjectives") : default
                };
                bool inherit = profile.Id != SonarProfile.Global;
                AddSonarSwitch(group, category.Focus, () => category.FocusEnabled, inherit);
                AddLoopMode(group, category.Loop, SL("key.Loop"), inherit ? () => category.EffectiveLoop : null);
                AddSonarSwitch(group, category.AutoTrack, () => category.AutoTrackEnabled, inherit);
                AddSonarNumber(group, category.Volume, () => category.EffectiveVolume, true,
                    category.Type.Cue == null ? null : (Action)(() => Preview(category.Type.Cue, category.EffectiveVolume)));
                AddSonarNumber(group, category.Range, () => category.EffectiveRange, true);
                var settings = new List<ConfigEntryBase> { category.Focus, category.Loop, category.AutoTrack, category.Volume, category.Range };
                if (category.ItemLoop != null) settings.Add(category.ItemLoop);
                entries.AddRange(settings);
                AddReset(group, () => ResetEntries(settings));
                parent.Add(group);
            }
            AddReset(parent, () => ResetEntries(entries), () =>
                Loc.T("sonar.reset_profile", new { profile = Loc.T("sonar.profile." + profile.Id) }));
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
            bool volume = key.EndsWith("Volume"), seconds = key.EndsWith("Interval");
            bool loopSpeed = key == "LoopInterval";
            double scale = volume ? 100 : 1;
            var range = (AcceptableValueRange<float>)entry.Description.AcceptableValues;
            var slider = parent.Add(new Slider(Id(entry)) { Label = key == "Volume" ? L("key." + key) : SL("key." + key),
                Description = key == "TrackingResponseDistance" || key == "TrackingVolume" || key == "TrackedLoopVolume" ? SL("help." + key) : inherit ? SL("help.override") : default,
                Min = volume ? 0 : seconds ? .1 : 1, Max = range.MaxValue * scale,
                Step = volume ? 1 : loopSpeed ? .01 : seconds ? .05 : .5, PageStep = volume ? 10 : seconds ? .25 : 5,
                ValueGetter = () => effective() * scale,
                ValueSetter = value => {
                    entry.Value = (float)(value / scale);
                    preview?.Invoke();
                },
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
