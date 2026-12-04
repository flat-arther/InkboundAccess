using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;

namespace InkboundAccess.Exploration
{
    internal enum SonarProfile { Global, Atheneum, Run, Combat }
    internal enum SonarSwitch { Inherit, Off, On }

    internal static class SonarSettings
    {
        internal sealed class Profile
        {
            internal SonarProfile Id;
            internal readonly Dictionary<string, ConfigEntry<float>> Numbers = new Dictionary<string, ConfigEntry<float>>();
            internal readonly List<Category> Categories = new List<Category>();
            internal float Number(string key)
            {
                float value = Numbers[key].Value;
                if (value < 0) value = Id == SonarProfile.Global ? (float)Numbers[key].DefaultValue : Profiles[0].Number(key);
                return key == "Volume" ? Math.Max(0, value) : Math.Max(key.EndsWith("Interval") ? .1f : 1, value);
            }
        }

        internal sealed class Category
        {
            internal string Name;
            internal Profile Profile;
            internal ConfigEntry<SonarSwitch> Focus, Loop, Tracking;
            internal ConfigEntry<string> Sound;
            internal ConfigEntry<float> Volume, Range, LoopInterval;
            private Category Global => Profiles[0].Categories.Find(c => c.Name == Name);
            private bool Enabled(ConfigEntry<SonarSwitch> entry, Func<Category, ConfigEntry<SonarSwitch>> select)
            {
                if (entry.Value != SonarSwitch.Inherit) return entry.Value == SonarSwitch.On;
                return Profile.Id == SonarProfile.Global ? (SonarSwitch)entry.DefaultValue == SonarSwitch.On
                    : Global.Enabled(select(Global), select);
            }
            internal bool FocusEnabled => Enabled(Focus, c => c.Focus);
            internal bool LoopEnabled => Enabled(Loop, c => c.Loop);
            internal bool TrackingEnabled => Enabled(Tracking, c => c.Tracking);
            internal string EffectiveSound => Sound == null ? null : !string.IsNullOrEmpty(Sound.Value) ? Sound.Value
                : Profile.Id == SonarProfile.Global ? (string)Sound.DefaultValue : Global.EffectiveSound;
            private float Number(ConfigEntry<float> entry, string key, Func<Category, ConfigEntry<float>> select)
            {
                if (entry.Value >= 0) return key == "LoopRange" ? Math.Max(1, entry.Value) : entry.Value;
                if (Profile.Id == SonarProfile.Global || Profile.Numbers[key].Value >= 0) return Profile.Number(key);
                return Global.Number(select(Global), key, select);
            }
            internal float EffectiveVolume => Number(Volume, "Volume", c => c.Volume);
            internal float EffectiveRange => Number(Range, "LoopRange", c => c.Range);
            internal float EffectiveLoopInterval => LoopInterval == null ? 0 : LoopInterval.Value < 0
                ? Global.EffectiveLoopInterval : Math.Max(.1f, LoopInterval.Value);
        }

        internal const float TrackingRange = 200;
        internal static readonly string[] Names = { "Enemies", "Allies", "Characters", "Rewards", "Healing", "Services", "Travel", "Pickups", "Destructibles", "Other", "QuestObjectives" };
        internal static readonly string[] Cues = { "UnitsEnemy", "UnitsAlly", "UnitsNeutral", "LootChest", "LootSingle", "Mechanism", "Transition", "LootGeneric", "LootEnvironment", "Unknown", "" };
        private static readonly float[] LoopIntervals = { .65f, 1f, .55f, .8f, .6f, 1.8f, 1.6f, .45f, 1.2f, 1.8f };
        internal static readonly List<Profile> Profiles = new List<Profile>();
        internal static readonly List<ConfigEntryBase> Entries = new List<ConfigEntryBase>();
        internal static Category Find(string name, SonarProfile profile) => Profiles[(int)profile].Categories.Find(c => c.Name == name);

        internal static void Initialize(ConfigFile config)
        {
            bool save = config.SaveOnConfigSet;
            config.SaveOnConfigSet = false;
            try
            {
                Profiles.Clear(); Entries.Clear();
                foreach (SonarProfile id in Enum.GetValues(typeof(SonarProfile)))
                {
                    var profile = new Profile { Id = id };
                    Profiles.Add(profile);
                    string target = "Object sonar profile " + id;
                    void Number(string key, float value, float min, float max) => profile.Numbers.Add(key,
                        Bind(config, target, key, DefaultNumber(id, key, value), new AcceptableValueRange<float>(id == SonarProfile.Global ? min : -1, max)));
                    Number("Volume", .4f, 0, 1); Number("LoopRange", 40, 1, 90);
                    Number("TrackingNearInterval", .2f, .1f, 3); Number("TrackingFarInterval", 1.6f, .1f, 5);
                    Number("TrackingResponseDistance", 40, 1, 100);
                    for (int i = 0; i < Names.Length; i++)
                    {
                        if (Names[i] == "Enemies" && id != SonarProfile.Global && id != SonarProfile.Combat) continue;
                        string categorySection = target + " " + Names[i];
                        bool global = id == SonarProfile.Global;
                        var category = new Category { Name = Names[i], Profile = profile,
                            Focus = Bind(config, categorySection, "FocusCue", global ? SonarSwitch.On : SonarSwitch.Inherit),
                            Loop = Bind(config, categorySection, "Loop", DefaultLoop(id, Names[i])),
                            Tracking = Bind(config, categorySection, "Tracking", global ? SonarSwitch.On : SonarSwitch.Inherit),
                            Sound = Names[i] == "QuestObjectives" ? null : Bind(config, categorySection, "Sound",
                                global || id == SonarProfile.Run && Names[i] == "Destructibles" ? Cues[i] : ""),
                            Volume = Bind(config, categorySection, "Volume", -1f, new AcceptableValueRange<float>(-1, 1)),
                            Range = Bind(config, categorySection, "LoopRange", -1f, new AcceptableValueRange<float>(-1, 90)),
                            LoopInterval = Names[i] == "QuestObjectives" ? null : Bind(config, categorySection, "LoopInterval", global ? LoopIntervals[i] : -1,
                                new AcceptableValueRange<float>(global ? .1f : -1, 5)) };
                        profile.Categories.Add(category);
                    }
                }
                foreach (var entry in Entries)
                {
                    if (entry is ConfigEntry<float> number) number.SettingChanged += (s, e) => SonarSystem.SettingsChanged();
                    else if (entry is ConfigEntry<string> sound) sound.SettingChanged += (s, e) => SonarSystem.SettingsChanged();
                    else if (entry is ConfigEntry<SonarSwitch> toggle) toggle.SettingChanged += (s, e) => SonarSystem.SettingsChanged();
                }
            }
            finally { config.SaveOnConfigSet = save; config.Save(); }
        }

        private static SonarSwitch DefaultLoop(SonarProfile profile, string name) =>
            profile == SonarProfile.Run && name == "Allies" ? SonarSwitch.Inherit :
            profile == SonarProfile.Run || profile == SonarProfile.Atheneum && name == "QuestObjectives"
                ? SonarSwitch.On : SonarSwitch.Off;

        private static float DefaultNumber(SonarProfile profile, string key, float global)
        {
            if (profile == SonarProfile.Global) return global;
            if (profile == SonarProfile.Combat && key == "TrackingNearInterval") return .1f;
            if (profile == SonarProfile.Combat && key == "TrackingResponseDistance") return 20;
            return -1;
        }

        private static ConfigEntry<T> Bind<T>(ConfigFile config, string section, string key, T value, AcceptableValueBase range = null)
        {
            var entry = config.Bind(section, key, value, new ConfigDescription("Object sonar " + key + ". Inherit or -1 uses the default.", range));
            Entries.Add(entry);
            return entry;
        }
    }
}
