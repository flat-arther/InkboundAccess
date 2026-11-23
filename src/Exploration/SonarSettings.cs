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
                var rangesMigrated = config.Bind("Sonar migration", "QuestObjectivesAndRanges", false, "Internal migration to quest loop defaults and separate tracking range.");
                bool migrateLegacy = !migrated.Value && saved.Any(d => d.Section == "Object sonar"
                    || d.Section.StartsWith("Object sonar in combat ") || d.Section.StartsWith("Object sonar outside combat ")
                    || d.Section == "Sonar" || d.Section.StartsWith("Sonar ") && d.Section != "Sonar migration");
                if (migrateLegacy) LegacySonarSettings.Initialize(config);
                Profiles.Clear(); Entries.Clear();
                foreach (SonarProfile id in Enum.GetValues(typeof(SonarProfile)))
                {
                    var profile = new Profile { Id = id };
                    Profiles.Add(profile);
                    string target = "Object sonar profile " + id;
                    void Number(string key, float value, float min, float max) => profile.Numbers.Add(key,
                        Bind(config, target, key, DefaultNumber(id, key, value), new AcceptableValueRange<float>(id == SonarProfile.Global ? min : -1, max)));
                    Number("Volume", .4f, 0, 1); Number("LoopRange", 40, 1, 90);
                    void MigrateRange(ConfigEntry<float> entry, string oldSection, bool global)
                    {
                        var old = config.Bind(oldSection, "Range", global ? 25f : -1f, "Retired shared sonar range.");
                        if (!rangesMigrated.Value && !saved.Contains(entry.Definition) && saved.Contains(old.Definition))
                            entry.Value = global && Math.Abs(old.Value - 25) < .001f ? 40 : old.Value;
                        config.Remove(old.Definition);
                    }
                    MigrateRange(profile.Numbers["LoopRange"], target, id == SonarProfile.Global);
                    var oldInterval = config.Bind(target, "LoopInterval", -1f, "Retired shared loop interval; categories now own their timing.");
                    config.Remove(oldInterval.Definition);
                    Number("TrackingNearInterval", .2f, .1f, 3); Number("TrackingFarInterval", 1.6f, .1f, 5);
                    Number("TrackingResponseDistance", 40, 1, 100);
                    // Tracking responsiveness is independent of the internal audibility limit.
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
                            Loop = Bind(config, categorySection, "Loop", DefaultLoop(id, Names[i])),
                            Tracking = Bind(config, categorySection, "Tracking", global ? SonarSwitch.On : SonarSwitch.Inherit),
                            Sound = Names[i] == "QuestObjectives" ? null : Bind(config, categorySection, "Sound",
                                global || id == SonarProfile.Run && Names[i] == "Destructibles" ? Cues[i] : ""),
                            Volume = Bind(config, categorySection, "Volume", -1f, new AcceptableValueRange<float>(-1, 1)),
                            Range = Bind(config, categorySection, "LoopRange", -1f, new AcceptableValueRange<float>(-1, 90)),
                            LoopInterval = Names[i] == "QuestObjectives" ? null : Bind(config, categorySection, "LoopInterval", global ? LoopIntervals[i] : -1,
                                new AcceptableValueRange<float>(global ? .1f : -1, 5)) };
                        MigrateRange(category.Range, categorySection, false);
                        if (!rangesMigrated.Value && !global && category.Loop.Value == SonarSwitch.Inherit)
                            category.Loop.Value = DefaultLoop(id, Names[i]);
                        profile.Categories.Add(category);
                    }
                    // Consolidate old environment-interaction controls into Services. Explicit
                    // Services preferences win; otherwise retain a saved Mechanisms preference.
                    var services = profile.Categories.Find(c => c.Name == "Services");
                    bool HasSavedServiceValue(ConfigEntryBase entry) => saved.Contains(entry.Definition)
                        || ReferenceEquals(entry, services.Range) && saved.Contains(new ConfigDefinition(target + " Services", "Range"));
                    void Merge<T>(ConfigEntry<T> entry)
                    {
                        var old = config.Bind(target + " Mechanisms", entry.Definition.Key, entry.Value, "Retired separate interaction category.");
                        if (!HasSavedServiceValue(entry) && saved.Contains(old.Definition)) entry.Value = old.Value;
                        config.Remove(old.Definition);
                    }
                    Merge(services.Focus); Merge(services.Loop); Merge(services.Tracking);
                    Merge(services.Sound); Merge(services.Volume); Merge(services.Range); Merge(services.LoopInterval);
                    var oldMechanismRange = config.Bind(target + " Mechanisms", "Range", -1f, "Retired shared range.");
                    if (!HasSavedServiceValue(services.Range) && !saved.Contains(new ConfigDefinition(target + " Mechanisms", "LoopRange"))
                        && saved.Contains(oldMechanismRange.Definition)) services.Range.Value = oldMechanismRange.Value;
                    config.Remove(oldMechanismRange.Definition);
                }
                if (migrateLegacy)
                {
                    void Adopt<T>(ConfigEntry<T> entry, T value) { if (!saved.Contains(entry.Definition)) entry.Value = value; }
                    var global = Profiles[0];
                    Adopt(global.Numbers["Volume"], LegacySonarSettings.GlobalVolume.Value);
                    if (Math.Abs(LegacySonarSettings.GlobalRange.Value - 25) > .001f)
                        Adopt(global.Numbers["LoopRange"], LegacySonarSettings.GlobalRange.Value);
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
                            if (old == null) continue;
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
                }
                migrated.Value = true;
                rangesMigrated.Value = true;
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
