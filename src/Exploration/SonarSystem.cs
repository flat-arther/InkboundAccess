using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using FixedPointy;
using InkboundAccess.Audio;
using InkboundAccess.Localization;
using InkboundAccess.Screens;
using ShinyShoe;
using ShinyShoe.Ares;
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
        private static readonly SonarTrackingClock TrackingClock = new SonarTrackingClock();
        private static readonly Dictionary<int, Source> Sources = new Dictionary<int, Source>();
        private static readonly Dictionary<string, int> Voices = new Dictionary<string, int>();
        private static readonly List<string> Removed = new List<string>();
        private static readonly List<SonarField.Candidate> Candidates = new List<SonarField.Candidate>();
        private static float _nextScan, _retryAt;
        private static string _context, _profile;
        private static int? _trackedId;
        private static bool _trackingSuspended;
        internal static int? TrackedId => _trackedId;
        internal static int CandidateCount => Candidates.Count;
        internal static int PingCount { get; private set; }
        private static bool Allowed => Plugin.Audio != null && NavigationCursor.Active
            && NavigationCursor.InitializedForWorld && !WorldModel.Application.Targeting.CinematicIsPlaying
            && WorldModel.Application.CameraState.updateMode == ShinyShoe.CameraSystem.State.UpdateMode.Gameplay;
        internal static SonarProfile CurrentProfile => NavigationCursor.InCombat ? SonarProfile.Combat
            : WorldGenerationHelper.IsCurrentWorldHub(NavigationCursor.World.GetWorldGenerationDBRo()) ? SonarProfile.Atheneum : SonarProfile.Run;

        internal static void Initialize(ConfigFile config) => SonarSettings.Initialize(config);

        private static int CategoryOf(ScanItem item)
        {
            int category = BaseCategoryOf(item);
            return category >= 0 && item.In("quests") ? Array.IndexOf(SonarSettings.Names, "QuestObjectives") : category;
        }

        private static int BaseCategoryOf(ScanItem item)
        {
            if (item.In("combat") || item.IsZone && !item.In("travel.passages")) return -1;
            if (item.In("units.enemies")) return 0;
            if (item.In("units.allies")) return 1;
            if (item.In("units.characters")) return 2;
            if (item.In("travel")) return 6;
            if (item.In("items.healing") || item.In("items.revival")) return 4;
            if (item.In("items.merchants") || item.In("items.modifications") || item.In("items.services")) return 5;
            // Breakables can have loot tables, which also adds the generic chest tag.
            // Keep their authored identity and its configured sound/timer ahead of rewards.
            if (item.In("environment.destructibles")) return 8;
            if (item.In("items.chests") || item.In("items.vestiges") || item.In("items.bindings") || item.In("items.stats")) return 3;
            if (item.In("items")) return 7;
            return 9;
        }

        private static SonarSettings.Category SettingsFor(ScanItem item, SonarProfile profile)
        {
            int index = CategoryOf(item);
            return index < 0 ? null : SonarSettings.Find(SonarSettings.Names[index], profile);
        }

        private static string CueFor(SonarSettings.Category category, ScanItem item)
        {
            if (category == null) return null;
            var soundCategory = category;
            if (category.Name == "QuestObjectives")
            {
                int index = BaseCategoryOf(item);
                if (index < 0) return null;
                soundCategory = SonarSettings.Find(SonarSettings.Names[index], category.Profile.Id);
                if (soundCategory == null) return null;
            }
            string cue = ResolveCue(soundCategory.Name, soundCategory.EffectiveSound);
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

        internal static IEnumerable<SoundDefinition> ReferenceSounds()
        {
            // Travel can use the passage variant and looping targets get a separate tracking overlay.
            var cues = new HashSet<string>(SonarSettings.Cues) { "Passage", "ObjectTracking" };
            foreach (var category in SonarSettings.Profiles.SelectMany(profile => profile.Categories))
                if (category.Sound != null)
                    cues.Add(ResolveCue(category.Name, category.EffectiveSound));
            return AudioSounds.All.Where(sound => cues.Contains(sound.Id));
        }

        /// <summary>A tutorial's sonar sounds, as that part of the prologue plays them. Leaves out sounds that are off.</summary>
        internal static List<TutorialRow> TutorialRows(string tutorial)
        {
            var rows = new List<TutorialRow>();
            if (SonarSettings.Profiles.Count == 0) return rows;
            void Sound(string id, string name, SonarProfile profile, Func<string, string> select = null)
            {
                var category = SonarSettings.Find(name, profile);
                string Cue()
                {
                    string cue = ResolveCue(category.Name, category.EffectiveSound);
                    return cue == "silent" || select == null ? cue : select(cue);
                }
                if (!category.LoopEnabled && !category.TrackingEnabled && !category.FocusEnabled) return;
                string current = Cue();
                if (current == null || current == "silent") return;
                rows.Add(TutorialRow.Sound(id, () => new[] { new PreviewTone { Cue = Cue() ?? current, Volume = category.EffectiveVolume } }));
            }
            switch (tutorial)
            {
                case "FindNpc":
                    var characters = SonarSettings.Find("Characters", SonarProfile.Run);
                    // Tracking has its own sound only over a category that also loops.
                    bool tracking = characters.LoopEnabled && characters.TrackingEnabled
                        && ResolveCue(characters.Name, characters.EffectiveSound) != "silent";
                    if (tracking) rows.AddRange(TutorialRow.Text(Loc.T("tutorial.sonar.explore")));
                    Sound("Character", "Characters", SonarProfile.Run);
                    if (tracking) Sound("Tracking", "Characters", SonarProfile.Run, cue => "ObjectTracking");
                    break;
                case "FindExit":
                    Sound("Exit", "Travel", SonarProfile.Run);
                    // Open passages have their own sound only while exits use the default one.
                    Sound("Passage", "Travel", SonarProfile.Run, cue => cue == "Transition" ? "Passage" : null);
                    break;
                case "FindEnemy":
                    var enemies = SonarSettings.Find("Enemies", SonarProfile.Combat);
                    if (enemies.TrackingEnabled && !enemies.LoopEnabled
                        && ResolveCue(enemies.Name, enemies.EffectiveSound) != "silent")
                        rows.AddRange(TutorialRow.Text(Loc.T("tutorial.sonar.combat")));
                    Sound("Enemy", "Enemies", SonarProfile.Combat);
                    break;
                case "CollectOrb":
                    Sound("Orb", "Pickups", SonarProfile.Combat);
                    break;
            }
            return rows;
        }

        private static void EnsureContext()
        {
            string context = NavigationCursor.World.GetWorldGenerationDBRo().GetStageGuid() + ":" + NavigationCursor.Player.Handle;
            if (_context != context) { Reset(); _context = context; }
            string profile = NavigationCursor.FollowCursor + ":" + CurrentProfile;
            if (_profile != profile) { Suspend(); Field.Reset(); _profile = profile; }
        }

        private static Vector3 ListenerPosition()
        {
            var center = NavigationCursor.AudioCenter;
            return new Vector3(center.X.ToFloat(), 0, center.Y.ToFloat());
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
                int? selected = Scanner.SelectedId;
                if (selected.HasValue && Sources.TryGetValue(selected.Value, out var selection)
                    && selection.Category.TrackingEnabled && selection.Cue != null)
                    SelectTracking(selection, Time.unscaledTime);
                else if (_trackedId.HasValue) StopTracking();
                if (_trackingSuspended) { TrackingClock.Pause(Time.unscaledTime); _trackingSuspended = false; }
                var profile = SonarSettings.Profiles[(int)CurrentProfile];
                foreach (int id in Field.Update(Candidates, Time.unscaledTime))
                    if (Sources.TryGetValue(id, out var source)) Play(source);
                if (_trackedId.HasValue && Sources.TryGetValue(_trackedId.Value, out var tracked))
                {
                    // Refresh the tracked entity's authoritative position every frame, independently
                    // of the bounded collection scan. Never retain a viewer/component reference.
                    if (!tracked.Item.IsZone)
                    {
                        var handle = new EntityHandle(tracked.Item.Id);
                        var world = NavigationCursor.World;
                        if (!world.GetWorldBoardDBRo().GetHasEntity(handle)) { StopTracking(); return; }
                        tracked.Item.Position = world.GetWorldBoardDBRo().GetEntityPosition(handle).FixVec2ToVector3();
                    }
                    double distance = tracked.Item.DistanceTo(ListenerPosition());
                    if (distance > SonarSettings.TrackingRange || !tracked.Category.TrackingEnabled || tracked.Cue == null)
                        TrackingClock.Pause(Time.unscaledTime);
                    else if (TrackingClock.Update(Time.unscaledTime, TrackingPeriod(profile, distance))) PlayTracking(tracked);
                }
            }
            catch (Exception e)
            {
                Reset(); _retryAt = Time.unscaledTime + 2;
                Plugin.Log.LogError($"[sonar] {e}");
            }
        }

        private static double TrackingPeriod(SonarSettings.Profile profile, double distance) => SonarTrackingClock.Period(distance,
            profile.Number("TrackingNearInterval"), profile.Number("TrackingFarInterval"),
            profile.Number("TrackingResponseDistance"));

        private static void Refresh()
        {
            _nextScan = Time.unscaledTime + .1f;
            Sources.Clear(); Candidates.Clear();
            var origin = ListenerPosition();
            var profile = CurrentProfile;
            foreach (var item in WorldModel.Collect(out var unused))
            {
                var category = SettingsFor(item, profile);
                if (category == null) continue;
                string cue = CueFor(category, item);
                Sources[item.Id] = new Source { Item = item, Cue = cue, Category = category };
                double distance = item.DistanceTo(origin);
                if (cue == null || distance > category.EffectiveRange || !category.LoopEnabled) continue;
                Candidates.Add(new SonarField.Candidate { Id = item.Id, Interval = LoopIntervalFor(Sources[item.Id]) });
            }
            if (_trackedId.HasValue && !Sources.ContainsKey(_trackedId.Value)) StopTracking();
            Removed.Clear();
            foreach (var voice in Voices)
                if (!Sources.TryGetValue(voice.Value, out var source) || source.Item.DistanceTo(origin)
                    > (voice.Key.StartsWith("sonar:") ? source.Category.EffectiveRange : SonarSettings.TrackingRange))
                    Removed.Add(voice.Key);
            foreach (string voice in Removed) { Plugin.Audio.ReleaseVoice(voice); Voices.Remove(voice); }
        }

        private static bool Play(Source source) => PlayCue(source, source.Cue, "sonar:", true);
        private static float LoopIntervalFor(Source source)
        {
            var category = source.Category;
            if (category.Name == "QuestObjectives")
                category = SonarSettings.Find(SonarSettings.Names[BaseCategoryOf(source.Item)], category.Profile.Id);
            return category?.EffectiveLoopInterval ?? 1.8f;
        }
        private static bool PlayTracking(Source source) => PlayCue(source,
            source.Category.LoopEnabled ? "ObjectTracking" : source.Cue, "sonar-track:", !source.Category.LoopEnabled, true);

        private static bool PlayCue(Source source, string cue, string prefix, bool identityPitch, bool tracking = false)
        {
            int id = source.Item.Id;
            string voice = prefix + id;
            int overlap = 0;
            while (Plugin.Audio.IsVoicePlaying(voice)) voice = prefix + id + ":" + ++overlap;
            // Like the spoken distance, the cue sounds from the nearest part of the object.
            if (!Plugin.Audio.PlayVoiceAt(voice, cue, source.Item.NearestPoint(ListenerPosition()),
                source.Category.EffectiveVolume, new PlaybackOptions {
                    MaxDistance = (tracking ? SonarSettings.TrackingRange : source.Category.EffectiveRange) * 1.5f, CompassPitchBands = true,
                    Pitch = identityPitch ? SonarTrackingClock.Pitch(id) : 1,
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
                // You are the listener: reviewing yourself plays no cue and tracks nothing.
                if (item.Id == NavigationCursor.Player.Handle) { StopTracking(); return; }
                _nextScan = 0;
                var category = SettingsFor(item, CurrentProfile);
                string cue = CueFor(category, item);
                if (category == null) { StopTracking(); return; }
                Focus(new Source { Item = item, Cue = cue, Category = category }, Time.unscaledTime,
                    item.DistanceTo(ListenerPosition()) <= SonarSettings.TrackingRange);
            }
            catch (Exception e) { Plugin.Log.LogError($"[sonar:review] {e}"); }
        }

        private static void SelectTracking(Source source, double now)
        {
            int? target = source.Category.TrackingEnabled && source.Cue != null ? (int?)source.Item.Id : null;
            if (_trackedId == target) return;
            StopTracking();
            _trackedId = target;
            TrackingClock.Restart(now);
        }

        // Scanner focus owns selection; a focus cue is also the first tracking pulse.
        private static void Focus(Source source, double now, bool audible)
        {
            SelectTracking(source, now);
            if (!audible || source.Cue == null) return;
            if (_trackedId == source.Item.Id)
            {
                if (PlayTracking(source)) TrackingClock.Restart(now);
            }
            else if (!source.Category.LoopEnabled && source.Category.FocusEnabled)
                PlayCue(source, source.Cue, "sonar-focus:", true, true);
        }

        internal static void StopTracking()
        {
            _trackedId = null;
            Removed.Clear();
            foreach (string voice in Voices.Keys) if (voice.StartsWith("sonar-track:")) Removed.Add(voice);
            foreach (string voice in Removed) { Plugin.Audio?.ReleaseVoice(voice); Voices.Remove(voice); }
            TrackingClock.Restart(0);
        }

        private static void Suspend()
        {
            if (Plugin.Audio != null)
                foreach (string voice in Voices.Keys) Plugin.Audio.ReleaseVoice(voice);
            Voices.Clear(); Sources.Clear(); Candidates.Clear();
            _trackingSuspended = true;
            _nextScan = 0;
        }

        internal static void SettingsChanged() { Suspend(); Field.Reset(); }
        internal static void Reset()
        {
            Suspend(); Field.Reset(); _trackedId = null;
            _context = null; _profile = null;
        }
    }
}
