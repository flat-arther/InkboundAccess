using System;
using Loadstar;
using Loadstar.Audio;

namespace InkboundAccess.Audio
{
    // One independently controlled playback of a shared catalog buffer.
    public sealed class AudioSound : IDisposable
    {
        private readonly LoadstarMixer _mixer;
        private readonly uint _buffer;
        private SourceDesc _source;
        private bool _disposed;

        internal AudioSound(LoadstarMixer mixer, uint buffer)
        {
            _mixer = mixer;
            _buffer = buffer;
            _source = SourceDesc.Buffer_(0, buffer, Bounds.Point(default)).Relative(0);
        }

        internal AudioSound CreateVoice() => new AudioSound(_mixer, _buffer);
        public float Volume { get => _source.Gain; set { _source.Gain = value; Refresh(); } }
        public float Pitch { get => _source.Pitch; set { _source.Pitch = value; Refresh(); } }
        public float Pan { get; private set; }
        public bool Looping
        {
            get => _source.RepeatCount == 0;
            set { _source.RepeatCount = (ushort)(value ? 0 : 1); Refresh(); }
        }
        internal bool HasSource => _source.Id != 0;
        public bool IsPlaying { get { _mixer.Drain(); return HasSource; } }

        internal void SetMix(float pan, float pitch, float volume)
        {
            if ((_source.Flags & SourceFlags.Relative) != 0 && Pan == pan && Pitch == pitch && Volume == volume) return;
            Pan = pan;
            _source = _source.Relative(pan);
            _source.Pitch = pitch;
            _source.Gain = volume;
            Refresh();
        }

        internal void SetSonar(float east, float north, float distance, float volume, float pitch = 1)
        {
            const float width = 1.5f;
            if (distance <= .01f) east = north = 0;
            // Expose effective pan to diagnostics. Loadstar receives the full bearing
            // so it can distinguish front from back even at identical lateral offsets.
            Pan = east / Math.Max(width, distance);
            _source.Flags &= ~SourceFlags.Relative;
            _source.Bounds = Bounds.Point(new Vec3(east, 0, -north));
            _source.PanWidth = width;
            _source.Pitch = pitch;
            _source.Gain = volume;
            Refresh();
        }

        private void Refresh()
        {
            if (_source.Id != 0 && IsPlaying) _mixer.Update(_source);
        }

        public void Play()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(AudioSound));
            Stop();
            _source.Id = _mixer.Start(this, _source);
        }

        public void Stop()
        {
            if (_source.Id == 0) return;
            _mixer.Remove(_source.Id);
            _source.Id = 0;
        }

        public void Dispose()
        {
            Stop();
            _disposed = true;
        }
    }
}
