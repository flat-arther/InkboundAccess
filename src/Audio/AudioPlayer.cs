using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace InkboundAccess.Audio
{
    /// <summary>Owns the miniaudio device and sounds. All backend calls run on one private worker.</summary>
    public sealed class AudioPlayer : IDisposable
    {
        private readonly BlockingCollection<Action> _tasks = new BlockingCollection<Action>();
        private readonly HashSet<AudioSound> _sounds = new HashSet<AudioSound>();
        private readonly object _gate = new object();
        private readonly Thread _worker;
        private IntPtr _engine;
        private bool _disposed;

        public AudioPlayer()
        {
            _worker = new Thread(Run) { IsBackground = true, Name = "InkboundAccess.Audio" };
            _worker.SetApartmentState(ApartmentState.MTA);
            _worker.Start();
            try { Execute(() => { Check(Miniaudio.ia_engine_create(out _engine)); return 0; }); }
            catch
            {
                Dispose();
                throw;
            }
        }

        private void Run()
        {
            foreach (var task in _tasks.GetConsumingEnumerable()) task();
        }

        private T Execute<T>(Func<T> action)
        {
            Task<T> task;
            lock (_gate)
            {
                if (_disposed) throw new ObjectDisposedException(nameof(AudioPlayer));
                task = Submit(action);
            }
            return task.GetAwaiter().GetResult();
        }

        private Task<T> Submit<T>(Func<T> action)
        {
            var task = new TaskCompletionSource<T>();
            _tasks.Add(() =>
            {
                try { task.SetResult(action()); }
                catch (Exception e) { task.SetException(e); }
            });
            return task.Task;
        }

        internal static void Check(int result)
        {
            if (result != 0) throw new InvalidOperationException("miniaudio: " + Marshal.PtrToStringAnsi(Miniaudio.ia_error(result)));
        }

        public AudioSound Load(string path) => Load(File.ReadAllBytes(path));

        public AudioSound Load(byte[] data)
        {
            if (data == null || data.Length == 0) throw new ArgumentException("Sound data is empty", nameof(data));
            return Execute(() =>
            {
                Check(Miniaudio.ia_sound_load(_engine, data, (UIntPtr)data.Length, out IntPtr handle));
                var sound = new AudioSound(this, handle);
                _sounds.Add(sound);
                return sound;
            });
        }

        internal T WithSound<T>(AudioSound sound, Func<IntPtr, T> action) => Execute(() =>
        {
            if (sound.Handle == IntPtr.Zero) throw new ObjectDisposedException(nameof(AudioSound));
            return action(sound.Handle);
        });

        internal void Destroy(AudioSound sound)
        {
            lock (_gate)
            {
                if (_disposed) return;
                // Serialize with disposal so an already queued destroy cannot outlive the engine.
                Submit(() =>
                {
                    if (_sounds.Remove(sound))
                    {
                        Miniaudio.ia_sound_destroy(sound.Handle);
                        sound.Handle = IntPtr.Zero;
                    }
                    return 0;
                }).GetAwaiter().GetResult();
            }
        }

        public float MasterVolume
        {
            get => Execute(() => Miniaudio.ia_engine_get_volume(_engine));
            set => Execute(() => { Check(Miniaudio.ia_engine_set_volume(_engine, value)); return 0; });
        }

        public void SetListenerPosition(Vector3 v) => Execute(() => { Miniaudio.ia_listener_set_position(_engine, v.x, v.y, v.z); return 0; });
        public void SetListenerDirection(Vector3 v) => Execute(() => { Miniaudio.ia_listener_set_direction(_engine, v.x, v.y, v.z); return 0; });
        public void SetListenerWorldUp(Vector3 v) => Execute(() => { Miniaudio.ia_listener_set_world_up(_engine, v.x, v.y, v.z); return 0; });
        public void SetListenerVelocity(Vector3 v) => Execute(() => { Miniaudio.ia_listener_set_velocity(_engine, v.x, v.y, v.z); return 0; });

        public void Dispose()
        {
            lock (_gate)
            {
                if (_disposed) return;
                _disposed = true;
                try
                {
                    Submit(() =>
                    {
                        foreach (var sound in _sounds)
                        {
                            Miniaudio.ia_sound_destroy(sound.Handle);
                            sound.Handle = IntPtr.Zero;
                        }
                        _sounds.Clear();
                        if (_engine != IntPtr.Zero) Miniaudio.ia_engine_destroy(_engine);
                        _engine = IntPtr.Zero;
                        return 0;
                    }).GetAwaiter().GetResult();
                }
                finally
                {
                    _tasks.CompleteAdding();
                    _worker.Join();
                    _tasks.Dispose();
                }
            }
        }
    }
}
