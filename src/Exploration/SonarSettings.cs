using System;
using System.Collections.Generic;
using System.IO;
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
            internal ConfigEntry<float> Volume, Range;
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
            internal string EffectiveSound => !string.IsNullOrEmpty(Sound.Value) ? Sound.Value
                : Profile.Id == SonarProfile.Global ? (string)Sound.DefaultValue : Global.EffectiveSound;
            private float Number(ConfigEntry<float> entry, string key, Func<Category, ConfigEntry<float>> select)
            {
                if (entry.Value >= 0) return key == "Range" ? Math.Max(1, entry.Value) : entry.Value;
                if (Profile.Id == SonarProfile.Global || Profile.Numbers[key].Value >= 0) return Profile.Number(key);
                return Global.Number(select(Global), key, select);
            }
            internal float EffectiveVolume => Number(Volume, "Volume", c => c.Volume);
            internal float EffectiveRange => Number(Range, "Range", c => c.Range);
        }

        internal static readonly string[] Names = { "Enemies", "Allies", "Characters", "Rewards", "Healing", "Services", "Travel", "Pickups", "Mechanisms", "Destructibles", "Other" };
        internal static readonly string[] Cues = { "UnitsEnemy", "UnitsAlly", "UnitsNeutral", "LootChest", "LootSingle", "Mechanism", "Transition", "LootGeneric", "Mechanism", "LootEnvironment", "Unknown" };
        internal static readonly List<Profile> Profiles = new List<Profile>();
        internal static readonly List<ConfigEntryBase> Entries = new List<ConfigEntryBase>();
        internal static Category Find(string name, SonarProfile profile) => Profiles[(int)profile].Categories.Find(c => c.Name == name);

        internal static void Initialize(ConfigFile config)
        {
            var saved = new HashSet<ConfigDefinition>();
            string section = "";
            if (File.Exists(config.ConfigFilePath))
                foreach (string raw in File.ReadAllLines(config.ConfigFilePath))
                {
                    string line = raw.Trim();
                    if (line.StartsWith("[") && line.EndsWith("]")) section = line.Substring(1, line.Length - 2);
                    else if (!line.StartsWith("#") && line.IndexOf('=') > 0)
                        saved.Add(new ConfigDefinition(section, line.Substring(0, line.IndexOf('=')).Trim()));
                }
            bool save = config.SaveOnConfigSet;
            config.SaveOnConfigSet = false;
            try
            {
                var migrated = config.Bind("Sonar migration", "Profiles", false, "Internal migration to independent sonar behaviors and profiles.");
                if (!migrated.Value) LegacySonarSettings.Initialize(config);
                Profiles.Clear(); Entries.Clear();
                foreach (SonarProfile id in Enum.GetValues(typeof(SonarProfile)))
                {
                    var profile = new Profile { Id = id };
                    Profiles.Add(profile);
                    string target = "Object sonar profile " + id;
                    void Number(string key, float value, float min, float max) => profile.Numbers.Add(key,
                        Bind(config, target, key, id == SonarProfile.Global ? value : -1, new AcceptableValueRange<float>(id == SonarProfile.Global ? min : -1, max)));
                    Number("Volume", .6f, 0, 1); Number("Range", 25, 1, 60);
                    Number("LoopInterval", 1.6f, .1f, 5);
                    Number("TrackingNearInterval", .5f, .1f, 3); Number("TrackingFarInterval", 1.6f, .1f, 5);
                    // Tracking varies across the category's full audible range, without distance bands.
                    foreach (string key in new[] { "TrackingNearDistance", "TrackingFarDistance" })
                    {
                        var retired = config.Bind(target, key, -1f, "Retired tracking distance threshold.");
                        config.Remove(retired.Definition);
                    }
                    for (int i = 0; i < Names.Length; i++)
                    {
                        if (Names[i] == "Enemies" && id != SonarProfile.Global && id != SonarProfile.Combat) continue;
                        string categorySection = target + " " + Names[i];
                        bool global = id == SonarProfile.Global;
                        var category = new Category { Name = Names[i], Profile = profile,
                            Focus = Bind(config, categorySection, "FocusCue", global ? SonarSwitch.On : SonarSwitch.Inherit),
                            Loop = Bind(config, categorySection, "Loop", global ? SonarSwitch.Off : SonarSwitch.Inherit),
                            Tracking = Bind(config, categorySection, "Tracking", global ? SonarSwitch.On : SonarSwitch.Inherit),
                            Sound = Bind(config, categorySection, "Sound", global ? Cues[i] : ""),
                            Volume = Bind(config, categorySection, "Volume", -1f, new AcceptableValueRange<float>(-1, 1)),
                            Range = Bind(config, categorySection, "Range", -1f, new AcceptableValueRange<float>(-1, 60)) };
                        profile.Categories.Add(category);
                    }
                }
                if (!migrated.Value)
                {
                    void Adopt<T>(ConfigEntry<T> entry, T value) { if (!saved.Contains(entry.Definition)) entry.Value = value; }
                    var global = Profiles[0];
                    Adopt(global.Numbers["Volume"], LegacySonarSettings.GlobalVolume.Value);
                    Adopt(global.Numbers["Range"], LegacySonarSettings.GlobalRange.Value);
                    Adopt(global.Numbers["TrackingNearInterval"], LegacySonarSettings.Near.Value);
                    Adopt(global.Numbers["TrackingFarInterval"], LegacySonarSettings.Far.Value);
                    foreach (var category in global.Categories)
                    {
                        var mode = LegacySonarSettings.GlobalMode.Value;
                        Adopt(category.Focus, mode == SonarMode.Disabled ? SonarSwitch.Off : SonarSwitch.On);
                        Adopt(category.Loop, mode == SonarMode.Always ? SonarSwitch.On : SonarSwitch.Off);
                        Adopt(category.Tracking, mode == SonarMode.Disabled ? SonarSwitch.Off : SonarSwitch.On);
                    }
                    foreach (var profile in Profiles.Skip(1))
                        foreach (var category in profile.Categories)
                        {
                            var old = LegacySonarSettings.Find(category.Name, profile.Id == SonarProfile.Combat);
                            if (old.Mode.Value != SonarMode.Inherit)
                            {
                                Adopt(category.Focus, old.EffectiveMode == SonarMode.Disabled ? SonarSwitch.Off : SonarSwitch.On);
                                Adopt(category.Loop, old.EffectiveMode == SonarMode.Always ? SonarSwitch.On : SonarSwitch.Off);
                                Adopt(category.Tracking, old.EffectiveMode == SonarMode.Disabled ? SonarSwitch.Off : SonarSwitch.On);
                            }
                            int index = Array.IndexOf(Names, category.Name);
                            if (old.Sound.Value != Cues[index]) Adopt(category.Sound, old.Sound.Value);
                            Adopt(category.Volume, old.Volume.Value);
                            Adopt(category.Range, old.Range.Value);
                        }
                    foreach (var entry in config.Where(p => p.Key.Section == "Object sonar" || p.Key.Section.StartsWith("Object sonar in combat ") || p.Key.Section.StartsWith("Object sonar outside combat ")).ToArray())
                        config.Remove(entry.Key);
                    migrated.Value = true;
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

        private static ConfigEntry<T> Bind<T>(ConfigFile config, string section, string key, T value, AcceptableValueBase range = null)
        {
            var entry = config.Bind(section, key, value, new ConfigDescription("Object sonar " + key + ". Inherit or -1 uses the default.", range));
            Entries.Add(entry);
            return entry;
        }
    }
}
