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
        private static readonly Dictionary<string, string> SoundFiles = AudioSounds.All.ToDictionary(
            sound => sound.Id, sound => sound.Tag + "/" + sound.File);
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

        private static string CategoryOf(ScanItem item)
        {
            string category = BaseCategoryOf(item);
            return category != null && item.In("quests") ? "QuestObjectives" : category;
        }

        private static string BaseCategoryOf(ScanItem item)
        {
            if (item.In("combat") || item.IsZone && !item.In("travel.passages")) return null;
            // Fishing spots can also appear as services or quest interactables.
            if (item.LootCue == "LootFishingSpot") return "Loot";
            if (item.In("units.enemies")) return "Enemies";
            if (item.In("units.allies")) return "Allies";
            if (item.In("units.characters")) return "Characters";
            if (item.In("travel")) return "Travel";
            if (item.In("items.healing") || item.In("items.revival")) return "Healing";
            if (item.In("items.merchants") || item.In("items.modifications") || item.In("items.services")) return "Services";
            // A breakable can also have a chest tag. Its own settings take precedence.
            if (item.In("environment.destructibles")) return "Destructibles";
            if (item.LootCue != null) return "Loot";
            if (item.In("items.orbs") || item.In("items.pickups")) return "CombatPickups";
            return item.In("items") ? "Loot" : "Other";
        }

        private static SonarSettings.Category SettingsFor(ScanItem item, SonarProfile profile)
            => SonarSettings.Find(CategoryOf(item), profile);

        private static SonarSettings.Category SoundCategory(SonarSettings.Category category, ScanItem item)
            => category?.Name == "QuestObjectives"
                ? SonarSettings.Find(BaseCategoryOf(item), category.Profile.Id) : category;

        private static string CueFor(SonarSettings.Category category, ScanItem item)
        {
            var soundCategory = SoundCategory(category, item);
            if (soundCategory == null) return null;
            if (soundCategory.Name == "Loot")
                return item.LootCue ?? (item.In("items.bindings") ? "LootBinding"
                    : item.In("items.vestiges") ? "LootVault" : "LootLoose");
            if (soundCategory.Name == "Travel" && item.In("travel.passages")) return "Passage";
            return soundCategory.Type.Cue;
        }

        internal static IEnumerable<SoundDefinition> ReferenceSounds() =>
            AudioSounds.All.Where(sound => sound.Tag == "interactables" || sound.Id == "ObjectTracking");

        /// <summary>A tutorial's sonar sounds, as that part of the prologue plays them. Leaves out sounds that are off.</summary>
        internal static List<TutorialRow> TutorialRows(string tutorial)
        {
            var rows = new List<TutorialRow>();
            if (SonarSettings.Profiles.Count == 0) return rows;
            void Sound(string id, string name, SonarProfile profile, string cue = null)
            {
                var category = SonarSettings.Find(name, profile);
                if (!category.LoopEnabled && !category.TrackingEnabled && !category.FocusEnabled) return;
                rows.Add(TutorialRow.Sound(id, () => new[] { new PreviewTone {
                    Cue = cue ?? category.Type.Cue, Volume = category.EffectiveVolume } }));
            }
            switch (tutorial)
            {
                case "FindNpc":
                    var characters = SonarSettings.Find("Characters", SonarProfile.Run);
                    // Tracking has its own sound only over a category that also loops.
                    bool tracking = characters.LoopEnabled && characters.TrackingEnabled;
                    if (tracking) rows.AddRange(TutorialRow.Text(Loc.T("tutorial.sonar.explore")));
                    Sound("Character", "Characters", SonarProfile.Run);
                    if (tracking) Sound("Tracking", "Characters", SonarProfile.Run, "ObjectTracking");
                    break;
                case "FindExit":
                    Sound("Exit", "Travel", SonarProfile.Run);
                    Sound("Passage", "Travel", SonarProfile.Run, "Passage");
                    break;
                case "FindEnemy":
                    var enemies = SonarSettings.Find("Enemies", SonarProfile.Combat);
                    if (enemies.TrackingEnabled && !enemies.LoopEnabled)
                        rows.AddRange(TutorialRow.Text(Loc.T("tutorial.sonar.combat")));
                    Sound("Enemy", "Enemies", SonarProfile.Combat);
                    break;
                case "CollectOrb":
                    Sound("Orb", "CombatPickups", SonarProfile.Combat);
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
                var ordinary = SoundCategory(category, item);
                Candidates.Add(new SonarField.Candidate {
                    Id = item.Id, SoundFile = SoundFiles[cue], Category = ordinary.Name, Interval = ordinary.EffectiveLoopInterval });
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
