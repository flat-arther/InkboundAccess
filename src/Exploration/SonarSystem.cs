using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using FixedPointy;
using InkboundAccess.Audio;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using UnityEngine;
using UnityEngine.InputSystem;
using InputBinding = InkboundAccess.Input.InputBinding;

namespace InkboundAccess.Exploration
{
    internal static class SonarSystem
    {
        private sealed class Category
        {
            internal string Name, DefaultCue;
            internal ConfigEntry<bool> InCombat, OutOfCombat, SelectionEnabled;
            internal ConfigEntry<string> Cue;
            internal Category(string name, string cue) { Name = name; DefaultCue = cue; }
        }
        private sealed class Profile
        {
            internal ConfigEntry<bool> Enabled, SelectedOnly;
            internal ConfigEntry<float> Range, Volume, EnemyVolume, Near, Far;
            internal Profile(ConfigFile config, string section)
            {
                Enabled = config.Bind(section, "Enabled", true, "Repeat positional cues in this combat/exploration context.");
                SelectedOnly = config.Bind(section, "SelectedOnly", true, "Repeat only the scanner-selected object in this context.");
                Range = config.Bind(section, "Range", 25f, new ConfigDescription("Detection radius in meters.", new AcceptableValueRange<float>(1, 60)));
                Volume = config.Bind(section, "Volume", .6f, new ConfigDescription("Non-enemy sonar volume.", new AcceptableValueRange<float>(0, 1)));
                EnemyVolume = config.Bind(section, "EnemyVolume", .6f, new ConfigDescription("Enemy sonar volume.", new AcceptableValueRange<float>(0, 1)));
                Near = config.Bind(section, "NearPeriod", .5f, new ConfigDescription("Pulse interval at one meter or closer, seconds.", new AcceptableValueRange<float>(.15f, 3)));
                Far = config.Bind(section, "FarPeriod", 1.6f, new ConfigDescription("Pulse interval at detection radius, seconds.", new AcceptableValueRange<float>(.15f, 5)));
            }
        }
        private static readonly Category[] Categories = {
            new Category("Enemies", "UnitsEnemy"), new Category("Allies", "UnitsAlly"),
            new Category("Characters", "UnitsNeutral"), new Category("Rewards", "LootChest"),
            new Category("Healing", "LootSingle"), new Category("Services", "Mechanism"),
            new Category("Travel", "Transition"), new Category("Pickups", "LootGeneric"),
            new Category("Mechanisms", "Mechanism"), new Category("Destructibles", "LootEnvironment"),
            new Category("Other", "Unknown"),
        };
        private sealed class Source { internal ScanItem Item; internal string Cue; internal bool Enemy, Automatic; }
        private static readonly SonarField Field = new SonarField();
        private static readonly Dictionary<int, Source> Sources = new Dictionary<int, Source>();
        private static readonly HashSet<int> Voices = new HashSet<int>();
        private static readonly List<int> Removed = new List<int>();
        private static readonly List<SonarField.Candidate> Candidates = new List<SonarField.Candidate>();
        private static ConfigEntry<bool> _selectionPings;
        private static Profile _combat, _exploration;
        private static Profile Current => NavigationCursor.InCombat ? _combat : _exploration;
        private static float _nextScan, _retryAt;
        private static string _context;
        private static int? _reviewId;
        internal static int CandidateCount => Candidates.Count;
        internal static int PingCount { get; private set; }
        private static bool Allowed => Plugin.Audio != null && NavigationCursor.Active
            && NavigationCursor.InitializedForWorld && !WorldModel.Application.Targeting.CinematicIsPlaying
            && WorldModel.Application.CameraState.updateMode == ShinyShoe.CameraSystem.State.UpdateMode.Gameplay;

        internal static void Initialize(ConfigFile config)
        {
            _combat = new Profile(config, "Sonar in combat");
            _exploration = new Profile(config, "Sonar out of combat");
            _selectionPings = config.Bind("Sonar", "SelectionPings", true, "Ping scanner selections even when automatic sonar is disabled.");
            foreach (var category in Categories)
            {
                bool defaultOn = true;
                category.InCombat = config.Bind("Sonar in combat categories", category.Name,
                    defaultOn && category.Name != "Characters" && category.Name != "Travel", "Automatically sound this category in combat.");
                category.OutOfCombat = config.Bind("Sonar out of combat categories", category.Name,
                    defaultOn, "Automatically sound this category outside combat.");
                category.SelectionEnabled = config.Bind("Sonar selection categories", category.Name, defaultOn, "Ping this category when explicitly reviewed in the scanner.");
                category.Cue = config.Bind("Sonar sounds", category.Name, category.DefaultCue, "AudioSounds cue ID, or silent.");
            }
            Bind("SonarToggle", Key.F3, () => {
                var profile = Current;
                profile.Enabled.Value = !profile.Enabled.Value; Reset();
                NavigationCursor.Announce(Loc.T(NavigationCursor.InCombat
                    ? (profile.Enabled.Value ? "sonar.combat_on" : "sonar.combat_off")
                    : (profile.Enabled.Value ? "sonar.exploration_on" : "sonar.exploration_off")));
            });
            Bind("SonarSelectedOnlyToggle", Key.F4, () => {
                var profile = Current;
                profile.SelectedOnly.Value = !profile.SelectedOnly.Value; Reset();
                NavigationCursor.Announce(Loc.T(NavigationCursor.InCombat
                    ? (profile.SelectedOnly.Value ? "sonar.combat_selected" : "sonar.combat_all")
                    : (profile.SelectedOnly.Value ? "sonar.exploration_selected" : "sonar.exploration_all")));
            });
        }

        private static void Bind(string id, Key key, Action action)
        {
            ModInput.RegisterGameAction(new InputBinding {
                Id = id, Key = key, Ctrl = true, Description = "sonar.action." + id,
                When = e => WorldModel.Available,
                Action = e => { e.Prevent(); if (!e.IsRepeat) action(); },
            });
        }

        private static int CategoryOf(ScanItem item)
        {
            if (item.IsZone || item.In("combat")) return -1; // Hazard geometry has its own bounded sound field.
            if (item.In("units.enemies")) return 0;
            if (item.In("units.players")) return 1;
            if (item.In("units.characters")) return 2;
            if (item.In("travel")) return 6;
            if (item.In("items.healing") || item.In("items.revival")) return 4;
            if (item.In("items.merchants") || item.In("items.modifications") || item.In("items.services")) return 5;
            if (item.In("items.chests") || item.In("items.vestiges") || item.In("items.bindings") || item.In("items.stats")) return 3;
            if (item.In("items")) return 7;
            if (item.In("environment.mechanisms")) return 8;
            if (item.In("environment.destructibles")) return 9;
            return 10;
        }

        private static string CueFor(ScanItem item)
        {
            int index = CategoryOf(item);
            if (index < 0) return null;
            string cue = ResolveCue(Categories[index].Name, Categories[index].Cue.Value);
            return cue == "silent" ? null : cue;
        }

        internal static string ResolveCue(string category, string configured)
        {
            if (string.Equals(configured, "silent", StringComparison.OrdinalIgnoreCase)) return "silent";
            if (Array.Exists(AudioSounds.All, sound => sound.Id == configured)) return configured;
            return Array.Find(Categories, value => value.Name == category)?.DefaultCue ?? "Unknown";
        }

        internal static bool AutomaticCategoryAllowed(ScanItem item, bool inCombat)
        {
            int index = CategoryOf(item);
            return index >= 0 && (inCombat ? Categories[index].InCombat.Value : Categories[index].OutOfCombat.Value);
        }

        internal static void Tick()
        {
            if (Time.unscaledTime < _retryAt) return;
            try
            {
                if (!Allowed) { Reset(); return; }
                string context = NavigationCursor.World.GetWorldGenerationDBRo().GetStageGuid() + ":" + NavigationCursor.Player.Handle
                    + ":" + NavigationCursor.FollowCursor + ":" + NavigationCursor.InCombat;
                if (_context != context) { Reset(); _context = context; }
                var profile = Current;
                if (!profile.Enabled.Value && !_reviewId.HasValue) return;
                if (Time.unscaledTime >= _nextScan) Refresh();
                if (!profile.Enabled.Value) return;
                Field.NearPeriod = profile.Near.Value; Field.FarPeriod = Math.Max(profile.Near.Value, profile.Far.Value); Field.FarDistance = profile.Range.Value;
                foreach (int id in Field.Update(Candidates, Time.unscaledTime))
                    if (Sources.TryGetValue(id, out var source))
                    {
                        if (Play("sonar:" + id, source)) PingCount++;
                        Voices.Add(id);
                    }
            }
            catch (Exception e)
            {
                Reset(); _retryAt = Time.unscaledTime + 2;
                Plugin.Log.LogError($"[sonar] {e}");
            }
        }

        private static void Refresh()
        {
            _nextScan = Time.unscaledTime + .1f;
            Sources.Clear(); Candidates.Clear();
            var center = NavigationCursor.AudioCenter;
            var origin = new Vector3(center.X.ToFloat(), 0, center.Y.ToFloat());
            var profile = Current;
            bool inCombat = NavigationCursor.InCombat;
            foreach (var item in WorldModel.Collect(out var unused))
            {
                string cue = CueFor(item);
                double distance = item.DistanceTo(origin);
                if (cue == null || distance > profile.Range.Value) continue;
                bool automatic = AutomaticCategoryAllowed(item, inCombat)
                    && (!profile.SelectedOnly.Value || Scanner.SelectedId == item.Id);
                var source = new Source { Item = item, Cue = cue, Enemy = item.In("units.enemies"), Automatic = automatic };
                Sources[item.Id] = source;
                if (automatic)
                    Candidates.Add(new SonarField.Candidate { Id = item.Id, Cue = cue, Distance = distance });
                Plugin.Audio.UpdateVoicePosition("sonar:" + item.Id, item.Position);
                if (_reviewId == item.Id) Plugin.Audio.UpdateVoicePosition("sonar:review", item.Position);
            }
            Removed.Clear();
            foreach (int id in Voices)
                if (!Sources.TryGetValue(id, out var source) || !source.Automatic) Removed.Add(id);
            foreach (int id in Removed) { Plugin.Audio.ReleaseVoice("sonar:" + id); Voices.Remove(id); }
            if (_reviewId.HasValue && !Sources.ContainsKey(_reviewId.Value))
            { Plugin.Audio.ReleaseVoice("sonar:review"); _reviewId = null; }
        }

        private static bool Play(string voice, Source source) => Plugin.Audio.PlayVoiceAt(voice, source.Cue, source.Item.Position,
            source.Enemy ? Current.EnemyVolume.Value : Current.Volume.Value, new PlaybackOptions { MaxDistance = Current.Range.Value * 1.5f });

        internal static void Review(ScanItem item)
        {
            if (_selectionPings == null || !_selectionPings.Value || !Allowed) return;
            try
            {
                string cue = CueFor(item);
                Plugin.Audio.ReleaseVoice("sonar:review"); _reviewId = null;
                if (cue == null || !Categories[CategoryOf(item)].SelectionEnabled.Value) return;
                var center = NavigationCursor.AudioCenter;
                if (item.DistanceTo(new Vector3(center.X.ToFloat(), 0, center.Y.ToFloat())) > Current.Range.Value) return;
                Play("sonar:review", new Source { Item = item, Cue = cue, Enemy = item.In("units.enemies") });
                _reviewId = item.Id; _nextScan = 0;
            }
            catch (Exception e) { Plugin.Log.LogError($"[sonar:review] {e}"); }
        }

        internal static void Reset()
        {
            if (Plugin.Audio != null)
            {
                foreach (int id in Voices) Plugin.Audio.ReleaseVoice("sonar:" + id);
                if (_reviewId.HasValue) Plugin.Audio.ReleaseVoice("sonar:review");
            }
            Voices.Clear(); Sources.Clear(); Candidates.Clear(); Field.Reset();
            _reviewId = null; _context = null; _nextScan = 0;
        }
    }
}
