using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using InkboundAccess.Diagnostics;
using UnityEngine;
using static InkboundAccess.Diagnostics.DevContext;

// Inclusive event timings. Fixed storage is allocated before recording starts.
// First invocation installs/starts; second invocation stops, removes patches and reports.
public static class InkboundQuery
{
    public static object Run()
    {
        var prior = AppDomain.CurrentDomain.GetAssemblies().Where(a => a != typeof(InkboundQuery).Assembly)
            .Select(a => a.GetType("MovementWorkMetrics")).FirstOrDefault(t => t != null);
        if (prior != null) return prior.GetMethod("Snapshot").Invoke(null, null);
        MovementWorkMetrics.Install();
        return "Recording movement work for up to 120 seconds.";
    }
}
public static class MovementWorkMetrics
{
    public struct Stamp { public long Time; public int Gc; }
    private sealed class Stat { internal string Name; internal int Count; internal double Total, Max; }
    private struct Call { internal int Frame, Gc; internal Stat Stat; internal double Start, Ms; }
    private static readonly Dictionary<MethodBase, Stat> Methods = new Dictionary<MethodBase, Stat>();
    private static readonly Dictionary<string, Stat> Callbacks = new Dictionary<string, Stat>();
    private static readonly Call[] Calls = new Call[16384];
    private static readonly List<string> Missing = new List<string>();
    private static int Count;
    private static int GameThread;
    private static long Began, EndAt;
    private static object Harmony;
    private static MethodInfo Method(string name) => typeof(MovementWorkMetrics).GetMethod(name, BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic);
    public static void Install()
    {
        GameThread = System.Threading.Thread.CurrentThread.ManagedThreadId;
        EndAt = 0;
        if (Harmony != null) Harmony.GetType().GetMethod("UnpatchSelf").Invoke(Harmony, null);
        Methods.Clear(); Callbacks.Clear(); Missing.Clear();
        var ht = AppDomain.CurrentDomain.GetAssemblies().Single(a => a.GetName().Name == "0Harmony").GetType("HarmonyLib.Harmony");
        Harmony = Activator.CreateInstance(ht, "InkboundAccess.Diagnostics.MovementWorkMetrics");
        var hm = ht.Assembly.GetType("HarmonyLib.HarmonyMethod");
        var patch = ht.GetMethods().Single(m => m.Name == "Patch" && m.GetParameters().Length == 5);
        Action<MethodInfo,string> add = (method, after) => patch.Invoke(Harmony, new object[] { method,
            Activator.CreateInstance(hm, Method("Before")), Activator.CreateInstance(hm, Method(after)), null, null });
        const BindingFlags flags = BindingFlags.Static|BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        var mod = typeof(DevContext).Assembly;
        foreach (string entry in new[] {
            "InkboundAccess.Buffers.ReviewBuffers:Tick", "InkboundAccess.Buffers.BufferCollection:AutoSelect,Read",
            "InkboundAccess.Buffers.GameBufferSources:NavigationSubject,ObjectLines",
            "InkboundAccess.Buffers.HazardBuffers:Find,Lines,ObjectLines",
            "InkboundAccess.Exploration.NavigationCursor:Hit,Objects,FollowPlayer,UpdateInteractionTarget",
            "InkboundAccess.Exploration.WorldModel:Collect", "InkboundAccess.Exploration.InteractionTarget:Resolve",
            "InkboundAccess.Exploration.HazardAudioSystem:PulseNearest,UpdateBed,NeedsCommitWarning",
            "InkboundAccess.Exploration.HazardField:TryClosestClear", "InkboundAccess.Combat.CharacterZones:Tick",
            "InkboundAccess.Combat.CursorZones:Collect,DamageAtCursor,EstimateDamage",
            "InkboundAccess.Combat.BindingPreview:Tick", "InkboundAccess.Screens.EquipmentHud:Refresh",
            "ShinyShoe.CombatPreviewSystem:Update,UpdateSimulation,UpdateAdvanceTurnPhaseSimulation",
            "ShinyShoe.Ares.WorldClient:GetPredictedWorldStateCopy", "ShinyShoe.Ares.WorldState:CopyTo" })
        {
            var parts = entry.Split(':');
            var type = mod.GetType(parts[0]) ?? typeof(ShinyShoe.ScreenSystem).Assembly.GetType(parts[0]);
            foreach (string name in parts[1].Split(','))
            {
                var matches = type?.GetMethods(flags).Where(m => m.DeclaringType == type && m.Name == name && !m.ContainsGenericParameters).ToArray();
                if (matches == null || matches.Length == 0) { Missing.Add(parts[0]+"."+name); continue; }
                foreach (var method in matches)
                {
                    Methods.Add(method, new Stat { Name = type.FullName + "." + method.Name });
                    add(method, "After");
                }
            }
        }
        foreach (string name in new[] {"debug-input","speech-detection","startup-announcement","mod-settings","scanner","navigation","walltones","hazard-audio","sonar","audio","input","screen-scene-cleanup","character-zones","binding-preview","incoming-threats","threat-warnings","draft-submit","equipment-hud","screen-lifecycle","startup-notice","tutorial","events-log","review-buffers","ui","debug"})
            Callbacks.Add(name, new Stat {Name="tick:"+name});
        add(mod.GetType("InkboundAccess.Ticker").GetMethod("Run", flags), "AfterCallback");
        Start();
    }
    public static object Start()
    {
        EndAt=0; Count=0;
        foreach(var stat in Methods.Values.Concat(Callbacks.Values)) { stat.Count=0; stat.Total=stat.Max=0; }
        Began=Stopwatch.GetTimestamp(); EndAt=Began+120*Stopwatch.Frequency;
        return "Recording 120 seconds.";
    }
    private static void Before(out Stamp __state)
    {
        long now=Stopwatch.GetTimestamp();
        __state = now<EndAt && System.Threading.Thread.CurrentThread.ManagedThreadId == GameThread
            ? new Stamp {Time=now,Gc=GC.CollectionCount(0)} : default;
    }
    private static void Record(Stat stat, Stamp stamp)
    {
        if(stamp.Time==0 || EndAt==0)return;
        double ms=(Stopwatch.GetTimestamp()-stamp.Time)*1000.0/Stopwatch.Frequency;
        stat.Count++;stat.Total+=ms;stat.Max=Math.Max(stat.Max,ms);
        if(ms>=.25 && Count<Calls.Length) Calls[Count++]=new Call {Frame=Time.frameCount, Stat=stat, Ms=ms,
            Start=(stamp.Time-Began)/(double)Stopwatch.Frequency, Gc=GC.CollectionCount(0)-stamp.Gc};
    }
    private static void After(MethodBase __originalMethod, Stamp __state)
    {
        if (__state.Time != 0 && Methods.TryGetValue(__originalMethod, out var stat)) Record(stat,__state);
    }
    private static void AfterCallback(string name, Stamp __state) { if(Callbacks.TryGetValue(name,out var stat))Record(stat,__state); }
    public static object Snapshot()
    {
        EndAt=0; Harmony.GetType().GetMethod("UnpatchSelf").Invoke(Harmony,null);
        var calls=Calls.Take(Count).ToArray();
        return Object("slowCallCount",Count,"capacity",Calls.Length,"missing",Missing.ToArray(),
            "methods",Methods.Values.Concat(Callbacks.Values).OrderByDescending(s=>s.Total).Select(s=>Object("method",s.Name,
                "calls",s.Count,"totalMs",s.Total,"meanMs",s.Count==0?0:s.Total/s.Count,"maxMs",s.Max)).ToArray(),
            "slowCalls",calls.OrderByDescending(c=>c.Ms).Take(180).Select(c=>Object("frame",c.Frame,"method",c.Stat.Name,
                "startSeconds",c.Start,"ms",c.Ms,"gc0",c.Gc)).ToArray());
    }
}
