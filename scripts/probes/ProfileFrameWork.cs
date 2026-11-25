using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using InkboundAccess.Diagnostics;

// First invocation instruments the running mod and records 20 seconds. Invoke again
// for results. Restart a capture through FrameWorkMetrics.Start(), or remove patches
// through FrameWorkMetrics.Remove() in an eval query. No desktop input or focus changes.
public static class InkboundQuery
{
    public static object Run()
    {
        var previous = AppDomain.CurrentDomain.GetAssemblies()
            .Where(a => a != typeof(InkboundQuery).Assembly)
            .Select(a => a.GetType("FrameWorkMetrics")).FirstOrDefault(t => t != null);
        if (previous != null) return previous.GetMethod("Snapshot").Invoke(null, null);
        FrameWorkMetrics.Install();
        return "Recording mod frame work for 20 seconds; run this probe again for results.";
    }
}

public static class FrameWorkMetrics
{
    private const int Capacity = 8192;
    private const string Owner = "InkboundAccess.Diagnostics.FrameWorkMetrics";
    private sealed class Sample
    {
        internal readonly double[] Ms = new double[Capacity];
        internal int Count;
        internal long Bytes;
    }
    private struct Frame
    {
        internal int Number, Collections;
        internal double Interval, ModMs, LargestMs;
        internal string Largest;
        internal long Bytes;
    }
    public struct Stamp { public long Time, Bytes; }
    private static readonly Dictionary<string, Sample> Samples = new Dictionary<string, Sample>();
    private static readonly Frame[] Frames = new Frame[Capacity];
    private static Func<long> Allocated;
    private static object Harmony;
    private static int Count, StartGc, LastGc;
    private static long EndAt, LastFrame, FrameBytes;
    private static Frame Current;
    private static bool Active, InFrame;
    private static MethodInfo Method(Type type, string name) => type.GetMethod(name,
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance);

    public static void Install()
    {
        var allocationMethod = typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread");
        if (allocationMethod != null) Allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>), allocationMethod);
        if (Allocated != null)
        {
            long before = Allocated();
            var test = new byte[4096];
            long after = Allocated();
            GC.KeepAlive(test);
            // This game's Mono exports a stub which returns zero. Do not report
            // that as evidence that the callbacks allocate nothing.
            if (after <= before) Allocated = null;
        }
        var harmonyType = AppDomain.CurrentDomain.GetAssemblies().Single(a => a.GetName().Name == "0Harmony").GetType("HarmonyLib.Harmony");
        Harmony = Activator.CreateInstance(harmonyType, Owner);
        var assembly = typeof(DevContext).Assembly;
        var ticker = assembly.GetType("InkboundAccess.Ticker");
        Patch(Method(ticker, "Run"), "Before", "After");
        Patch(Method(ticker, "Update"), "BeginFrame", null);
        Patch(Method(ticker, "LateUpdate"), null, "EndFrame");
        Start();
    }

    private static void Patch(MethodInfo target, string before, string after)
    {
        var type = Harmony.GetType();
        var descriptor = type.Assembly.GetType("HarmonyLib.HarmonyMethod");
        var patch = type.GetMethods().Single(m => m.Name == "Patch" && m.GetParameters().Length == 5);
        patch.Invoke(Harmony, new object[] { target,
            before == null ? null : Activator.CreateInstance(descriptor, Method(typeof(FrameWorkMetrics), before)),
            after == null ? null : Activator.CreateInstance(descriptor, Method(typeof(FrameWorkMetrics), after)), null, null });
    }

    public static object Start()
    {
        Active = false;
        Samples.Clear(); Count = 0; LastFrame = 0; InFrame = false;
        StartGc = LastGc = GC.CollectionCount(0);
        EndAt = Stopwatch.GetTimestamp() + 20 * Stopwatch.Frequency;
        Active = true;
        return "Recording 20 seconds.";
    }
    public static object Remove() { Active = false; Harmony.GetType().GetMethod("UnpatchSelf").Invoke(Harmony, null); return "Frame timing patches removed."; }
    private static long Bytes() => Allocated == null ? 0 : Allocated();
    private static void BeginFrame()
    {
        if (!Active) return;
        long now = Stopwatch.GetTimestamp();
        if (now >= EndAt || Count == Capacity) { Active = false; return; }
        Current = new Frame { Number = UnityEngine.Time.frameCount,
            Interval = LastFrame == 0 ? 0 : (now - LastFrame) * 1000.0 / Stopwatch.Frequency };
        LastFrame = now; FrameBytes = Bytes(); InFrame = true;
    }
    private static void EndFrame()
    {
        if (!Active || !InFrame) return;
        int gc = GC.CollectionCount(0);
        Current.Collections = gc - LastGc; LastGc = gc;
        Current.Bytes = Bytes() - FrameBytes;
        Frames[Count++] = Current;
        InFrame = false;
    }
    private static void Before(out Stamp __state)
    {
        __state = Active && InFrame ? new Stamp { Time = Stopwatch.GetTimestamp(), Bytes = Bytes() } : default;
    }
    private static void After(string name, Stamp __state)
    {
        if (!Active || __state.Time == 0) return;
        long bytes = Bytes() - __state.Bytes;
        double ms = (Stopwatch.GetTimestamp() - __state.Time) * 1000.0 / Stopwatch.Frequency;
        if (!Samples.TryGetValue(name, out var sample)) Samples.Add(name, sample = new Sample());
        if (sample.Count < Capacity) sample.Ms[sample.Count++] = ms;
        sample.Bytes += bytes;
        Current.ModMs += ms;
        if (ms > Current.LargestMs) { Current.LargestMs = ms; Current.Largest = name; }
    }
    private static double Percentile(double[] values, double p) => values.Length == 0 ? 0 :
        Math.Round(values[(int)((values.Length - 1) * p)], 3);
    private static object Distribution(IEnumerable<double> source)
    {
        var values = source.OrderBy(x => x).ToArray();
        return DevContext.Object("mean", values.Length == 0 ? 0 : Math.Round(values.Average(), 3),
            "p50", Percentile(values, .5), "p95", Percentile(values, .95), "p99", Percentile(values, .99),
            "max", Percentile(values, 1));
    }
    public static object Snapshot()
    {
        // Pause before allocating/serializing the report. Captures stay bounded even
        // when the caller never comes back; restarting explicitly begins a new window.
        Active = false;
        var frames = Frames.Take(Count).ToArray();
        return DevContext.Object("frames", Count, "allocationCounterAvailable", Allocated != null,
            "gc0", LastGc - StartGc, "frameIntervalMs", Distribution(frames.Skip(1).Select(f => f.Interval)),
            "modWorkMs", Distribution(frames.Select(f => f.ModMs)),
            "meanUpdateToLateUpdateBytes", Allocated == null || Count == 0 ? (object)null : frames.Average(f => f.Bytes),
            "callbacks", Samples.OrderByDescending(p => p.Value.Ms.Take(p.Value.Count).Sum())
                .Select(p => DevContext.Object("name", p.Key, "calls", p.Value.Count,
                    "timingMs", Distribution(p.Value.Ms.Take(p.Value.Count)),
                    "meanBytes", Allocated == null || p.Value.Count == 0 ? (object)null : p.Value.Bytes / p.Value.Count)).ToArray(),
            "slowestFrameIntervals", Enumerable.Range(1, Math.Max(0, frames.Length - 1))
                .OrderByDescending(i => frames[i].Interval).Take(12).Select(i =>
                    DevContext.Object("frame", frames[i].Number, "intervalMs", frames[i].Interval,
                        "previousModMs", frames[i - 1].ModMs, "previousLargest", frames[i - 1].Largest,
                        "previousLargestMs", frames[i - 1].LargestMs,
                        "previousGc0", frames[i - 1].Collections, "gc0", frames[i].Collections)).ToArray(),
            "slowestModFrames", frames.OrderByDescending(f => f.ModMs).Take(12).Select(f =>
                DevContext.Object("frame", f.Number, "intervalMs", f.Interval, "modMs", f.ModMs,
                    "largest", f.Largest, "largestMs", f.LargestMs, "bytes", Allocated == null ? (object)null : f.Bytes,
                    "gc0", f.Collections)).ToArray());
    }
}
