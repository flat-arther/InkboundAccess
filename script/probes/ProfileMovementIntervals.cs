using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using FixedPointy;
using ShinyShoe;
using InkboundAccess.Diagnostics;
using InkboundAccess.Input;
using UnityEngine;
using UnityEngine.InputSystem;
using static InkboundAccess.Diagnostics.DevContext;

// A fixed ring on a separate component: no Harmony patches or per-frame collections.
// Run once to install/start, again to stop/report. Start and Snapshot are reusable by eval.
public static class InkboundQuery
{
    public static object Run()
    {
        var prior = AppDomain.CurrentDomain.GetAssemblies().Where(a => a != typeof(InkboundQuery).Assembly)
            .Select(a => a.GetType("MovementIntervals")).FirstOrDefault(t => t != null);
        if (prior != null) return prior.GetMethod("Snapshot").Invoke(null, null);
        var go = new GameObject("InkboundAccess.MovementIntervals");
        UnityEngine.Object.DontDestroyOnLoad(go);
        go.AddComponent<MovementIntervals>();
        return MovementIntervals.Start();
    }
}
public sealed class MovementIntervals : MonoBehaviour
{
    private struct Frame
    {
        internal int Number, Keys, Gc;
        internal long Cycles;
        internal double Ms, CpuMs, Seconds;
        internal float X, Z;
        internal bool Aiming;
    }
    private const int Capacity = 8192;
    private static readonly Frame[] Frames = new Frame[Capacity];
    private static int Count, LastGc, StartGc;
    private static long Last, Began, EndAt, LastCpu;
    private static ulong LastCycles;
    [DllImport("kernel32.dll")] private static extern bool QueryThreadCycleTime(IntPtr thread, out ulong cycles);
    private static bool Active;
    private static string Failure;
    [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentThread();
    [DllImport("kernel32.dll")] private static extern bool GetThreadTimes(IntPtr thread, out long created, out long exited, out long kernel, out long user);
    private static long Cpu()
    {
        long created, exited, kernel, user;
        return GetThreadTimes(GetCurrentThread(), out created, out exited, out kernel, out user) ? kernel + user : -1;
    }
    public static object Start()
    {
        Active = false; Count = 0; Last = 0; LastCpu = Cpu(); Failure = null;
        QueryThreadCycleTime(GetCurrentThread(), out LastCycles);
        StartGc = LastGc = GC.CollectionCount(0); Began = Stopwatch.GetTimestamp();
        EndAt = Began + 120 * Stopwatch.Frequency; Active = true;
        return "Recording up to 120 seconds without movement-method patches.";
    }
    private void Update()
    {
        if (!Active) return;
        try { Sample(); }
        catch (Exception e) { Active = false; Failure = e.ToString(); }
    }
    private static void Sample()
    {
        long now = Stopwatch.GetTimestamp();
        if (now >= EndAt || Count == Capacity) { Active = false; return; }
        long cpu = Cpu();
        ulong cycles; QueryThreadCycleTime(GetCurrentThread(), out cycles);
        int gc = GC.CollectionCount(0);
        int keys = (ModInput.IsPressed(Key.W) ? 1 : 0) | (ModInput.IsPressed(Key.S) ? 2 : 0)
            | (ModInput.IsPressed(Key.A) ? 4 : 0) | (ModInput.IsPressed(Key.D) ? 8 : 0);
        var app = App;
        if (app == null || app.GetGameFsmRo().GetGameState() != GameState.World)
        { Active = false; Failure = "World context unavailable"; return; }
        var world = app.GetWorldClientRo().GetPredictedWorldStateRo();
        var player = app.Network.LocalEntityHandleInWorld;
        if (!world.GetWorldBoardDBRo().GetHasEntity(player))
        { Active = false; Failure = "Player context unavailable"; return; }
        var position = world.GetWorldBoardDBRo().GetEntityPosition(player);
        Frames[Count++] = new Frame { Number = Time.frameCount, Keys = keys, Gc = gc - LastGc, Cycles = (long)(cycles - LastCycles),
            Ms = Last == 0 ? 0 : (now - Last) * 1000.0 / Stopwatch.Frequency,
            CpuMs = LastCpu < 0 || cpu < 0 ? -1 : (cpu - LastCpu) / 10000.0,
            Seconds = (now - Began) / (double)Stopwatch.Frequency,
            X = position.X.ToFloat(), Z = position.Y.ToFloat(), Aiming = app.Targeting.IsTargeting };
        Last = now; LastGc = gc; LastCpu = cpu; LastCycles = cycles;
    }
    private static object Row(Frame f) => Object("frame", f.Number, "seconds", f.Seconds, "intervalMs", f.Ms,
        "threadCpuMs", f.CpuMs, "threadCycles", f.Cycles, "keys", f.Keys, "gc0", f.Gc, "x", f.X, "z", f.Z, "aiming", f.Aiming);
    public static object Snapshot()
    {
        Active = false;
        var frames = Frames.Take(Count).ToArray();
        var intervals = frames.Skip(1).Select(f => f.Ms).OrderBy(x => x).ToArray();
        Func<double,double> p = q => intervals.Length == 0 ? 0 : intervals[(int)((intervals.Length - 1) * q)];
        var spikes = Enumerable.Range(1, Math.Max(0, Count - 1)).Where(i => frames[i].Ms >= 24).ToArray();
        var cycleValues = frames.Skip(1).Select(f => f.Cycles).OrderBy(x => x).ToArray();
        return Object("failure",Failure,"firstFrame",Count==0?0:frames[0].Number,"lastFrame",Count==0?0:frames[Count-1].Number,
            "medianThreadCycles",cycleValues.Length==0?0:cycleValues[cycleValues.Length/2],"frames", Count, "durationSeconds", Count == 0 ? 0 : frames[Count - 1].Seconds,
            "gc0", LastGc - StartGc, "frameIntervalMs", Object("mean", intervals.Length == 0 ? 0 : intervals.Average(),
            "p95", p(.95), "p99", p(.99), "max", p(1)),
            "heldMovementFrames", frames.Count(f => f.Keys != 0),
            "slowest", frames.Skip(1).OrderByDescending(f => f.Ms).Take(16).Select(Row).ToArray(),
            "spikeWindows", spikes.Take(40).Select(i => frames.Skip(Math.Max(0, i-2)).Take(5).Select(Row).ToArray()).ToArray(),
            "movementStarts", Enumerable.Range(1, Math.Max(0, Count - 1)).Where(i => frames[i].Keys != 0 && frames[i-1].Keys == 0)
                .Select(i => frames.Skip(Math.Max(0,i-1)).Take(5).Select(Row).ToArray()).ToArray());
    }
}
