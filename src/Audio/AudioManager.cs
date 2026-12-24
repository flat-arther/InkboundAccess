using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using UnityEngine;

namespace InkboundAccess.Audio
{
    public enum SonarMix { None, Background, FocusOrTracking }

    public sealed class PlaybackOptions
    {
        public bool SkipIfPlaying { get; set; }
        public bool Loop { get; set; }
        public float Pan { get; set; }
        public float Pitch { get; set; } = 1;
        public Vector3? Listener { get; set; }
        public float? MaxDistance { get; set; }
        public SonarMix Sonar { get; set; }
        public bool Combat { get; set; }

        internal bool Preview { get; set; }

        internal PlaybackOptions Copy() => (PlaybackOptions)MemberwiseClone();
    }

    /// <summary>Tagged cues and positional mixing, ported from Dos2Access. Call on the game thread.</summary>
    public sealed class AudioManager : IDisposable
    {
        private sealed class Record
        {
            public SoundDefinition Definition;
            public AudioSound Sound;
            public float Gain;
            public float Volume = 1;
            public float DistanceGain = 1;
            public Vector3? Position;
            public Vector3? ListenerPosition;
            public float MaxDistance;
            public SonarMix Sonar;
            public bool Combat;
            public Vector3? LastOffset;
            public bool SonarPulse => Sonar != SonarMix.None;
            public float BasePitch = 1;
        }

        private sealed class Pending
        {
            public string Id;
            public Vector3? Position;
            public double Due;
            public PlaybackOptions Options;
        }

        private readonly LoadstarMixer _mixer;
        internal int LoadstarCueCount => _sounds.Count;
        private readonly Dictionary<string, SoundDefinition> _definitions = new Dictionary<string, SoundDefinition>();
        private readonly Dictionary<string, Record> _sounds = new Dictionary<string, Record>();
        private readonly Dictionary<string, Record> _voices = new Dictionary<string, Record>();
        private readonly Dictionary<string, List<Record>> _tags = new Dictionary<string, List<Record>>();
        private readonly Dictionary<string, float> _tagVolumes = new Dictionary<string, float>();
        private readonly HashSet<string> _disabledTags = new HashSet<string>();
        private readonly List<Pending> _pending = new List<Pending>();
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private bool _disposed;
        private bool _loopsChanged;
        internal SoundHistory History { get; } = new SoundHistory();

        public float PanDistance { get; set; } = 12;
        public float PitchDistance { get; set; } = 12;
        public float PitchSemitones { get; set; } = 12;
        public float MaxDistance { get; set; } = 30;
        public Func<Vector3?> Listener { get; set; }
        public IReadOnlyDictionary<string, SoundDefinition> Definitions { get; }
        public float MasterVolume
        {
            get { ThrowIfDisposed(); return _mixer.Volume; }
            set { ThrowIfDisposed(); _mixer.Volume = value; _loopsChanged = true; }
        }

        public AudioManager() : this(new LoadstarMixer()) { }

        internal AudioManager(LoadstarMixer mixer)
        {
            _mixer = mixer;
            Definitions = new ReadOnlyDictionary<string, SoundDefinition>(_definitions);
        }

        /// <summary>Load assets/audio/Tag/File. Failed definitions stay registered; other cues remain usable.</summary>
        public bool Load(IEnumerable<SoundDefinition> definitions, string directory, out string error)
        {
            ThrowIfDisposed();
            var errors = new List<string>();
            foreach (var definition in definitions)
            {
                _definitions.Add(definition.Id, definition);
                if (!_tags.ContainsKey(definition.Tag)) _tags.Add(definition.Tag, new List<Record>());
                try
                {
                    var record = new Record
                    {
                        Definition = definition,
                        Sound = _mixer.Load(Path.Combine(directory, definition.Tag, definition.File)),
                        Gain = (float)Math.Pow(10, definition.Gain / 20)
                    };
                    _sounds.Add(definition.Id, record);
                    _tags[definition.Tag].Add(record);
                    ApplyVolume(record);
                }
                catch (Exception e) { errors.Add(definition.Id + ": " + e.Message); }
            }
            error = string.Join(Environment.NewLine, errors);
            return errors.Count == 0;
        }

        private void ThrowIfDisposed()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(AudioManager));
        }

        private Record GetRecord(string id)
        {
            ThrowIfDisposed();
            if (!_definitions.ContainsKey(id)) throw new ArgumentException("Unknown sound: " + id, nameof(id));
            _sounds.TryGetValue(id, out var record);
            return record;
        }

        private List<Record> GetTag(string tag)
        {
            ThrowIfDisposed();
            if (!_tags.TryGetValue(tag, out var records)) throw new ArgumentException("Unknown sound tag: " + tag, nameof(tag));
            return records;
        }

        private float MixVolume(Record record) => GetTagVolume(record.Definition.Tag) * record.Gain * record.Volume * record.DistanceGain;

        private void ApplyVolume(Record record)
        {
            record.Sound.Volume = MixVolume(record);
            if (record.Sound.Looping) _loopsChanged = true;
        }

        private bool ApplyPosition(Record record)
        {
            var listener = record.ListenerPosition ?? Listener?.Invoke();
            if (!listener.HasValue) return false;
            var offset = record.Position.Value - listener.Value;
            var distance = Mathf.Sqrt(offset.x * offset.x + offset.z * offset.z);
            if (record.SonarPulse)
            {
                if (record.LastOffset is Vector3 last && last.x == offset.x && last.z == offset.z) return true;
                record.LastOffset = offset;
                bool background = record.Sonar == SonarMix.Background;
                float reference = background ? (record.Combat ? 4 : 6) : (record.Combat ? 6 : 8);
                record.DistanceGain = Math.Max(background ? .10f : .15f, reference / (reference + distance));
                record.Sound.SetSonar(offset.x, offset.z, distance, MixVolume(record), record.BasePitch);
                return true;
            }
            var semitones = Mathf.Clamp(offset.z / PitchDistance, -1, 1) * PitchSemitones;
            record.DistanceGain = Mathf.Clamp01(1 - distance / record.MaxDistance);
            record.Sound.SetMix(Mathf.Clamp(offset.x / PanDistance, -1, 1),
                record.BasePitch * Mathf.Pow(2, semitones / 12),
                MixVolume(record));
            return true;
        }

        private void ClearPosition(Record record)
        {
            if (!record.Position.HasValue) return;
            record.Position = null;
            record.ListenerPosition = null;
            record.DistanceGain = 1;
            record.LastOffset = null;
            record.Sound.SetMix(0, 1, MixVolume(record));
            record.Sonar = SonarMix.None;
        }

        private bool CanPlay(Record record, PlaybackOptions options) => record != null
            && !_disabledTags.Contains(record.Definition.Tag)
            && !(options != null && options.SkipIfPlaying && record.Sound.IsPlaying);

        private void Start(Record record, PlaybackOptions options)
        {
            record.Sound.Play();
            if (options?.Preview == true) return;
            if (record.Sound.Looping) _loopsChanged = true;
            else if (_mixer.Volume > 0 && record.Sound.Volume > 0) History.Played(record.Definition.Id);
        }

        // Sample the final mix after all volume changes for this frame.
        private void UpdateLoopHistory()
        {
            if (!_loopsChanged) return;
            _loopsChanged = false;
            float Gain(string id) => _sounds.TryGetValue(id, out var record)
                && record.Sound.Looping && record.Sound.HasSource ? record.Sound.Volume * _mixer.Volume : 0;
            foreach (string id in AudioSounds.WallTones) History.DirectionalTone(id, Gain(id));
            foreach (string id in AudioSounds.HazardTones) History.DirectionalTone(id, Gain(id));
            History.Loop("HazardBedLeft", Gain("HazardBedLeft") > 0 || Gain("HazardBedRight") > 0);
        }

        public bool Play(string id, PlaybackOptions options = null)
        {
            var record = GetRecord(id);
            if (!CanPlay(record, options)) return false;
            record.Sound.Stop();
            ClearPosition(record);
            record.Sound.SetMix(options?.Pan ?? 0, options?.Pitch ?? 1, MixVolume(record));
            record.Sound.Looping = options?.Loop ?? false;
            Start(record, options);
            return true;
        }

        public bool PlayAt(string id, Vector3 position, PlaybackOptions options = null)
        {
            var record = GetRecord(id);
            if (!CanPlay(record, options)) return false;
            if (!(options?.Listener).HasValue && Listener == null) throw new InvalidOperationException("Positional sounds need a listener");
            if (PanDistance <= 0 || PitchDistance <= 0 || (options?.MaxDistance ?? MaxDistance) <= 0)
                throw new InvalidOperationException("Positional mixing distances must be positive");
            record.Sound.Stop();
            record.Sound.Looping = options?.Loop ?? false;
            if (record.SonarPulse) ClearPosition(record);
            record.Position = position;
            record.Sonar = options?.Sonar ?? SonarMix.None;
            record.Combat = options?.Combat ?? false;
            record.BasePitch = options?.Pitch ?? 1;
            record.ListenerPosition = options?.Listener;
            record.MaxDistance = options?.MaxDistance ?? MaxDistance;
            if (!ApplyPosition(record))
            {
                ClearPosition(record);
                return false;
            }
            Start(record, options);
            return true;
        }

        /// <summary>Independent emitter keyed by stable owner ID. Reuses decoded voices until released.</summary>
        public bool PlayVoiceAt(string voiceId, string id, Vector3 position, float volume, PlaybackOptions options = null)
        {
            var template = GetRecord(id);
            if (template == null || !IsTagEnabled(template.Definition.Tag)) return false;
            if (!(options?.Listener).HasValue && Listener == null) throw new InvalidOperationException("Positional sounds need a listener");
            if (PanDistance <= 0 || PitchDistance <= 0 || (options?.MaxDistance ?? MaxDistance) <= 0)
                throw new InvalidOperationException("Positional mixing distances must be positive");
            if (_voices.TryGetValue(voiceId, out var record) && record.Definition.Id != id)
            { ReleaseVoice(voiceId); record = null; }
            if (record == null)
            {
                record = new Record { Definition = template.Definition,
                    Gain = template.Gain, Sound = template.Sound.CreateVoice() };
                _voices.Add(voiceId, record);
                _tags[record.Definition.Tag].Add(record);
            }
            if (!CanPlay(record, options)) return false;
            record.Sound.Stop();
            record.Volume = volume;
            if (record.SonarPulse) ClearPosition(record);
            record.Position = position;
            record.Sonar = options?.Sonar ?? SonarMix.None;
            record.Combat = options?.Combat ?? false;
            record.BasePitch = options?.Pitch ?? 1;
            record.ListenerPosition = options?.Listener;
            record.MaxDistance = options?.MaxDistance ?? MaxDistance;
            record.Sound.Looping = options?.Loop ?? false;
            if (!ApplyPosition(record)) { ClearPosition(record); return false; }
            Start(record, options);
            return true;
        }

        public void UpdateVoicePosition(string voiceId, Vector3 position)
        {
            ThrowIfDisposed();
            if (_voices.TryGetValue(voiceId, out var record) && record.Position.HasValue) record.Position = position;
        }

        internal bool IsVoicePositioned(string voiceId) =>
            _voices.TryGetValue(voiceId, out var record) && record.Position.HasValue;

        public bool IsVoicePlaying(string voiceId)
        {
            ThrowIfDisposed();
            return _voices.TryGetValue(voiceId, out var record) && record.Sound.IsPlaying;
        }

        internal void SetVoiceVolume(string voiceId, float volume)
        {
            ThrowIfDisposed();
            if (!_voices.TryGetValue(voiceId, out var record) || !record.Position.HasValue) return;
            record.Volume = volume;
            ApplyVolume(record);
        }

        public void StopVoice(string voiceId)
        {
            ThrowIfDisposed();
            if (!_voices.TryGetValue(voiceId, out var record)) return;
            record.Sound.Stop();
            ClearPosition(record);
        }

        public void ReleaseVoice(string voiceId)
        {
            ThrowIfDisposed();
            if (!_voices.TryGetValue(voiceId, out var record)) return;
            _voices.Remove(voiceId);
            _tags[record.Definition.Tag].Remove(record);
            record.Sound.Dispose();
        }

        public void Queue(string id, double delayMilliseconds, PlaybackOptions options = null) => Enqueue(id, null, delayMilliseconds, options);
        public void QueueAt(string id, Vector3 position, double delayMilliseconds, PlaybackOptions options = null) => Enqueue(id, position, delayMilliseconds, options);

        private void Enqueue(string id, Vector3? position, double delayMilliseconds, PlaybackOptions options)
        {
            GetRecord(id);
            _pending.Add(new Pending { Id = id, Position = position, Due = _clock.Elapsed.TotalMilliseconds + delayMilliseconds, Options = options?.Copy() });
        }

        public void ClearQueued(string id)
        {
            GetRecord(id);
            _pending.RemoveAll(item => item.Id == id);
        }

        public void Stop(string id)
        {
            var record = GetRecord(id);
            ClearQueued(id);
            if (record == null) return;
            if (record.Sound.Looping) _loopsChanged = true;
            record.Sound.Stop();
            ClearPosition(record);
        }

        // Managed Play has always restarted the cue, including after Pause.
        public void Pause(string id) => Stop(id);

        // Change the repeat count without restarting the current buffer.
        internal bool SetLoopingIfPlaying(string id, bool looping)
        {
            var record = GetRecord(id);
            if (record == null || !record.Sound.IsPlaying) return false;
            record.Sound.Looping = looping;
            _loopsChanged = true;
            return true;
        }

        public bool IsPlaying(string id) => GetRecord(id)?.Sound.IsPlaying ?? false;

        // Changes an existing loop without stopping or restarting it.
        public void SetPitch(string id, float pitch)
        {
            var record = GetRecord(id);
            if (record != null) record.Sound.Pitch = pitch;
        }

        public void SetVolume(string id, float volume)
        {
            var record = GetRecord(id);
            if (record == null) return;
            record.Volume = volume;
            ApplyVolume(record);
        }

        public void StopTag(string tag)
        {
            foreach (var definition in _definitions.Values)
                if (definition.Tag == tag) ClearQueued(definition.Id);
            foreach (var record in GetTag(tag)) { record.Sound.Stop(); ClearPosition(record); }
            _loopsChanged = true;
        }

        public void PauseTag(string tag) => StopTag(tag);

        public float GetTagVolume(string tag) => _tagVolumes.TryGetValue(tag, out float volume) ? volume : 1;

        public void SetTagVolume(string tag, float volume)
        {
            var records = GetTag(tag);
            _tagVolumes[tag] = volume;
            foreach (var record in records) ApplyVolume(record);
        }

        public bool IsTagEnabled(string tag) => !_disabledTags.Contains(tag);

        public void SetTagEnabled(string tag, bool enabled)
        {
            GetTag(tag);
            if (enabled) _disabledTags.Remove(tag);
            else
            {
                _disabledTags.Add(tag);
                StopTag(tag);
            }
        }

        public void Tick()
        {
            ThrowIfDisposed();
            _mixer.Drain();
            UpdateLoopHistory();
            UpdatePositions(_sounds.Values);
            UpdatePositions(_voices.Values);
            if (_pending.Count == 0) return;
            var now = _clock.Elapsed.TotalMilliseconds;
            List<Pending> due = null;
            for (int i = _pending.Count - 1; i >= 0; i--)
            {
                if (_pending[i].Due > now) continue;
                if (due == null) due = new List<Pending>();
                due.Insert(0, _pending[i]);
                _pending.RemoveAt(i);
            }
            if (due == null) return;
            foreach (var item in due)
            {
                if (item.Position.HasValue) PlayAt(item.Id, item.Position.Value, item.Options);
                else Play(item.Id, item.Options);
            }
        }

        private void UpdatePositions(IEnumerable<Record> records)
        {
            foreach (var record in records)
            {
                if (!record.Position.HasValue) continue;
                if (!record.Sound.IsPlaying) ClearPosition(record);
                else if (!ApplyPosition(record))
                {
                    record.Sound.Stop();
                    ClearPosition(record);
                }
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _pending.Clear();
            _mixer.Dispose();
            _sounds.Clear();
            _voices.Clear();
            _tags.Clear();
        }
    }
}
