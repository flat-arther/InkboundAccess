using System;
using System.IO;
using System.Collections;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using InkboundAccess.Audio;
using UnityEngine;

static class Program
{
    static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    static void Near(float actual, float expected) => Check(Math.Abs(actual - expected) < .001f, $"Expected {expected}, got {actual}");

    // Inspect the actual native mixer settings without exposing manager-owned sounds to mod features.
    static AudioSound ManagedSound(AudioManager manager, string id)
    {
        var records = (IDictionary)typeof(AudioManager).GetField("_sounds", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(manager);
        var record = records[id];
        return (AudioSound)record.GetType().GetField("Sound").GetValue(record);
    }

    static void Throws<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new Exception("Expected " + typeof(T).Name);
    }

    static AudioSound VoiceSound(AudioManager manager, string id)
    {
        var voices = (IDictionary)typeof(AudioManager).GetField("_voices", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(manager);
        var record = voices[id];
        return (AudioSound)record.GetType().GetField("Sound").GetValue(record);
    }

    static void Main()
    {
        var directory = Path.Combine(AppContext.BaseDirectory, "audio");
        using (var player = new AudioPlayer())
        {
            player.MasterVolume = 0;
            Near(player.MasterVolume, 0);
            Throws<InvalidOperationException>(() => player.Load(new byte[] { 1, 2, 3, 4 }));
            foreach (var definition in AudioSounds.All)
            {
                using var cue = player.Load(Path.Combine(directory, definition.Tag, definition.File));
                Check(!cue.IsPlaying && !cue.Spatialized, "Cue starts stopped and unspatialized");
            }
            using var sound = player.Load(Path.Combine(directory, "General", "object_enter.wav"));
            sound.Volume = .25f;
            sound.Pan = -.75f;
            sound.Pitch = 1.25f;
            Near(sound.Volume, .25f);
            Near(sound.Pan, -.75f);
            Near(sound.Pitch, 1.25f);
            sound.SetMix(.5f, .75f, .6f);
            Near(sound.Pan, .5f);
            Near(sound.Pitch, .75f);
            Near(sound.Volume, .6f);
            sound.Looping = true;
            sound.Spatialized = true;
            Check(sound.Looping && sound.Spatialized, "Native flags round trip");
            sound.Position = new Vector3(2, 3, 4);
            Near(sound.Position.x, 2);
            Near(sound.Position.y, 3);
            Near(sound.Position.z, 4);
            sound.Direction = new Vector3(0, 0, -1);
            sound.Velocity = new Vector3(1, 0, 0);
            sound.MinDistance = 2;
            sound.MaxDistance = 20;
            Near(sound.MinDistance, 2);
            Near(sound.MaxDistance, 20);
            foreach (AttenuationModel model in Enum.GetValues<AttenuationModel>()) sound.Attenuation = model;
            player.SetListenerPosition(new Vector3(1, 0, 0));
            player.SetListenerDirection(new Vector3(0, 0, -1));
            player.SetListenerWorldUp(new Vector3(0, 1, 0));
            player.SetListenerVelocity(new Vector3(0, 0, 0));
            sound.Play();
            Check(sound.IsPlaying, "Play starts sound");
            sound.Pause();
            Check(!sound.IsPlaying, "Pause stops sound");
            sound.Play();
            Check(sound.IsPlaying, "Paused sound resumes");
            sound.Stop();
            Check(!sound.IsPlaying, "Stop rewinds sound");
            sound.Looping = false;
            sound.Pitch = 8;
            sound.Play();
            Check(SpinWait.SpinUntil(() => !sound.IsPlaying, 5000), "One-shot reaches end");
            sound.Play();
            Check(sound.IsPlaying, "Completed sound restarts");
            Parallel.For(0, 20, i => { sound.Pan = i / 20f; _ = sound.Volume; });
            sound.Dispose();
            sound.Dispose();
            Throws<ObjectDisposedException>(() => sound.Play());
        }

        using (var manager = new AudioManager())
        {
            manager.MasterVolume = 0;
            Check(manager.Load(AudioSounds.All, directory, out var error), error);
            Check(manager.Definitions.Count == AudioSounds.All.Length, "All definitions loaded");
            var loop = new PlaybackOptions { Loop = true };
            foreach (var id in new[] { "HazardBedLeft", "HazardBedRight" })
            {
                float pan = id == "HazardBedLeft" ? -.5f : .5f;
                manager.SetVolume(id, .7f);
                Check(manager.Play(id, new PlaybackOptions { Loop = true, Pan = pan, Pitch = 1 }), "Bed loop starts");
                var bed = ManagedSound(manager, id);
                foreach (float pitch in new[] { 2f, 4f, 1f })
                {
                    manager.SetPitch(id, pitch);
                    manager.Tick();
                    Near(bed.Pitch, pitch);
                    Near(bed.Volume, .7f);
                    Near(bed.Pan, pan);
                    Check(bed.IsPlaying && bed.Looping, "Pitch changes preserve the bed loop and steady volume");
                }
                manager.Stop(id);
            }
            Check(manager.Play("ObjectEnter", loop), "Managed cue plays");
            Check(!manager.Play("ObjectEnter", new PlaybackOptions { SkipIfPlaying = true }), "SkipIfPlaying preserves playback");
            manager.SetTagVolume("General", .3f);
            manager.SetVolume("ObjectEnter", .4f);
            Near(manager.GetTagVolume("General"), .3f);
            manager.SetTagEnabled("General", false);
            Check(!manager.IsPlaying("ObjectEnter") && !manager.Play("ObjectEnter"), "Disabled tag stops and blocks cues");
            manager.SetTagEnabled("General", true);
            manager.Queue("ObjectEnter", 0, loop);
            manager.Tick();
            Check(manager.IsPlaying("ObjectEnter"), "Due queue plays");
            manager.Queue("ObjectEnter", 0, new PlaybackOptions { Loop = true, Pan = -.5f });
            manager.Queue("ObjectEnter", 0, new PlaybackOptions { Loop = true, Pan = .75f });
            manager.Queue("ObjectEnter", 60000, new PlaybackOptions { Loop = true, Pan = -1 });
            manager.Tick();
            Near(ManagedSound(manager, "ObjectEnter").Pan, .75f);
            manager.Tick();
            Near(ManagedSound(manager, "ObjectEnter").Pan, .75f);
            manager.PauseTag("General");
            Check(!manager.IsPlaying("ObjectEnter"), "Tag pauses");
            manager.Queue("ObjectEnter", 0, loop);
            manager.Stop("ObjectEnter");
            manager.Tick();
            Check(!manager.IsPlaying("ObjectEnter"), "Stop cancels queue");
            manager.Queue("ObjectEnter", 0, loop);
            manager.SetTagEnabled("General", false);
            manager.SetTagEnabled("General", true);
            manager.Tick();
            Check(!manager.IsPlaying("ObjectEnter"), "Disabling tag cancels queued playback");
            Vector3? listener = new Vector3(0, 0, 0);
            manager.Listener = () => listener;
            Check(manager.PlayAt("ObjectEnter", new Vector3(6, 0, 6), loop), "Positional cue plays");
            var positioned = ManagedSound(manager, "ObjectEnter");
            Near(positioned.Pan, .5f);
            Near(positioned.Pitch, MathF.Pow(2, .5f));
            Near(positioned.Volume, .3f * .4f * (1 - MathF.Sqrt(72) / 30));
            listener = new Vector3(3, 0, 3);
            manager.Tick();
            Near(positioned.Pan, .25f);
            Near(positioned.Pitch, MathF.Pow(2, .25f));
            Near(positioned.Volume, .3f * .4f * (1 - MathF.Sqrt(18) / 30));
            manager.PlayAt("ObjectEnter", new Vector3(-50, 0, -50), loop);
            Near(positioned.Pan, -1);
            Near(positioned.Pitch, .5f);
            Near(positioned.Volume, 0);
            listener = null;
            manager.Tick();
            Check(!manager.IsPlaying("ObjectEnter"), "Unavailable listener stops positional cue");
            Near(positioned.Pan, 0);
            Near(positioned.Pitch, 1);
            Near(positioned.Volume, .3f * .4f);
            Check(!manager.PlayAt("ObjectEnter", new Vector3(0, 0, 0)), "No playback with unavailable listener");
            manager.QueueAt("ObjectEnter", new Vector3(2, 0, 2), 0, new PlaybackOptions { Loop = true, Listener = new Vector3(0, 0, 0) });
            manager.Tick();
            Check(manager.IsPlaying("ObjectEnter"), "Queued fixed-listener cue plays");
            manager.Load(new[] { new SoundDefinition("Missing", "missing", "absent.wav", "name", "desc") }, directory, out error);
            Check(error.Contains("Missing") && !manager.Play("Missing"), "Failed load leaves other cues usable");
            Check(manager.Play("ObjectEnter", loop), "Existing cue survives partial load failure");
            var fixedLoop = new PlaybackOptions { Loop = true, Listener = new Vector3(0, 0, 0) };
            Check(manager.PlayVoiceAt("left", "ObjectEnter", new Vector3(-6, 0, 0), .4f, fixedLoop), "First independent voice plays");
            Check(manager.PlayVoiceAt("right", "ObjectEnter", new Vector3(6, 0, 0), .8f, fixedLoop), "Second same-cue voice plays");
            var leftVoice = VoiceSound(manager, "left"); var rightVoice = VoiceSound(manager, "right");
            Check(leftVoice.IsPlaying && rightVoice.IsPlaying && manager.IsPlaying("ObjectEnter"), "Independent voices and canonical cue coexist");
            Near(leftVoice.Pan, -.5f); Near(rightVoice.Pan, .5f);
            manager.UpdateVoicePosition("left", new Vector3(-3, 0, 0)); manager.Tick();
            Near(leftVoice.Pan, -.25f); Near(rightVoice.Pan, .5f);
            manager.SetTagVolume("General", .5f);
            Near(leftVoice.Volume, .5f * .4f * .9f);
            Near(rightVoice.Volume, .5f * .8f * .8f);
            manager.ReleaseVoice("left");
            Throws<ObjectDisposedException>(() => leftVoice.Play());
            Check(rightVoice.IsPlaying, "Releasing one entity does not stop another");
            manager.PauseTag("General");
            Check(!rightVoice.IsPlaying, "Tag pause reaches independent voices");
            manager.PlayVoiceAt("right", "ObjectEnter", new Vector3(6, 0, 0), .8f, fixedLoop);
            manager.SetTagEnabled("General", false);
            Check(!rightVoice.IsPlaying && !manager.PlayVoiceAt("blocked", "ObjectEnter", new Vector3(0, 0, 0), 1, fixedLoop), "Tag disable stops and blocks emitters");
            manager.SetTagEnabled("General", true);
            manager.PlayVoiceAt("right", "ObjectEnter", new Vector3(6, 0, 0), .8f, fixedLoop);
            manager.StopTag("General"); Check(!rightVoice.IsPlaying, "Tag stop reaches independent voices");
            manager.ReleaseVoice("right"); manager.ReleaseVoice("right");
            var pulse = new PlaybackOptions { Loop = true, Sonar = SonarMix.FocusOrTracking };
            listener = new Vector3(0, 0, 0);
            Check(manager.PlayVoiceAt("pulse", "ObjectEnter", new Vector3(3, 0, -4), 1, pulse), "Rear pulse starts");
            var voice = VoiceSound(manager, "pulse");
            Near(voice.Pan, .6f); Near(voice.Pitch, 1); Near(voice.Volume, .5f * 8 / 13);
            listener = new Vector3(4, 0, -4);
            manager.UpdateVoicePosition("pulse", new Vector3(-10, 0, 10)); manager.Tick();
            Near(voice.Pan, -1 / MathF.Sqrt(2)); Near(voice.Volume, .5f * 8 / (8 + 14 * MathF.Sqrt(2)));
            Check(voice.IsPlaying, "Listener movement preserves a pulse in progress");
            foreach (var sample in new[] { (3, -4, -1f / 1.5f, 8f / 9), (4, -4, 0f, 1f),
                (4, 4, 0f, .5f), (104, -4, 1f, .15f), (4, -12, 0f, .5f) })
            {
                manager.PlayVoiceAt("pulse", "ObjectEnter", new Vector3(sample.Item1, 0, sample.Item2), 1, pulse);
                Near(voice.Pan, sample.Item3); Near(voice.Pitch, 1); Near(voice.Volume, .5f * sample.Item4);
            }
            pulse.Sonar = SonarMix.Background;
            listener = new Vector3(0, 0, 0);
            foreach (float x in new[] { -100f, -8f, -2f, -1f, -.5f, -.005f, 0, .005f, .5f, 1, 2, 8, 100 })
            {
                manager.PlayVoiceAt("pulse", "ObjectEnter", new Vector3(x, 0, 0), 1, pulse);
                Near(voice.Pan, Math.Abs(x) <= .01f ? 0 : Math.Clamp(x / 1.5f, -1, 1));
                Near(voice.Volume, .5f * Math.Max(.1f, 6 / (6 + Math.Abs(x))));
            }
            manager.PlayVoiceAt("pulse", "ObjectEnter", new Vector3(3, 0, -4), 1, pulse);
            Near(voice.Pan, .6f);
            pulse.Combat = true;
            manager.PlayVoiceAt("pulse", "ObjectEnter", new Vector3(4, 0, 0), 1, pulse);
            Near(voice.Volume, .25f);
            pulse.Sonar = SonarMix.FocusOrTracking;
            manager.PlayVoiceAt("pulse", "ObjectEnter", new Vector3(6, 0, 0), 1, pulse);
            Near(voice.Volume, .25f);
            listener = new Vector3(6, 0, 0);
            manager.Tick();
            Near(voice.Pan, 0); Near(voice.Volume, .5f);
            listener = new Vector3(0, 0, 0);
            manager.StopVoice("pulse");
            Check(!manager.IsVoicePlaying("pulse") && !manager.IsVoicePlaying("missing"), "Stopped and missing voices do not block groups");
            manager.StopVoice("missing");
            manager.PlayVoiceAt("pulse", "ObjectEnter", new Vector3(0, 0, 6), 1, fixedLoop);
            Near(voice.Pitch, MathF.Pow(2, .5f));
            manager.ReleaseVoice("pulse");
            Check(!manager.IsVoicePlaying("pulse"), "Released voice no longer blocks its group");
            Throws<ArgumentException>(() => manager.Play("NotInCatalog"));
            manager.Queue("ObjectEnter", 10000, loop);
            manager.Dispose();
            manager.Dispose();
            Throws<ObjectDisposedException>(() => manager.Tick());
        }
        var exiting = new AudioPlayer();
        var stale = exiting.Load(Path.Combine(directory, "General", "object_enter.wav"));
        exiting.MasterVolume = 0;
        stale.Looping = true;
        stale.Play();
        exiting.Dispose();
        stale.Dispose();
        Throws<ObjectDisposedException>(() => stale.Play());
        Console.WriteLine("Audio checks passed: catalog assets, playback, properties, concurrency, queues, tags, listener loss, partial load failure and shutdown.");
    }
}
