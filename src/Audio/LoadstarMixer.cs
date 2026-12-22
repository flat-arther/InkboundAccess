using System;
using System.Collections.Generic;
using Loadstar;
using Loadstar.Audio;

namespace InkboundAccess.Audio
{
    // One device per module generation. Each catalog buffer lives as long as the
    // device, so independent sonar voices can share it without copying samples.
    internal sealed class LoadstarMixer : IDisposable
    {
        private readonly AudioDevice _device;
        private readonly uint _space;
        // This Loadstar revision reads the head model from each source's pre chain.
        private static readonly EffectDesc[] SonarEffects =
        {
            EffectDesc.Spatializer(ildCapDb: 12, panExponent: 1, itdMaxMs: .66f,
                shadowCornerHz: 1500, shadowMaxDb: 8, rearCornerHz: 3000, rearMaxDb: 10)
        };
        private readonly Dictionary<ulong, AudioSound> _active = new Dictionary<ulong, AudioSound>();
        private Finished[] _finished;
        private ulong _nextId;
        private float _gain = 1;
        private bool _disposed;

        internal LoadstarMixer(AudioDevice device = null)
        {
            Library.CheckAbi();
            _device = device ?? AudioDevice.Open();
            try
            {
                _space = _device.CreateSpace(SpaceMode.Planar);
                _device.SetListener(_space, default, new Vec3(0, 0, -1), new Vec3(0, 1, 0));
                _device.SetChain(ChainTarget.ForSpace(_space), new[]
                {
                    // AudioManager already applies the gameplay-specific gain curve.
                    EffectDesc.Distance(1, 0, 0, DistanceModel.None)
                });
            }
            catch { _device.Dispose(); throw; }
        }

        internal float Volume
        {
            get => _gain;
            set
            {
                _device.MasterGain(value);
                _gain = value;
            }
        }

        internal AudioSound Load(string path)
        {
            var pcm = WavFile.Load(path);
            return new AudioSound(this, _device.CreateBuffer(pcm.Samples, pcm.Channels, pcm.SampleRate));
        }

        internal void Drain()
        {
            if (_active.Count == 0) return;
            int count = _device.TakeFinished(ref _finished);
            for (int i = 0; i < count; ++i)
                if (_active.TryGetValue(_finished[i].Id, out var cue)) cue.Stop();
        }

        internal ulong Start(AudioSound sound, SourceDesc desc)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(LoadstarMixer));
            // A late completion for a previous play cannot cancel a replacement loop.
            desc.Id = ++_nextId;
            Update(desc);
            if ((desc.Flags & SourceFlags.Relative) == 0)
            {
                try { _device.SetChain(ChainTarget.SourcePre(_space, desc.Id), SonarEffects); }
                catch { _device.Remove(_space, desc.Id); throw; }
            }
            _active.Add(desc.Id, sound);
            return desc.Id;
        }

        internal void Update(SourceDesc desc) => _device.Upsert(_space, desc);

        internal void Remove(ulong id)
        {
            if (_disposed) return;
            _device.Remove(_space, id);
            _active.Remove(id);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            // Remove skips the dictionary once shutdown starts. Invalidate live
            // handles before the device releases their shared buffers.
            foreach (var sound in _active.Values) sound.Dispose();
            _active.Clear();
            _device.Dispose();
        }
    }
}
