using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx.Configuration;

namespace InkboundAccess.Exploration
{
    internal enum SonarMode { Inherit, Disabled, SelectedOnly, Always }

    /// <summary>Shared scanner/sonar preferences. Negative numeric overrides mean inherit.</summary>
    internal static class SonarSettings
    {
        internal sealed class Category
        {
            internal string Name;
            internal bool Combat;
            internal ConfigEntry<SonarMode> Mode;
            internal ConfigEntry<string> Sound;
            internal ConfigEntry<float> Volume, Range;
            internal SonarMode EffectiveMode => Mode.Value == SonarMode.Inherit ? GlobalMode.Value : Mode.Value;
            internal float EffectiveVolume => Volume.Value < 0 ? GlobalVolume.Value : Volume.Value;
            internal float EffectiveRange => Range.Value < 0 ? GlobalRange.Value : Math.Max(1, Range.Value);
        }

        internal static ConfigEntry<SonarMode> GlobalMode;
        internal static ConfigEntry<float> GlobalVolume, GlobalRange, Near, Far;
        internal static readonly List<Category> Categories = new List<Category>();
        internal static readonly string[] Names = { "Enemies", "Allies", "Characters", "Rewards", "Healing", "Services", "Travel", "Pickups", "Mechanisms", "Destructibles", "Other" };
        internal static readonly string[] Cues = { "UnitsEnemy", "UnitsAlly", "UnitsNeutral", "LootChest", "LootSingle", "Mechanism", "Transition", "LootGeneric", "Mechanism", "LootEnvironment", "Unknown" };
        internal static Category Find(string name, bool combat) => Categories.Find(c => c.Name == name && c.Combat == combat);

        internal static void Initialize(ConfigFile config)
        {
            // Capture saved keys before Bind writes defaults. New-format values always win migration.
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
                GlobalMode = config.Bind("Object sonar", "Mode", SonarMode.SelectedOnly,
                    "Default playback: Disabled, SelectedOnly or Always.");
                if (GlobalMode.Value == SonarMode.Inherit) GlobalMode.Value = SonarMode.SelectedOnly;
                GlobalVolume = Number(config, "Object sonar", "Volume", .6f, 0, 1);
                GlobalRange = Number(config, "Object sonar", "Range", 25, 1, 60);
                Near = Number(config, "Object sonar", "NearPulseInterval", .5f, .05f, 3);
                Far = Number(config, "Object sonar", "FarPulseInterval", 1.6f, .05f, 5);
                var slowCadence = config.Bind("Sonar migration", "SlowCadence", false, "Internal migration to slower shared pulse defaults.");
                // Replace the preceding stock fast cadence, preserving customized pairs.
                if (!slowCadence.Value && Math.Abs(Near.Value - .14f) < .0001f && Math.Abs(Far.Value - .8f) < .0001f)
                { Near.Value = .5f; Far.Value = 1.6f; }
                slowCadence.Value = true;
                foreach (string key in new[] { "NearPeriod", "FarPeriod", "PulseInterval" })
                {
                    var retired = config.Bind("Object sonar", key, 1f, "Retired sonar timing.");
                    config.Remove(retired.Definition);
                }
                var migrated = config.Bind("Sonar migration", "CategoryModes", false, "Internal migration to shared object sound settings.");
                bool legacy = !migrated.Value && saved.Any(d => d.Section == "Sonar in combat" || d.Section == "Sonar out of combat");
                var oldValues = new Dictionary<ConfigDefinition, object>();
                T Old<T>(string s, string key, T fallback)
                {
                    var definition = new ConfigDefinition(s, key);
                    if (oldValues.TryGetValue(definition, out var cached)) return (T)cached;
                    var entry = config.Bind(s, key, fallback, "Legacy object sonar preference.");
                    T value = entry.Value;
                    oldValues[definition] = value;
                    config.Remove(entry.Definition);
                    return value;
                }
                void Migrate<T>(ConfigEntry<T> entry, T value)
                {
                    if (!saved.Contains(entry.Definition)) entry.Value = value;
                }
                if (legacy)
                {
                    Migrate(GlobalVolume, Old("Sonar out of combat", "Volume", .6f));
                    Migrate(GlobalRange, Old("Sonar out of combat", "Range", 25f));
                    Old("Sonar out of combat", "NearPeriod", .5f);
                    Old("Sonar out of combat", "FarPeriod", 1.6f);
                    Migrate(GlobalMode, Old("Sonar out of combat", "SelectedOnly", true) ? SonarMode.SelectedOnly : SonarMode.Always);
                }
                Categories.Clear();
                foreach (bool combat in new[] { true, false })
                {
                    string oldSection = combat ? "Sonar in combat" : "Sonar out of combat";
                    bool enabled = !legacy || Old(oldSection, "Enabled", true);
                    bool selected = !legacy || Old(oldSection, "SelectedOnly", true);
                    float volume = legacy ? Old(oldSection, "Volume", .6f) : GlobalVolume.Value;
                    float range = legacy ? Old(oldSection, "Range", 25f) : GlobalRange.Value;
                    float enemyVolume = legacy ? Old(oldSection, "EnemyVolume", .6f) : volume;
                    if (legacy && combat) { Old(oldSection, "NearPeriod", .5f); Old(oldSection, "FarPeriod", 1.6f); }
                    for (int i = 0; i < Names.Length; i++)
                    {
                        string name = Names[i];
                        bool categoryOn = !legacy || Old(oldSection + " categories", name, !combat || (name != "Characters" && name != "Travel"));
                        if (!combat && name == "Enemies") continue;
                        string target = "Object sonar " + (combat ? "in combat " : "outside combat ") + name;
                        var category = new Category { Name = name, Combat = combat,
                            Mode = config.Bind(target, "Mode", SonarMode.Inherit, "Inherit the shared mode or override this category."),
                            Sound = config.Bind(target, "Sound", Cues[i], "AudioSounds cue ID."),
                            Volume = Number(config, target, "Volume", -1, -1, 1),
                            Range = Number(config, target, "Range", -1, -1, 60) };
                        Categories.Add(category);
                        if (!legacy) continue;
                        var mode = enabled && categoryOn ? (selected ? SonarMode.SelectedOnly : SonarMode.Always) : SonarMode.Disabled;
                        Migrate(category.Mode, mode == GlobalMode.Value ? SonarMode.Inherit : mode);
                        float v = name == "Enemies" ? enemyVolume : volume;
                        Migrate(category.Volume, v == GlobalVolume.Value ? -1 : v);
                        Migrate(category.Range, range == GlobalRange.Value ? -1 : range);
                        // Shared legacy cue/selection values are needed for both contexts.
                        string cue = config.Bind("Sonar sounds", name, Cues[i], "Legacy cue.").Value;
                        bool selection = config.Bind("Sonar selection categories", name, true, "Legacy selection.").Value;
                        bool selectionPings = config.Bind("Sonar", "SelectionPings", true, "Legacy selection.").Value;
                        string resolvedCue = SonarSystem.ResolveCue(name, cue);
                        Migrate(category.Sound, resolvedCue == "silent" ? Cues[i] : resolvedCue);
                        if (resolvedCue == "silent" || (!selectionPings || !selection) && mode == SonarMode.SelectedOnly)
                            Migrate(category.Mode, SonarMode.Disabled);
                    }
                }
                if (legacy)
                    foreach (var entry in config.Where(p => p.Key.Section == "Sonar sounds" || p.Key.Section == "Sonar selection categories" || p.Key.Section == "Sonar").ToArray())
                        config.Remove(entry.Key);
                migrated.Value = true;
                foreach (var entry in config.Where(p => p.Key.Section.StartsWith("Object sonar")).Select(p => p.Value))
                {
                    if (entry is ConfigEntry<float> number) number.SettingChanged += (s, e) => SonarSystem.Reset();
                    else if (entry is ConfigEntry<string> sound) sound.SettingChanged += (s, e) => SonarSystem.Reset();
                    else if (entry is ConfigEntry<SonarMode> mode) mode.SettingChanged += (s, e) => {
                        if (mode == GlobalMode && mode.Value == SonarMode.Inherit) mode.Value = SonarMode.SelectedOnly;
                        SonarSystem.Reset();
                    };
                }
            }
            finally { config.SaveOnConfigSet = save; config.Save(); }
        }

        private static ConfigEntry<float> Number(ConfigFile config, string section, string key, float value, float min, float max) =>
            config.Bind(section, key, value, new ConfigDescription("Object sonar " + key + "; -1 inherits for category overrides.", new AcceptableValueRange<float>(min, max)));
    }
}
