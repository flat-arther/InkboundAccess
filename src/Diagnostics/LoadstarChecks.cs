#if DEBUG
using System;
using System.IO;
using System.Linq;
using Loadstar;
using Loadstar.Audio;
using Loadstar.Speech;

namespace InkboundAccess.Diagnostics
{
    // Explicit /eval only. Never open a playback endpoint or send text to a reader.
    public static class LoadstarChecks
    {
        public static string Run()
        {
            Library.CheckAbi();
            using (var world = Context.Create())
            {
                world.SyncEntities(new[] {
                    new EntityDesc(1, 1, Bounds.Point(new Vec3(8, 0, 0))),
                    new EntityDesc(2, 2, Bounds.Point(new Vec3(1, 0, 0)))
                });
                world.SetPlayer(default);
                var scan = world.CreateTracker();
                world.SetTrackerOrder(scan, TrackerOrder.Distance);
                if (world.TrackerAct(scan, TrackerAction.Next).EntityId != 2)
                    throw new InvalidOperationException("Tracker order");
                world.RemoveEntity(2);
                if (world.TrackerAct(scan, TrackerAction.Next).EntityId != 1)
                    throw new InvalidOperationException("Tracker removal");
            }
            var files = Directory.GetFiles(System.IO.Path.Combine(Plugin.PluginDir, "assets", "audio"), "*.wav", SearchOption.AllDirectories);
            using (var device = AudioDevice.OpenNull(48000, 256))
            {
                foreach (var file in files)
                {
                    var pcm = WavFile.Load(file);
                    device.FreeBuffer(device.CreateBuffer(pcm.Samples, pcm.Channels, pcm.SampleRate));
                }
                var space = device.CreateSpace(SpaceMode.Planar);
                device.SetListener(space, default, new Vec3(0, 0, -1), new Vec3(0, 1, 0));
                device.Fire(space, SourceDesc.Buffer_(1, device.Tone(440, 200), Bounds.Point(new Vec3(3, 0, 0))));
                var samples = new float[512];
                double left = 0, right = 0;
                for (int i = 0; i < 10; i++)
                {
                    device.Render(samples);
                    for (int j = 0; j < samples.Length; j += 2)
                    {
                        left += samples[j] * samples[j];
                        right += samples[j + 1] * samples[j + 1];
                    }
                }
                if (!(right > 2 * left)) throw new InvalidOperationException("Stereo direction");
            }
            return $"ABI {Library.AbiVersion}, tracking, stereo, {files.Length} WAVs";
        }

        public static string Speech()
        {
            using (var speech = SpeechContext.Open(System.IO.Path.Combine(Plugin.PluginDir, "prism.dll")))
            {
                if (!System.Threading.SpinWait.SpinUntil(() => speech.Generation != 0, 2000))
                    throw new TimeoutException("Voice enumeration");
                var voices = speech.GetTree().SelectMany(c => c.Voices).Where(v => v.Available).ToList();
                var braille = voices.Count(v => v.Has(SpeechFeature.Braille));
                var voice = voices.First(v => v.Has(SpeechFeature.Render));
                var status = speech.Render(Profile.For(voice.Id), "Café", false, out var job);
                if (status != Status.Ok) throw new InvalidOperationException(status.ToString());
                if (!System.Threading.SpinWait.SpinUntil(() => speech.RenderPoll(job) != RenderJobState.Pending, 2000))
                    throw new TimeoutException("Speech render");
                var samples = speech.RenderTake(job, out var channels, out var rate);
                if (samples == null || !samples.Any(s => s != 0)) throw new InvalidOperationException("Silent render");
                return $"{voices.Count} voices, {braille} braille capable, {samples.Length} samples at {rate} Hz";
            }
        }
    }
}
#endif
