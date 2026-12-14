using System;
using System.Collections.Generic;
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
            internal Definition Type;
            internal string Name => Type.Name;
            internal Profile Profile;
            internal ConfigEntry<SonarSwitch> Focus, Loop, Tracking;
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

        // Independent of the scanner tree. Order here is the settings order.
        internal sealed class Definition
        {
            internal readonly string Name, Cue;
            internal readonly float Interval;
            internal Definition(string name, string cue, float interval)
            {
                Name = name; Cue = cue; Interval = interval;
            }
        }

        internal static readonly Definition[] Definitions =
        {
            new Definition("Enemies", "UnitsEnemy", .65f),
            new Definition("Allies", "UnitsAlly", 1f),
            new Definition("Characters", "UnitsNeutral", .55f),
            new Definition("Loot", "LootLoose", 1f),
            new Definition("CombatPickups", "LootCombat", .45f),
            new Definition("Healing", "LootSingle", .6f),
            new Definition("Services", "Mechanism", 1.8f),
            new Definition("Travel", "Transition", 1.6f),
            new Definition("Destructibles", "LootEnvironment", 1.2f),
            new Definition("Other", "Mechanism", 1.8f),
            new Definition("QuestObjectives", null, 0)
        };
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
                var mutedGlobal = new HashSet<string>();
                foreach (SonarProfile id in Enum.GetValues(typeof(SonarProfile)))
                {
                    var profile = new Profile { Id = id };
                    Profiles.Add(profile);
                    string target = "Object sonar profile " + id;
                    void Number(string key, float value, float min, float max) => profile.Numbers.Add(key,
                        Bind(config, target, key, DefaultNumber(id, key, value), new AcceptableValueRange<float>(id == SonarProfile.Global ? min : -1, max)));
                    Number("Volume", .6f, 0, 1); Number("LoopRange", 40, 1, 90);
                    Number("TrackingNearInterval", .2f, .1f, 3); Number("TrackingFarInterval", 1.6f, .1f, 5);
                    Number("TrackingResponseDistance", 40, 1, 100);
                    var loot = TakeLegacy(config, id, "Rewards", .8f, "LootChest");
                    var pickups = TakeLegacy(config, id, "Pickups", .45f, "LootGeneric");
                    foreach (var pair in pickups)
                        if (!loot.ContainsKey(pair.Key)) loot.Add(pair.Key, pair.Value);
                    foreach (var old in RetiredLoot)
                        foreach (var pair in TakeLegacy(config, id, old.Name, old.Interval, old.Cue))
                            if (!loot.ContainsKey(pair.Key)) loot.Add(pair.Key, pair.Value);
                    foreach (var type in Definitions)
                    {
                        if (type.Name == "Enemies" && id != SonarProfile.Global && id != SonarProfile.Combat) continue;
                        string categorySection = target + " " + type.Name;
                        bool global = id == SonarProfile.Global;
                        var category = new Category { Type = type, Profile = profile,
                            Focus = Bind(config, categorySection, "FocusCue", global ? SonarSwitch.On : SonarSwitch.Inherit),
                            Loop = Bind(config, categorySection, "Loop", DefaultLoop(id, type.Name)),
                            Tracking = Bind(config, categorySection, "Tracking", global ? SonarSwitch.On : SonarSwitch.Inherit),
                            Volume = Bind(config, categorySection, "Volume", -1f, new AcceptableValueRange<float>(-1, 1)),
                            Range = Bind(config, categorySection, "LoopRange", -1f, new AcceptableValueRange<float>(-1, 90)),
                            LoopInterval = type.Name == "QuestObjectives" ? null : Bind(config, categorySection, "LoopInterval", global ? type.Interval : -1,
                                new AcceptableValueRange<float>(global ? .1f : -1, 5)) };
                        // Retire the picker, translating Silent into editable behavior switches.
                        var oldSound = config.Bind(categorySection, "Sound", "");
                        string sound = oldSound.Value;
                        config.Remove(oldSound.Definition);
                        if (type.Name == "Loot" || type.Name == "CombatPickups")
                        {
                            var previous = type.Name == "Loot" ? loot : pickups;
                            if (sound.Length == 0 && previous.TryGetValue("Sound", out string legacySound)) sound = legacySound;
                            foreach (var entry in new ConfigEntryBase[] { category.Focus, category.Loop, category.Tracking,
                                category.Volume, category.Range, category.LoopInterval })
                                if (previous.TryGetValue(entry.Definition.Key, out string value))
                                    entry.SetSerializedValue(value);
                        }
                        if (string.Equals(sound, "silent", StringComparison.OrdinalIgnoreCase)
                            || sound.Length == 0 && mutedGlobal.Contains(type.Name))
                        {
                            if (global) mutedGlobal.Add(type.Name);
                            category.Focus.Value = category.Loop.Value = category.Tracking.Value = SonarSwitch.Off;
                        }
                        profile.Categories.Add(category);
                    }
                }
                foreach (var entry in Entries)
                {
                    if (entry is ConfigEntry<float> number) number.SettingChanged += (s, e) => SonarSystem.SettingsChanged();
                    else if (entry is ConfigEntry<SonarSwitch> toggle) toggle.SettingChanged += (s, e) => SonarSystem.SettingsChanged();
                }
            }
            finally { config.SaveOnConfigSet = save; config.Save(); }
        }

        // Prefer the former catch-all settings when individual loot overrides conflict.
        private static readonly Definition[] RetiredLoot =
        {
            new Definition("OtherLoot", "LootLoose", 2.75f),
            new Definition("VestigeDrafts", "LootVault", 1.1f),
            new Definition("Vestiges", "LootVestige", 1.6f),
            new Definition("BindingRewards", "LootBinding", .9f),
            new Definition("GlyphGlobules", "LootGlyphs", 1.85f),
            new Definition("KwillingCages", "LootKwillings", 2.1f),
            new Definition("PotionSupply", "LootPotionStand", 1.35f),
            new Definition("Potions", "LootPotion", 2.4f),
            new Definition("FishingSpots", "LootFishingSpot", 3f),
            new Definition("Fish", "LootFish", 2.25f)
        };

        // Bind and remove the retired keys once so BepInEx also drops them from
        // its unbound entries. Copy overrides, leaving new defaults intact.
        private static Dictionary<string, string> TakeLegacy(ConfigFile config, SonarProfile profile, string group, float interval, string defaultCue)
        {
            var values = new Dictionary<string, string>();
            foreach (string key in new[] { "FocusCue", "Loop", "Tracking", "Sound", "Volume", "LoopRange", "LoopInterval" })
            {
                var old = config.Bind("Object sonar profile " + profile + " " + group, key, "");
                string value = old.Value;
                config.Remove(old.Definition);
                if (string.IsNullOrEmpty(value)) continue;
                if (key == "Sound" && (value == "ByObject" || value == defaultCue)) continue;
                if (key == "LoopInterval" && float.TryParse(value, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out float seconds) && seconds == interval
                    && profile == SonarProfile.Global) continue;
                if (value == "-1" || value == "Inherit"
                    || key == "Loop" && value == DefaultLoop(profile, group).ToString()
                    || (key == "FocusCue" || key == "Tracking") && profile == SonarProfile.Global && value == "On") continue;
                values[key] = value;
            }
            return values;
        }

        private static SonarSwitch DefaultLoop(SonarProfile profile, string name) =>
            profile == SonarProfile.Run && name == "Allies" ? SonarSwitch.Inherit :
            profile == SonarProfile.Run || profile == SonarProfile.Atheneum && name == "QuestObjectives"
                ? SonarSwitch.On : SonarSwitch.Off;

        private static float DefaultNumber(SonarProfile profile, string key, float global)
        {
            if (profile == SonarProfile.Global) return global;
            if (profile == SonarProfile.Combat && key == "TrackingNearInterval") return .25f;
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
