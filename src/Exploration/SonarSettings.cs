using System;
using System.Collections.Generic;
using BepInEx.Configuration;

namespace InkboundAccess.Exploration
{
    internal enum SonarProfile { Global, Atheneum, Run, Combat }
    internal enum SonarSwitch { Inherit, Off, On }

    internal enum AudioLoopMode { Off, WhileMoving, Always, Inherit }

    internal static class AudioLoopModes
    {
        internal static AudioLoopMode Next(this AudioLoopMode mode) =>
            mode == AudioLoopMode.Off ? AudioLoopMode.WhileMoving :
            mode == AudioLoopMode.WhileMoving ? AudioLoopMode.Always : AudioLoopMode.Off;
    }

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
                return key.EndsWith("Volume") ? Math.Max(0, value) : Math.Max(key.EndsWith("Interval") ? .1f : 1, value);
            }
        }

        internal sealed class Category
        {
            internal Definition Type;
            internal string Name => Type.Name;
            internal Profile Profile;
            internal ConfigEntry<SonarSwitch> Focus, AutoTrack;
            internal ConfigEntry<AudioLoopMode> Loop;
            // A quest marker or chest tag can put only part of this category under M.
            internal ConfigEntry<AudioLoopMode> ItemLoop;
            internal AudioLoopMode ModeFor(ScanItem item) => ItemLoop != null && ItemLoop.Value != AudioLoopMode.Inherit && item.In("items")
                ? ItemLoop.Value : EffectiveLoop;
            internal bool LoopsFor(ScanItem item) => ModeFor(item) != AudioLoopMode.Off;
            internal ConfigEntry<float> Volume, Range;
            private Category Global => Profiles[0].Categories.Find(c => c.Name == Name);
            private bool Enabled(ConfigEntry<SonarSwitch> entry, Func<Category, ConfigEntry<SonarSwitch>> select)
            {
                if (entry.Value != SonarSwitch.Inherit) return entry.Value == SonarSwitch.On;
                return Profile.Id == SonarProfile.Global ? (SonarSwitch)entry.DefaultValue == SonarSwitch.On
                    : Global.Enabled(select(Global), select);
            }
            internal bool FocusEnabled => Enabled(Focus, c => c.Focus);
            internal AudioLoopMode EffectiveLoop => Loop.Value != AudioLoopMode.Inherit ? Loop.Value
                : Profile.Id == SonarProfile.Global ? (AudioLoopMode)Loop.DefaultValue : Global.EffectiveLoop;
            internal bool LoopEnabled => EffectiveLoop != AudioLoopMode.Off;
            internal bool AutoTrackEnabled => Enabled(AutoTrack, c => c.AutoTrack);
            private float Number(ConfigEntry<float> entry, string key, Func<Category, ConfigEntry<float>> select)
            {
                if (entry.Value >= 0) return key == "LoopRange" ? Math.Max(1, entry.Value) : entry.Value;
                if (Profile.Id == SonarProfile.Global || Profile.Numbers[key].Value >= 0) return Profile.Number(key);
                return Global.Number(select(Global), key, select);
            }
            internal float EffectiveVolume => Number(Volume, "Volume", c => c.Volume);
            internal float EffectiveRange => Number(Range, "LoopRange", c => c.Range);
        }

        internal const float TrackingRange = 200;

        // Independent of the scanner tree. Order here is the settings order.
        internal sealed class Definition
        {
            internal readonly string Name, Cue;
            internal bool ItemsOnly => Name == "Loot" || Name == "Healing" || Name == "Services" || Name == "CombatPickups";
            internal Definition(string name, string cue)
            {
                Name = name; Cue = cue;
            }
        }

        internal static readonly Definition[] Definitions =
        {
            new Definition("Enemies", "UnitsEnemy"),
            new Definition("Allies", "UnitsAlly"),
            new Definition("Characters", "UnitsNeutral"),
            new Definition("Loot", "LootLoose"),
            new Definition("CombatPickups", "LootCombat"),
            new Definition("Healing", "LootSingle"),
            new Definition("Services", "Mechanism"),
            new Definition("Travel", "Transition"),
            new Definition("Destructibles", "LootEnvironment"),
            new Definition("Other", "Mechanism"),
            new Definition("QuestObjectives", null)
        };
        internal static readonly List<Profile> Profiles = new List<Profile>();
        internal static readonly List<ConfigEntryBase> Entries = new List<ConfigEntryBase>();
        internal static Category Find(string name, SonarProfile profile) => Profiles[(int)profile].Categories.Find(c => c.Name == name);

        internal static AudioLoopMode CycleLoop(string name, SonarProfile profile)
        {
            var category = Find(name, profile);
            return category.Loop.Value = category.EffectiveLoop.Next();
        }

        internal static AudioLoopMode CycleItemLoops(SonarProfile profile, bool nearbyMismatch)
        {
            var categories = Profiles[(int)profile].Categories;
            var current = Find("Loot", profile).EffectiveLoop;
            bool mixed = nearbyMismatch || categories.Exists(c => c.Type.ItemsOnly && c.EffectiveLoop != current);
            var next = mixed ? AudioLoopMode.Off : current.Next();
            var config = categories[0].Loop.ConfigFile;
            bool save = config.SaveOnConfigSet;
            config.SaveOnConfigSet = false;
            try
            {
                foreach (var category in categories)
                {
                    if (category.Type.ItemsOnly) category.Loop.Value = next;
                    else if (category.ItemLoop != null)
                        category.ItemLoop.Value = category.EffectiveLoop == next ? AudioLoopMode.Inherit : next;
                }
            }
            finally { config.SaveOnConfigSet = save; if (save) config.Save(); }
            return next;
        }

        private static ConfigEntry<AudioLoopMode> BindLoop(ConfigFile config, string section, string key, AudioLoopMode fallback)
        {
            if (config.ContainsKey(new ConfigDefinition(section, key)))
                return Bind(config, section, key, fallback);
            // Read the old On/Off/Inherit values before BepInEx parses the new enum.
            var saved = config.Bind(section, key, "");
            string value = saved.Value;
            config.Remove(saved.Definition);
            var entry = Bind(config, section, key, fallback);
            if (value.Length != 0) entry.SetSerializedValue(value == "On" ? "WhileMoving" : value);
            return entry;
        }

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
                    Number("Volume", .8f, 0, 1); Number("LoopRange", 25, 1, 90);
                    if (id == SonarProfile.Global)
                    {
                        Number("LoopInterval", .59f, .1f, 5);
                        config.Remove(config.Bind(target, "LoopNearInterval", "").Definition);
                        config.Remove(config.Bind(target, "LoopFarInterval", "").Definition);
                    }
                    else config.Remove(config.Bind(target, "LoopInterval", "").Definition);
                    Number("TrackingNearInterval", .2f, .1f, 3); Number("TrackingFarInterval", 1.6f, .1f, 5);
                    Number("TrackingResponseDistance", 40, 1, 100);
                    Number("TrackingVolume", .5f, 0, 1);
                    Number("TrackedLoopVolume", .5f, 0, 1);
                    var loot = TakeLegacy(config, id, "Rewards", "LootChest");
                    var pickups = TakeLegacy(config, id, "Pickups", "LootGeneric");
                    foreach (var pair in pickups)
                        if (!loot.ContainsKey(pair.Key)) loot.Add(pair.Key, pair.Value);
                    foreach (var old in RetiredLoot)
                        foreach (var pair in TakeLegacy(config, id, old.Name, old.Cue))
                            if (!loot.ContainsKey(pair.Key)) loot.Add(pair.Key, pair.Value);
                    foreach (var type in Definitions)
                    {
                        string categorySection = target + " " + type.Name;
                        bool global = id == SonarProfile.Global;
                        var category = new Category { Type = type, Profile = profile,
                            Focus = Bind(config, categorySection, "FocusCue", global ? SonarSwitch.On : SonarSwitch.Inherit),
                            Loop = BindLoop(config, categorySection, "Loop", DefaultLoop(id, type.Name)),
                            AutoTrack = Bind(config, categorySection, "AutoTrack", global ? SonarSwitch.Off : SonarSwitch.Inherit),
                            Volume = Bind(config, categorySection, "Volume", -1f, new AcceptableValueRange<float>(-1, 1)),
                            Range = Bind(config, categorySection, "LoopRange", -1f, new AcceptableValueRange<float>(-1, 90)) };
                        // The old Tracking switch defaulted to On and controlled all tracking.
                        config.Remove(config.Bind(categorySection, "Tracking", "").Definition);
                        config.Remove(config.Bind(categorySection, "LoopInterval", "").Definition);
                        // Retire the picker, translating Silent into editable behavior switches.
                        var oldSound = config.Bind(categorySection, "Sound", "");
                        string sound = oldSound.Value;
                        config.Remove(oldSound.Definition);
                        if (type.Name == "Loot" || type.Name == "CombatPickups")
                        {
                            var previous = type.Name == "Loot" ? loot : pickups;
                            if (sound.Length == 0 && previous.TryGetValue("Sound", out string legacySound)) sound = legacySound;
                            foreach (var entry in new ConfigEntryBase[] { category.Focus, category.Loop,
                                category.Volume, category.Range })
                                if (previous.TryGetValue(entry.Definition.Key, out string value))
                                    entry.SetSerializedValue(entry == category.Loop && value == "On" ? "WhileMoving" : value);
                        }
                        if (string.Equals(sound, "silent", StringComparison.OrdinalIgnoreCase)
                            || sound.Length == 0 && mutedGlobal.Contains(type.Name))
                        {
                            if (global) mutedGlobal.Add(type.Name);
                            category.Focus.Value = category.AutoTrack.Value = SonarSwitch.Off;
                            category.Loop.Value = AudioLoopMode.Off;
                        }
                        if (!global && !type.ItemsOnly)
                        {
                            category.ItemLoop = BindLoop(config, categorySection, "ItemLoop",
                                id == SonarProfile.Run && type.Name == "Allies" ? AudioLoopMode.WhileMoving : AudioLoopMode.Inherit);
                            category.Loop.SettingChanged += (s, e) => category.ItemLoop.Value = AudioLoopMode.Inherit;
                        }
                        profile.Categories.Add(category);
                    }
                }
                foreach (var entry in Entries)
                {
                    if (entry is ConfigEntry<AudioLoopMode> loop) loop.SettingChanged += (s, e) => SonarSystem.LoopsChanged();
                    else if (entry is ConfigEntry<float> number) number.SettingChanged += (s, e) => SonarSystem.SettingsChanged();
                    else if (entry is ConfigEntry<SonarSwitch> toggle) toggle.SettingChanged += (s, e) => SonarSystem.SettingsChanged();
                }
            }
            finally { config.SaveOnConfigSet = save; config.Save(); }
        }

        // Prefer the former catch-all settings when individual loot overrides conflict.
        private static readonly Definition[] RetiredLoot =
        {
            new Definition("OtherLoot", "LootLoose"),
            new Definition("VestigeDrafts", "LootVault"),
            new Definition("Vestiges", "LootVestige"),
            new Definition("BindingRewards", "LootBinding"),
            new Definition("GlyphGlobules", "LootGlyphs"),
            new Definition("KwillingCages", "LootKwillings"),
            new Definition("PotionSupply", "LootPotionStand"),
            new Definition("Potions", "LootPotion"),
            new Definition("FishingSpots", "LootFishingSpot"),
            new Definition("Fish", "LootFish")
        };

        // Bind and remove the retired keys once so BepInEx also drops them from
        // its unbound entries. Copy overrides, leaving new defaults intact.
        private static Dictionary<string, string> TakeLegacy(ConfigFile config, SonarProfile profile, string group, string defaultCue)
        {
            var values = new Dictionary<string, string>();
            foreach (string key in new[] { "FocusCue", "Loop", "Tracking", "Sound", "Volume", "LoopRange", "LoopInterval" })
            {
                var old = config.Bind("Object sonar profile " + profile + " " + group, key, "");
                string value = old.Value;
                config.Remove(old.Definition);
                if (string.IsNullOrEmpty(value)) continue;
                if (key == "Sound" && (value == "ByObject" || value == defaultCue)) continue;
                if (key == "LoopInterval") continue;
                if (value == "-1" || value == "Inherit"
                    || key == "Loop" && value == DefaultLoop(profile, group).ToString()
                    || (key == "FocusCue" || key == "Tracking") && profile == SonarProfile.Global && value == "On") continue;
                values[key] = value;
            }
            return values;
        }

        private static AudioLoopMode DefaultLoop(SonarProfile profile, string name) =>
            profile == SonarProfile.Run && (name == "Allies" || name == "Characters") ? AudioLoopMode.Off :
            profile == SonarProfile.Run || profile == SonarProfile.Atheneum && name == "QuestObjectives"
                ? AudioLoopMode.WhileMoving : AudioLoopMode.Off;

        private static float DefaultNumber(SonarProfile profile, string key, float global)
        {
            if (profile == SonarProfile.Global) return global;
            if (key == "Volume" && (profile == SonarProfile.Atheneum || profile == SonarProfile.Combat)) return .5f;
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
