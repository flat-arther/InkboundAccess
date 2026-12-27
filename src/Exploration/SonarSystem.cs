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
            internal int? PassageId;
            internal int OwnerId => PassageId ?? Item.Id;
            internal SonarSettings.Category Category;
        }
        private static readonly SonarField Field = new SonarField();
        private static readonly SonarTrackingClock TrackingClock = new SonarTrackingClock();
        private static readonly Dictionary<int, Source> Sources = new Dictionary<int, Source>();
        private static readonly Dictionary<string, (int Id, int Owner, float Volume)> Voices
            = new Dictionary<string, (int, int, float)>();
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
            => profile == SonarProfile.Combat && item.In("travel") ? null : SonarSettings.Find(CategoryOf(item), profile);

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
                if (!category.LoopEnabled && !category.AutoTrackEnabled && !category.FocusEnabled) return;
                rows.Add(TutorialRow.Sound(id, () => new[] { new PreviewTone {
                    Cue = cue ?? category.Type.Cue, Volume = category.EffectiveVolume } }));
            }
            switch (tutorial)
            {
                case "FindNpc":
                    var characters = SonarSettings.Find("Characters", SonarProfile.Run);
                    bool tracking = characters.LoopEnabled || characters.AutoTrackEnabled || characters.FocusEnabled;
                    if (tracking) rows.AddRange(TutorialRow.Text(Loc.T("tutorial.sonar.explore", TutorialText.Arguments())));
                    Sound("Character", "Characters", SonarProfile.Run);
                    if (tracking) Sound("Tracking", "Characters", SonarProfile.Run, "ObjectTracking");
                    break;
                case "FindExit":
                    Sound("Exit", "Travel", SonarProfile.Run);
                    Sound("Passage", "Travel", SonarProfile.Run, "Passage");
                    break;
                case "FindEnemy":
                    var enemies = SonarSettings.Find("Enemies", SonarProfile.Combat);
                    if (!enemies.LoopEnabled)
                        rows.AddRange(TutorialRow.Text(Loc.T("tutorial.sonar.combat", TutorialText.Arguments())));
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
                // Only an explicit focus event may start automatic tracking.
                if (_trackedId.HasValue && Scanner.SelectedId != _trackedId) StopTracking();
                if (_trackingSuspended) { TrackingClock.Pause(Time.unscaledTime); _trackingSuspended = false; }
                var profile = SonarSettings.Profiles[(int)CurrentProfile];
                UpdateVoicePositions();
                foreach (int id in Field.Update(Candidates, Time.unscaledTime))
                    if (Sources.TryGetValue(id, out var source) && LoopAudible(source)) Play(source);
                if (_trackedId.HasValue && Sources.TryGetValue(_trackedId.Value, out var tracked))
                {
                    if (!RefreshPosition(tracked.Item)) { StopTracking(); return; }
                    double distance = tracked.Item.DistanceTo(ListenerPosition());
                    if (distance > SonarSettings.TrackingRange || tracked.Cue == null)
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

        private static bool RefreshPosition(ScanItem item)
        {
            if (item.IsZone || item.Id < 0) return true;
            var handle = new EntityHandle(item.Id);
            var board = NavigationCursor.World.GetWorldBoardDBRo();
            if (!board.GetHasEntity(handle)) return false;
            item.Position = board.GetEntityPosition(handle).FixVec2ToVector3();
            return true;
        }

        private static void UpdateVoicePositions()
        {
            if (Voices.Count == 0) return;
            var listener = ListenerPosition();
            foreach (var voice in Voices)
            {
                if (!Plugin.Audio.IsVoicePositioned(voice.Key) || !Sources.TryGetValue(voice.Value.Id, out var source)) continue;
                if (RefreshPosition(source.Item))
                    Plugin.Audio.UpdateVoicePosition(voice.Key, source.Item.NearestPoint(listener));
                else Plugin.Audio.StopVoice(voice.Key);
            }
        }

        private static double TrackingPeriod(SonarSettings.Profile profile, double distance) => SonarTrackingClock.Period(distance,
            profile.Number("TrackingNearInterval"), profile.Number("TrackingFarInterval"),
            profile.Number("TrackingResponseDistance"));

        internal static AudioLoopMode CycleItemLoops(SonarProfile profile)
        {
            var mode = SonarSettings.Find("Loot", profile).EffectiveLoop;
            bool mixed = Candidates.Exists(candidate => Sources.TryGetValue(candidate.Id, out var source)
                && source.Category.Profile.Id == profile && source.Item.In("items") && source.Category.ModeFor(source.Item) != mode);
            return SonarSettings.CycleItemLoops(profile, mixed);
        }

        private static void Refresh()
        {
            _nextScan = Time.unscaledTime + .1f;
            Sources.Clear(); Candidates.Clear();
            var origin = ListenerPosition();
            var profile = CurrentProfile;
            float interval = SonarSettings.Profiles[0].Number("LoopInterval");
            foreach (var item in WorldModel.Collect(out var unused))
            {
                var category = SettingsFor(item, profile);
                if (category == null) continue;
                string cue = CueFor(category, item);
                var source = new Source { Item = BeaconItem(item), Cue = cue, Category = category };
                Sources[item.Id] = source;
                string group = SoundCategory(category, item)?.Name;
                if (item.PassageAudio is PassageDestination.AudioEnds ends)
                {
                    // Keep the native id for scanner selection. Loop ids are local to sonar,
                    // which excludes telegraphs, and stay fixed across room transitions.
                    int startId = int.MinValue + item.Id * 2;
                    AddEnd(startId, ends.Start);
                    AddEnd(startId + 1, ends.End);

                    void AddEnd(int id, ZoneBoundary.Point? point)
                    {
                        if (!point.HasValue) { Field.Remove(id); return; }
                        var endpoint = new Source { PassageId = item.Id, Item = PassagePoint(id, point.Value), Cue = cue, Category = category };
                        Sources[id] = endpoint;
                        Schedule(endpoint, group);
                    }
                }
                else Schedule(source, group);
            }

            void Schedule(Source source, string group)
            {
                var item = source.Item;
                if (!source.Category.LoopsFor(source.Item)) { Field.Remove(item.Id); return; }
                if (source.Cue == null || item.DistanceTo(origin) > source.Category.EffectiveRange) return;
                Candidates.Add(new SonarField.Candidate { Id = item.Id, Category = group, Interval = interval });
            }

            if (_trackedId.HasValue && !Sources.ContainsKey(_trackedId.Value)) StopTracking();
            PruneVoices(origin);
        }

        private static ScanItem PassagePoint(int id, ZoneBoundary.Point point) => new ScanItem {
            Id = id, IsZone = true, Position = new Vector3((float)point.X, 0, (float)point.Z) };

        private static ScanItem BeaconItem(ScanItem item) => item.PassageAudio is PassageDestination.AudioEnds ends
            ? PassagePoint(item.Id, ends.Beacon) : item;

        private static void PruneVoices(Vector3 origin)
        {
            Removed.Clear();
            foreach (var voice in Voices)
                if (!Sources.TryGetValue(voice.Value.Id, out var source)
                    || (voice.Key.StartsWith("sonar:")
                        ? !source.Category.LoopsFor(source.Item) || source.Item.DistanceTo(origin) > source.Category.EffectiveRange
                        : source.Item.DistanceTo(origin) > SonarSettings.TrackingRange))
                    Removed.Add(voice.Key);
            foreach (string voice in Removed) { Plugin.Audio.ReleaseVoice(voice); Voices.Remove(voice); }
        }

        private static bool LoopAudible(Source source) => NavigationCursor.AllowsLoop(source.Category.ModeFor(source.Item));

        private static bool Play(Source source) => PlayCue(source, source.Cue, "sonar:", SonarMix.Background);
        private static bool PlayTracking(Source source) => PlayCue(source,
            "ObjectTracking", "sonar-track:", level: source.Category.Profile.Number("TrackingVolume"));

        private static string FocusCue(Source source) => source.Category.LoopsFor(source.Item) ? "ObjectTracking" : source.Cue;

        private static bool PlayCue(Source source, string cue, string prefix, SonarMix mix = SonarMix.FocusOrTracking, float level = 1)
        {
            int id = source.Item.Id;
            string voice = prefix + id;
            int overlap = 0;
            while (Plugin.Audio.IsVoicePlaying(voice)) voice = prefix + id + ":" + ++overlap;
            float volume = source.Category.EffectiveVolume;
            if (mix == SonarMix.Background && source.OwnerId == _trackedId)
                level = source.Category.Profile.Number("TrackedLoopVolume");
            if (!Plugin.Audio.PlayVoiceAt(voice, cue, source.Item.NearestPoint(ListenerPosition()),
                volume * level, new PlaybackOptions { Sonar = mix, Combat = source.Category.Profile.Id == SonarProfile.Combat })) return false;
            Voices[voice] = (id, source.OwnerId, volume);
            PingCount++;
            return true;
        }

        private static Source Resolve(ScanItem item)
        {
            if (!Allowed || item == null || item.Id == NavigationCursor.Player.Handle) return null;
            EnsureContext();
            var category = SettingsFor(item, CurrentProfile);
            string cue = CueFor(category, item);
            return cue == null ? null : new Source { Item = BeaconItem(item), Cue = cue, Category = category };
        }

        internal static void Review(ScanItem item)
        {
            try
            {
                var source = Resolve(item);
                if (source == null) { StopTracking(); return; }
                _nextScan = 0;
                Focus(source, Time.unscaledTime, source.Item.DistanceTo(ListenerPosition()) <= SonarSettings.TrackingRange);
            }
            catch (Exception e) { Plugin.Log.LogError($"[sonar:review] {e}"); }
        }

        internal static string Beacon(ScanItem item, bool toggle)
        {
            if (toggle && item != null && _trackedId == item.Id)
            {
                StopTracking();
                return Loc.T("scanner.tracking_off");
            }
            var source = Resolve(item);
            if (source == null || source.Item.DistanceTo(ListenerPosition()) > SonarSettings.TrackingRange)
                return Loc.T("scanner.no_beacon");
            _nextScan = 0;
            if (toggle) StartTracking(source, Time.unscaledTime);
            Pulse(source, Time.unscaledTime, toggle);
            return toggle ? Loc.T("scanner.tracking_on") : null;
        }

        private static void StartTracking(Source source, double now)
        {
            if (_trackedId == source.Item.Id) return;
            StopTracking();
            _trackedId = source.Item.Id;
            SetTrackedLoopLevel(source.Category.Profile.Number("TrackedLoopVolume"));
            TrackingClock.Restart(now);
        }

        private static void Focus(Source source, double now, bool audible)
        {
            if (source.Category.AutoTrackEnabled) StartTracking(source, now);
            else if (_trackedId.HasValue && _trackedId != source.Item.Id) StopTracking();
            if (!audible) return;
            if (_trackedId == source.Item.Id) Pulse(source, now, true);
            else if (source.Category.FocusEnabled) PlayCue(source, FocusCue(source), "sonar-focus:");
        }

        private static void Pulse(Source source, double now, bool repeating)
        {
            bool played = repeating ? PlayTracking(source) : PlayCue(source, "ObjectTracking", "sonar-focus:");
            if (played && _trackedId == source.Item.Id) TrackingClock.Restart(now);
        }

        // Include overlapping tails and both ends of a passage, without restarting any sound.
        private static void SetTrackedLoopLevel(float level)
        {
            if (!_trackedId.HasValue) return;
            foreach (var voice in Voices)
                if (voice.Value.Owner == _trackedId && voice.Key.StartsWith("sonar:"))
                    Plugin.Audio?.SetVoiceVolume(voice.Key, voice.Value.Volume * level);
        }

        internal static void StopTracking()
        {
            SetTrackedLoopLevel(1);
            _trackedId = null;
            Removed.Clear();
            foreach (string voice in Voices.Keys) if (voice.StartsWith("sonar-track:")) Removed.Add(voice);
            foreach (string voice in Removed) { Plugin.Audio?.ReleaseVoice(voice); Voices.Remove(voice); }
            TrackingClock.Restart(0);
        }

        private static void Suspend()
        {
            Field.Suspend();
            if (Plugin.Audio != null)
                foreach (string voice in Voices.Keys) Plugin.Audio.ReleaseVoice(voice);
            Voices.Clear(); Sources.Clear(); Candidates.Clear();
            _trackingSuspended = true;
            _nextScan = 0;
        }

        // Rebuild eligibility on the next tick without interrupting unrelated pulses or tracking.
        internal static void LoopsChanged() => _nextScan = 0;

        internal static void SettingsChanged() { Suspend(); Field.Reset(); }
        internal static void Reset()
        {
            Suspend(); Field.Reset(); _trackedId = null;
            _context = null; _profile = null;
        }
    }
}
