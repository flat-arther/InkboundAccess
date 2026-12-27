using System;
using System.IO;
using System.Linq;
using System.Collections;
using System.Reflection;
using System.Threading;
using InkboundAccess.Audio;
using UnityEngine;

static class Program
{
    static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    static void Near(float actual, float expected) => Check(Math.Abs(actual - expected) < .001f, $"Expected {expected}, got {actual}");

    // Inspect the configured mix without exposing manager-owned sounds to mod features.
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

    static void CheckLoadstarPan()
    {
        foreach (float pan in new[] { -1f, -.5f, 0f, .5f, 1f })
        {
            var device = Loadstar.Audio.AudioDevice.OpenNull(48000, 256);
            using var mixer = new LoadstarMixer(device);
            var mono = new float[2048];
            Array.Fill(mono, .25f);
            var buffer = device.CreateBuffer(mono, 1, 48000);
            using var cue = new AudioSound(mixer, buffer) { Looping = true };
            cue.SetMix(pan, 1, .5f);
            cue.Play();
            var stereo = new float[512];
            for (int i = 0; i < 4; i++) device.Render(stereo);
            float angle = (pan + 1) * MathF.PI / 4;
            Near(stereo[510], .125f * MathF.Cos(angle));
            Near(stereo[511], .125f * MathF.Sin(angle));
            mixer.Volume = 0;
            for (int i = 0; i < 12; i++) device.Render(stereo);
            Near(stereo[510], 0);
            Near(stereo[511], 0);
            mixer.Volume = 1;
            for (int i = 0; i < 12; i++) device.Render(stereo);
            Near(stereo[510], .125f * MathF.Cos(angle));
            Near(stereo[511], .125f * MathF.Sin(angle));
        }
    }

    static void CheckHazardLoops(string directory)
    {
        foreach (string side in new[] { "left", "right" })
        foreach (float pitch in new[] { 1f, 1.37f, 2f })
        {
            var device = Loadstar.Audio.AudioDevice.OpenNull(48000, 256);
            using var mixer = new LoadstarMixer(device);
            using var cue = mixer.Load(Path.Combine(directory, "hazard", "inside_low", side + ".wav"));
            cue.Looping = true;
            cue.SetMix(-1, pitch, 1);
            cue.Play();
            var stereo = new float[512];
            float previous = 0, peakStep = 0;
            for (int frame = 0; frame < 9 * 48000; frame += 256)
            {
                device.Render(stereo);
                for (int i = 0; i < stereo.Length; i += 2)
                {
                    if (frame > 1024) peakStep = Math.Max(peakStep, Math.Abs(stereo[i] - previous));
                    previous = stereo[i];
                }
            }
            // Both 4-second loops change by less than .02 per input sample.
            Check(peakStep > .001f && peakStep < .05f, $"{side} thrum at {pitch}x, peak step {peakStep}");
        }
    }

    static void CheckSonar()
    {
        var device = Loadstar.Audio.AudioDevice.OpenNull(48000, 256);
        using var mixer = new LoadstarMixer(device);
        var samples = new float[256];
        var stereo = new float[512];
        foreach (int hz in new[] { 375, 6000, 12000 })
        {
            for (int i = 0; i < samples.Length; i++)
                samples[i] = .25f * MathF.Sin(2 * MathF.PI * hz * i / 48000);
            using var cue = new AudioSound(mixer, device.CreateBuffer(samples, 1, 48000)) { Looping = true };
            (double left, double right) Measure(float x, float z)
            {
                cue.SetSonar(x, z, MathF.Sqrt(x*x + z*z), 1);
                if (!cue.IsPlaying) cue.Play();
                for (int i = 0; i < 16; ++i) device.Render(stereo);
                double l = 0, r = 0;
                for (int i = 0; i < stereo.Length; i += 2)
                {
                    l += stereo[i] * stereo[i];
                    r += stereo[i+1] * stereo[i+1];
                }
                return (Math.Sqrt(l), Math.Sqrt(r));
            }
            var front = Measure(0, 1);
            var far = Measure(0, 30);
            var back = Measure(0, -1);
            var east = Measure(3, 0);
            var west = Measure(-3, 0);
            var half = Measure(.75f, 0);
            Check(front.left > 0 && Math.Abs(front.left - far.left) < .001, "No duplicate attenuation");
            double rear = 20 * Math.Log10(front.left / back.left);
            double side = 20 * Math.Log10(east.right / east.left);
            Check(Math.Abs(rear - (hz == 375 ? 0 : 10)) < 1, $"Rear shelf at {hz}: {rear}");
            // Both renderers interpolate between samples 31 and 32 at 48 kHz.
            // Account for the frequency response of that fractional delay.
            double delayLoss = -10 * Math.Log10(.32*.32 + .68*.68 + 2*.32*.68*Math.Cos(2*Math.PI*hz/48000));
            Check(Math.Abs(side - delayLoss - (hz == 375 ? 12 : 20)) < .5, $"Head shadow at {hz}: {side}");
            Check(Math.Abs(west.left - east.right) < .001, "Moving source crosses the listener");
            if (hz == 375) Check(Math.Abs(20 * Math.Log10(half.right / half.left) - 6) < .3, "Linear close pan");
        }
        Array.Clear(samples);
        samples[64] = .25f;
        using var pulse = new AudioSound(mixer, device.CreateBuffer(samples, 1, 48000)) { Looping = true };
        pulse.SetSonar(2, 0, 2, 1);
        pulse.Play();
        for (int i = 0; i < 16; ++i) device.Render(stereo);
        int Peak(int channel)
        {
            int peak = 0;
            for (int i = 1; i < 256; i++)
                if (Math.Abs(stereo[2*i+channel]) > Math.Abs(stereo[2*peak+channel])) peak = i;
            return peak;
        }
        Check(Math.Abs(Peak(0) - Peak(1) - 32) <= 1, "Far ear delay is 0.66 ms");
    }

    static void CheckWallTones(string directory)
    {
        var device = Loadstar.Audio.AudioDevice.OpenNull(48000, 256);
        using var mixer = new LoadstarMixer(device);
        foreach (var (name, pan) in new[] { ("north", 0), ("south", 0), ("east", 1), ("west", -1) })
        {
            var path = Path.Combine(directory, "walltones", name + ".wav");
            var pcm = Loadstar.Audio.WavFile.Load(path);
            if (pcm.Channels == 2)
                for (int i = 0; i < pcm.Samples.Length; i += 2)
                    Check(pcm.Samples[i] == pcm.Samples[i+1], "Wall tone must downmix losslessly");
            using var cue = mixer.Load(path);
            cue.SetMix(pan, 1, .5f);
            cue.Looping = true;
            cue.Play();
            var output = new float[512];
            double left = 0, right = 0;
            for (int block = 0; block < 100; block++)
            {
                device.Render(output);
                if (block < 16) continue;
                for (int i = 0; i < output.Length; i += 2)
                {
                    left += output[i] * output[i];
                    right += output[i+1] * output[i+1];
                }
            }
            Check(left + right > .001 && Math.Abs((right-left)/(left+right) - pan) < .001, name + " wall placement");
        }
    }

    static void CheckLoopRelease(string directory)
    {
        var device = Loadstar.Audio.AudioDevice.OpenNull(48000, 256);
        using var audio = new AudioManager(new LoadstarMixer(device));
        Check(audio.Load(AudioSounds.All, directory, out var error), error);
        var output = new float[512];
        void Render(int blocks)
        {
            for (int i = 0; i < blocks; i++) device.Render(output);
            audio.Tick();
        }
        foreach (var id in AudioSounds.WallTones)
            audio.Play(id, new PlaybackOptions { Loop = true });
        Render(700);
        Check(AudioSounds.WallTones.All(audio.IsPlaying) && output.Any(x => x != 0), "Wall tones loop before release");
        audio.StopTag("walltones");
        Check(!AudioSounds.WallTones.Any(audio.IsPlaying), "Release stops all wall tones immediately");
        Render(2); // Loadstar ramps down over the first mixer block to avoid clicks.
        Check(output.All(x => x == 0), "Wall tones are silent after the stop ramp");
        audio.Play("WallNorth", new PlaybackOptions { Loop = true });
        Render(10);
        Check(audio.IsPlaying("WallNorth") && output.Any(x => x != 0), "Movement restarts wall tones");
    }

    static void CheckHistory(string directory)
    {
        using var audio = new AudioManager(new LoadstarMixer(Loadstar.Audio.AudioDevice.OpenNull(48000, 256)));
        Check(audio.Load(AudioSounds.All, directory, out var error), error);
        audio.Listener = () => new Vector3(0, 0, 0);
        var recent = audio.History.Recent;
        var loop = new PlaybackOptions { Loop = true };
        audio.MasterVolume = 0;
        audio.Play("ObjectEnter");
        audio.MasterVolume = 1;
        audio.SetVolume("WallEast", 0);
        audio.Play("WallEast", loop);
        audio.PlayVoiceAt("preview", "LootFish", new Vector3(0, 0, 0), 1, new PlaybackOptions { Preview = true });
        audio.Tick();
        Check(recent.Count == 0, "Muted cues, silent wall loops and previews stay out of history");
        audio.SetVolume("WallEast", .001f);
        audio.Tick();
        audio.MasterVolume = .01f;
        audio.SetVolume("WallEast", .5f);
        audio.Tick();
        Check(recent.Count == 0, "Near-silent distance fades and low master gain stay out of history");
        audio.MasterVolume = 1;
        audio.Tick();
        audio.Play("ChatParty");
        audio.SetVolume("WallEast", .015f);
        audio.Tick();
        audio.SetVolume("WallEast", .04f);
        audio.Tick();
        Check(recent.SequenceEqual(new[] { "ChatParty", "WallEast" }), "Small changes near the threshold do not retrigger a tone");
        audio.Play("WallSouth", loop);
        audio.Tick();
        Check(recent.SequenceEqual(new[] { "WallSouth", "ChatParty", "WallEast" }), "Wall directions are independent");
        audio.StopTag("walltones");
        audio.Tick();
        audio.Play("WallEast", loop);
        audio.Tick();
        Check(recent.SequenceEqual(new[] { "WallEast", "WallSouth", "ChatParty" }), "Returning directions move to the front");
        audio.SetVolume("HazardNorth", .001f);
        audio.Play("HazardNorth", loop);
        audio.Play("HazardWest", loop);
        audio.Play("HazardBedRight", loop);
        audio.Tick();
        audio.PlayAt("HazardZone", new Vector3(0, 0, 0));
        audio.PlayVoiceAt("sonar", "LootFish", new Vector3(0, 0, 0), 1, new PlaybackOptions { Sonar = SonarMix.Background });
        Check(recent.SequenceEqual(new[] { "LootFish", "HazardZone", "HazardBedLeft", "HazardWest", "WallEast", "WallSouth", "ChatParty" }),
            "History distinguishes hazard tones and groups the stereo bed");
        foreach (var id in AudioSounds.All.Select(s => s.Id).Where(id => id.StartsWith("Loot"))) audio.Play(id);
        audio.Play("LootFish");
        Check(recent.Count == 10 && recent.Distinct().Count() == 10 && recent[0] == "LootFish"
            && !recent.Contains("LootVault"), "Ten unique sounds with repeats moved to the front");
    }

    static void Main(string[] args)
    {
        CheckLoadstarPan();
        CheckSonar();
        var directory = Path.Combine(AppContext.BaseDirectory, "audio");
        CheckHazardLoops(directory);
        CheckWallTones(directory);
        CheckLoopRelease(directory);
        CheckHistory(directory);
        using (var manager = new AudioManager())
        {
            manager.MasterVolume = 0;
            Check(manager.Load(AudioSounds.All, directory, out var error), error);
            Check(manager.LoadstarCueCount == AudioSounds.All.Length, "Loadstar owns the whole catalog");
            Check(manager.Definitions.Count == AudioSounds.All.Length, "All definitions loaded");
            if (Array.IndexOf(args, "--audible") >= 0)
            {
                manager.MasterVolume = 1;
                Check(manager.Play("NavigationWrap", new PlaybackOptions { Loop = true }), "Unmuted device playback starts");
                Check(SpinWait.SpinUntil(() => manager.IsPlaying("NavigationWrap"), 1000), "Unmuted device playback remains active");
                manager.Stop("NavigationWrap");
                manager.MasterVolume = 0;
            }
            var loop = new PlaybackOptions { Loop = true };
            Check(manager.Play("NavigationWrap"), "Loadstar one-shot starts");
            Check(SpinWait.SpinUntil(() => !manager.IsPlaying("NavigationWrap"), 5000), "Loadstar completion drains");
            Check(manager.Play("NavigationWrap") && manager.Play("NavigationWrap", loop), "Rapid retrigger into loop");
            Check(manager.Play("ChatLocal"), "Independent one-shot starts");
            Check(SpinWait.SpinUntil(() => !manager.IsPlaying("ChatLocal"), 5000), "Second one-shot drains");
            Check(manager.IsPlaying("NavigationWrap"), "Other completions preserve the replacement loop");
            manager.Stop("NavigationWrap");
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
            var cursor = new Vector3(-6, 0, 3);
            var cursorMix = new PlaybackOptions { Loop = true, Sonar = SonarMix.FocusOrTracking, Combat = true };
            Check(manager.PlayAt("CursorStep", cursor, cursorMix), "Cursor step plays at position");
            Check(manager.PlayAt("CursorBlight", cursor, cursorMix), "Blight step plays at position");
            var blight = ManagedSound(manager, "CursorBlight");
            float stackPitch = MathF.Pow(2, 2f / 6);
            cursorMix.Pitch = stackPitch;
            manager.QueueAt("CursorHazard", cursor, 0, cursorMix);
            var step = ManagedSound(manager, "CursorStep");
            var hazard = ManagedSound(manager, "CursorHazard");
            foreach (float z in new[] { 0f, 3f, 9f })
            {
                listener = new Vector3(0, 0, z);
                manager.Tick();
                Near(step.Pan, -6 / MathF.Sqrt(36 + (3 - z) * (3 - z)));
                Near(blight.Pan, step.Pan);
                Near(hazard.Pan, step.Pan);
                Near(step.Pitch, 1);
                Near(hazard.Pitch, stackPitch);
            }
            listener = new Vector3(0, 0, 0);
            manager.StopTag("cursor");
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
            manager.Play("ObjectEnter", loop);
            var stale = ManagedSound(manager, "ObjectEnter");
            manager.Dispose();
            manager.Dispose();
            Check(!stale.IsPlaying, "Shutdown invalidates playing sounds");
            Throws<ObjectDisposedException>(() => stale.Play());
            Throws<ObjectDisposedException>(() => manager.Tick());
        }
        Console.WriteLine("Audio checks passed: catalog assets, playback, spatialization, queues, tags, listener loss, partial load failure and shutdown.");
    }
}
