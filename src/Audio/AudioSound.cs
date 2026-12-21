using System;
using UnityEngine;

namespace InkboundAccess.Audio
{
    public enum AttenuationModel { None, Inverse, Linear, Exponential }

    /// <summary>A decoded sound owned by an AudioPlayer. Dispose releases its decoder and encoded data.</summary>
    public sealed class AudioSound : IDisposable
    {
        private readonly AudioPlayer _player;
        internal IntPtr Handle;

        internal AudioSound(AudioPlayer player, IntPtr handle)
        {
            _player = player;
            Handle = handle;
        }

        private T Read<T>(Func<IntPtr, T> action) => _player.WithSound(this, action);
        private void Write(Action<IntPtr> action) => _player.WithSound(this, h => { action(h); return 0; });

        // One worker round trip for a positional mix, rather than one wait per property.
        internal void SetMix(float pan, float pitch, float volume, float? rearDb = null, bool clearSonar = false) => Write(h =>
        {
            if (rearDb.HasValue || clearSonar)
                AudioPlayer.Check(Miniaudio.ia_sound_set_sonar(h, pan, rearDb ?? 0, clearSonar ? 0 : 1));
            else Miniaudio.ia_sound_set_pan(h, pan);
            Miniaudio.ia_sound_set_pitch(h, pitch);
            Miniaudio.ia_sound_set_volume(h, volume);
        });

        public float Volume
        {
            get => Read(Miniaudio.ia_sound_get_volume);
            set => Write(h => Miniaudio.ia_sound_set_volume(h, value));
        }
        public float Pitch
        {
            get => Read(Miniaudio.ia_sound_get_pitch);
            set => Write(h => Miniaudio.ia_sound_set_pitch(h, value));
        }
        public float Pan
        {
            get => Read(Miniaudio.ia_sound_get_pan);
            set => Write(h => Miniaudio.ia_sound_set_pan(h, value));
        }
        public float MinDistance
        {
            get => Read(Miniaudio.ia_sound_get_min_distance);
            set => Write(h => Miniaudio.ia_sound_set_min_distance(h, value));
        }
        public float MaxDistance
        {
            get => Read(Miniaudio.ia_sound_get_max_distance);
            set => Write(h => Miniaudio.ia_sound_set_max_distance(h, value));
        }
        public bool Looping
        {
            get => Read(h => Miniaudio.ia_sound_get_looping(h) != 0);
            set => Write(h => Miniaudio.ia_sound_set_looping(h, value ? 1 : 0));
        }
        public bool Spatialized
        {
            get => Read(h => Miniaudio.ia_sound_get_spatialized(h) != 0);
            set => Write(h => Miniaudio.ia_sound_set_spatialized(h, value ? 1 : 0));
        }
        public bool IsPlaying => Read(h => Miniaudio.ia_sound_get_playing(h) != 0);
        public Vector3 Position
        {
            get => Read(h =>
            {
                Miniaudio.ia_sound_get_position(h, out float x, out float y, out float z);
                return new Vector3(x, y, z);
            });
            set => Write(h => Miniaudio.ia_sound_set_position(h, value.x, value.y, value.z));
        }
        public Vector3 Direction
        {
            set => Write(h => Miniaudio.ia_sound_set_direction(h, value.x, value.y, value.z));
        }
        public Vector3 Velocity
        {
            set => Write(h => Miniaudio.ia_sound_set_velocity(h, value.x, value.y, value.z));
        }
        public AttenuationModel Attenuation
        {
            set
            {
                if (!Enum.IsDefined(typeof(AttenuationModel), value)) throw new ArgumentOutOfRangeException(nameof(value));
                Write(h => Miniaudio.ia_sound_set_attenuation(h, (int)value));
            }
        }

        public void Play() => Write(h => AudioPlayer.Check(Miniaudio.ia_sound_play(h)));
        public void Pause() => Write(h => AudioPlayer.Check(Miniaudio.ia_sound_pause(h)));
        public void Stop() => Write(h => AudioPlayer.Check(Miniaudio.ia_sound_stop(h)));
        public void Dispose() => _player.Destroy(this);
    }
}
