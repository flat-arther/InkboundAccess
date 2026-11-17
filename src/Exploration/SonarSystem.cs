using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using FixedPointy;
using InkboundAccess.Audio;
using UnityEngine;

namespace InkboundAccess.Exploration
{
    internal static class SonarSystem
    {
        private sealed class Source
        {
            internal ScanItem Item;
            internal string Cue;
            internal SonarSettings.Category Category;
        }
        private static readonly SonarField Field = new SonarField();
        private static readonly Dictionary<int, Source> Sources = new Dictionary<int, Source>();
        private static readonly Dictionary<string, int> Voices = new Dictionary<string, int>();
        private static readonly List<string> Removed = new List<string>();
        private static readonly List<SonarField.Candidate> Candidates = new List<SonarField.Candidate>();
        private static float _nextScan, _retryAt;
        private static string _context;
        private static string _profile;
        internal static int CandidateCount => Candidates.Count;
        internal static int PingCount { get; private set; }
        private static bool Allowed => Plugin.Audio != null && NavigationCursor.Active
            && NavigationCursor.InitializedForWorld && !WorldModel.Application.Targeting.CinematicIsPlaying
            && WorldModel.Application.CameraState.updateMode == ShinyShoe.CameraSystem.State.UpdateMode.Gameplay;

        internal static void Initialize(ConfigFile config) => SonarSettings.Initialize(config);

        private static int CategoryOf(ScanItem item)
        {
            if (item.In("combat") || item.IsZone && !item.In("travel.passages")) return -1;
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

        private static SonarSettings.Category SettingsFor(ScanItem item, bool inCombat)
        {
            int index = CategoryOf(item);
            return index < 0 ? null : SonarSettings.Find(SonarSettings.Names[index], inCombat);
        }

        private static string CueFor(SonarSettings.Category category, ScanItem item)
        {
            if (category == null || category.EffectiveMode == SonarMode.Disabled) return null;
            string cue = ResolveCue(category.Name, category.Sound.Value);
            if (cue == "Transition" && item.In("travel.passages")) cue = "Passage";
            return cue == "silent" ? null : cue;
        }

        internal static string ResolveCue(string category, string configured)
        {
            if (string.Equals(configured, "silent", StringComparison.OrdinalIgnoreCase)) return "silent";
            if (Array.Exists(AudioSounds.All, sound => sound.Id == configured)) return configured;
            int index = Array.IndexOf(SonarSettings.Names, category);
            return index < 0 ? "Unknown" : SonarSettings.Cues[index];
        }

        internal static bool AutomaticCategoryAllowed(ScanItem item, bool inCombat)
        {
            var category = SettingsFor(item, inCombat);
            return category != null && (category.EffectiveMode == SonarMode.Always
                || category.EffectiveMode == SonarMode.SelectedOnly && Scanner.SelectedId == item.Id);
        }

        private static void EnsureContext()
        {
            string context = NavigationCursor.World.GetWorldGenerationDBRo().GetStageGuid() + ":" + NavigationCursor.Player.Handle;
            if (_context != context) { Reset(); _context = context; }
            string profile = NavigationCursor.FollowCursor + ":" + NavigationCursor.InCombat;
            if (_profile != profile) { Suspend(); _profile = profile; }
        }

        private static void Timing()
        {
            Field.NearPeriod = SonarSettings.Near.Value;
            Field.FarPeriod = SonarSettings.Far.Value;
        }

        internal static void Tick()
        {
            if (Time.unscaledTime < _retryAt) return;
            try
            {
                if (!WorldModel.Available || !NavigationCursor.InitializedForWorld) { Reset(); return; }
                EnsureContext();
                if (!Allowed) { Suspend(); return; }
                if (Time.unscaledTime >= _nextScan) Refresh();
                Timing();
                foreach (int id in Field.Update(Candidates, Time.unscaledTime))
                    if (Sources.TryGetValue(id, out var source)) Play(source);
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
            bool inCombat = NavigationCursor.InCombat;
            foreach (var item in WorldModel.Collect(out var unused))
            {
                var category = SettingsFor(item, inCombat);
                string cue = CueFor(category, item);
                double distance = item.DistanceTo(origin);
                if (cue == null || distance > category.EffectiveRange || !AutomaticCategoryAllowed(item, inCombat)) continue;
                Sources[item.Id] = new Source { Item = item, Cue = cue, Category = category };
                Candidates.Add(new SonarField.Candidate { Id = item.Id, Cue = cue, Group = category.Name,
                    Distance = distance, Range = category.EffectiveRange });
            }
            Removed.Clear();
            foreach (var voice in Voices) if (!Sources.ContainsKey(voice.Value)) Removed.Add(voice.Key);
            foreach (string voice in Removed) { Plugin.Audio.ReleaseVoice(voice); Voices.Remove(voice); }
        }

        private static bool Play(Source source)
        {
            int id = source.Item.Id;
            // Each pulse can finish its tail, including when this entity pulses again.
            // Reuse completed voices; retain only the bounded overlap needed by this source.
            string voice = "sonar:" + id;
            int overlap = 0;
            while (Plugin.Audio.IsVoicePlaying(voice)) voice = "sonar:" + id + ":" + ++overlap;
            if (!Plugin.Audio.PlayVoiceAt(voice, source.Cue, source.Item.Position,
                source.Category.EffectiveVolume, new PlaybackOptions {
                    MaxDistance = source.Category.EffectiveRange * 1.5f, CompassPitchBands = true,
                    SnapshotPosition = true })) return false;
            Voices[voice] = id;
            PingCount++;
            return true;
        }

        internal static void Review(ScanItem item)
        {
            if (!Allowed) return;
            try
            {
                EnsureContext();
                _nextScan = 0;
                var category = SettingsFor(item, NavigationCursor.InCombat);
                string cue = CueFor(category, item);
                var center = NavigationCursor.AudioCenter;
                double distance = item.DistanceTo(new Vector3(center.X.ToFloat(), 0, center.Y.ToFloat()));
                if (cue == null || distance > category.EffectiveRange) return;
                if (Play(new Source { Item = item, Cue = cue, Category = category }))
                {
                    Timing();
                    Field.Played(item.Id, cue, distance, category.EffectiveRange, Time.unscaledTime, category.Name);
                }
            }
            catch (Exception e) { Plugin.Log.LogError($"[sonar:review] {e}"); }
        }

        private static void Suspend()
        {
            if (Plugin.Audio != null)
                foreach (string voice in Voices.Keys) Plugin.Audio.ReleaseVoice(voice);
            Voices.Clear(); Sources.Clear(); Candidates.Clear();
            _nextScan = 0;
        }

        internal static void Reset()
        {
            Suspend(); Field.Reset();
            _context = null; _profile = null;
        }
    }
}
