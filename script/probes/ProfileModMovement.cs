using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;

using InkboundAccess.Diagnostics;
using UnityEngine;
using static InkboundAccess.Diagnostics.DevContext;

// Mod-only callback attribution and one-feature bypasses. No native logic is bypassed.
public static class InkboundQuery
{
    public static object Run()
    {
        var prior = AppDomain.CurrentDomain.GetAssemblies().Where(a => a != typeof(InkboundQuery).Assembly)
            .Select(a => a.GetType("ModMovementMetrics")).FirstOrDefault(t => t != null);
        if (prior != null) return prior.GetMethod("Snapshot").Invoke(null, null);
        ModMovementMetrics.Install();
        return "Mod movement counters installed. Warm the route, then Start(mode).";
    }
}
public static class ModMovementMetrics
{
    public struct RootStamp { public int Previous; public long Time; }
    public struct WorkStamp { public int Root; public long Time; }
    private sealed class Stat { internal int Count; internal double Total, Max; }
    private struct Scan { internal int Frame, Root; }
    private static readonly string[] Roots = {"debug-input","speech-detection","startup-announcement","mod-settings","scanner","navigation","walltones","hazard-audio","sonar","audio","input","screen-scene-cleanup","character-zones","binding-preview","incoming-threats","threat-warnings","draft-submit","equipment-hud","screen-lifecycle","startup-notice","tutorial","events-log","review-buffers","ui","debug"};
    private static readonly string[] Names = {"callback","world-collections","object-builds","description-formats","world-copies","navigation-subject","hazard-descriptions","automatic-selection","new-worlds"};
    private static readonly Dictionary<string,int> RootIds = new Dictionary<string,int>();
    private static readonly Dictionary<MethodBase,int> MethodIds = new Dictionary<MethodBase,int>();
    private static readonly Stat[,] Stats = new Stat[Roots.Length,Names.Length];
    private static readonly Scan[] Scans = new Scan[8192];
    private static readonly List<string> Missing = new List<string>();
    private static object Harmony;
    private static Type HarmonyMethod;
    private static MethodInfo PatchMethod;
    private static bool Active;
    private static int Current=-1, GameThread, ScanCount, FirstFrame, StartGc;
    private static string Mode, Skip;
    private static long Began, EndAt;
    public static void Install()
    {
        const BindingFlags flags=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.Instance;
        GameThread=System.Threading.Thread.CurrentThread.ManagedThreadId;
        var harmonyType=AppDomain.CurrentDomain.GetAssemblies().Single(a=>a.GetName().Name=="0Harmony").GetType("HarmonyLib.Harmony");
        Harmony=Activator.CreateInstance(harmonyType,"InkboundAccess.Diagnostics.ModMovementMetrics");
        HarmonyMethod=harmonyType.Assembly.GetType("HarmonyLib.HarmonyMethod");
        PatchMethod=harmonyType.GetMethods().Single(m=>m.Name=="Patch"&&m.GetParameters().Length==5);
        for(int r=0;r<Roots.Length;r++){RootIds.Add(Roots[r],r);for(int m=0;m<Names.Length;m++)Stats[r,m]=new Stat();}
        var mod=typeof(DevContext).Assembly;
        Apply(mod.GetType("InkboundAccess.Ticker").GetMethod("Run",flags),"BeforeRoot","AfterRoot");
        string[] entries={"InkboundAccess.Exploration.WorldModel:Collect","InkboundAccess.Exploration.WorldModel:Build",
            "InkboundAccess.Screens.GameText:Format","ShinyShoe.Ares.WorldState:CopyTo",
            "InkboundAccess.Buffers.GameBufferSources:NavigationSubject","InkboundAccess.Buffers.HazardBuffers:ObjectLines",
            "InkboundAccess.Buffers.BufferCollection:AutoSelect"};
        for(int i=0;i<entries.Length;i++){
            var parts=entries[i].Split(':');var t=mod.GetType(parts[0])??typeof(ShinyShoe.ScreenSystem).Assembly.GetType(parts[0]);
            var matches=t.GetMethods(flags).Where(m=>m.DeclaringType==t&&m.Name==parts[1]&&!m.ContainsGenericParameters).ToArray();
            if(matches.Length==0)Missing.Add(entries[i]);
            foreach(var method in matches)Patch(method,i+1);
        }
        var ctor=typeof(ShinyShoe.Ares.WorldState).GetConstructor(Type.EmptyTypes);
        if(ctor!=null)Patch(ctor,8);else Missing.Add("WorldState constructor");
    }
    private static void Patch(MethodBase method,int id)
    {
        MethodIds.Add(method,id);
        Apply(method,"BeforeWork","AfterWork");
    }
    private static void Apply(MethodBase method,string before,string after) {
        const BindingFlags f=BindingFlags.Static|BindingFlags.NonPublic;
        PatchMethod.Invoke(Harmony,new object[]{method,Activator.CreateInstance(HarmonyMethod,typeof(ModMovementMetrics).GetMethod(before,f)),Activator.CreateInstance(HarmonyMethod,typeof(ModMovementMetrics).GetMethod(after,f)),null,null});
    }
    public static object Start(string mode)
    {
        var mute=typeof(DevContext).Assembly.GetType("InkboundAccess.Diagnostics.DebugTestMute");
        if(!(bool)mute.GetField("Muted",BindingFlags.Static|BindingFlags.NonPublic).GetValue(null))throw new Exception("Requires a muted development session.");
        Active=false; Current=-1; ScanCount=0;Mode=mode;
        Skip=mode=="buffers"?"review-buffers":mode=="sonar"?"sonar":mode=="hazards"?"hazard-audio":null;
        for(int r=0;r<Roots.Length;r++)for(int m=0;m<Names.Length;m++){Stats[r,m].Count=0;Stats[r,m].Total=Stats[r,m].Max=0;}
        FirstFrame=Time.frameCount;StartGc=GC.CollectionCount(0);Began=Stopwatch.GetTimestamp();EndAt=Began+120*Stopwatch.Frequency;Active=true;
        return Object("mode",Mode,"bypassedCallback",Skip);
    }
    private static bool BeforeRoot(string name,out RootStamp __state)
    {
        __state=new RootStamp{Previous=Current};
        if(!Active||System.Threading.Thread.CurrentThread.ManagedThreadId!=GameThread)return true;
        if(Stopwatch.GetTimestamp()>=EndAt){Active=false;Skip=null;return true;}
        if(name==Skip)return false;
        int root;Current=RootIds.TryGetValue(name,out root)?root:-1;
        __state.Time=Stopwatch.GetTimestamp();return true;
    }
    private static void AfterRoot(RootStamp __state)
    {
        if(Active&&__state.Time!=0&&Current>=0)Record(Current,0,__state.Time);
        Current=__state.Previous;
    }
    private static void BeforeWork(out WorkStamp __state)
    {
        __state=Active&&Current>=0&&System.Threading.Thread.CurrentThread.ManagedThreadId==GameThread
            ?new WorkStamp{Root=Current,Time=Stopwatch.GetTimestamp()}:default;
    }
    private static void AfterWork(MethodBase __originalMethod,WorkStamp __state)
    {
        if(!Active||__state.Time==0)return;
        int id=MethodIds[__originalMethod];Record(__state.Root,id,__state.Time);
        if(id==1&&ScanCount<Scans.Length)Scans[ScanCount++]=new Scan{Frame=Time.frameCount,Root=__state.Root};
    }
    private static void Record(int root,int id,long start)
    {
        var s=Stats[root,id];double ms=(Stopwatch.GetTimestamp()-start)*1000.0/Stopwatch.Frequency;
        s.Count++;s.Total+=ms;s.Max=Math.Max(s.Max,ms);
    }
    public static object Snapshot()
    {
        Active=false;Skip=null;
        var scans=Scans.Take(ScanCount).ToArray();
        return Object("mode",Mode,"seconds",(Stopwatch.GetTimestamp()-Began)/(double)Stopwatch.Frequency,
            "frames",Time.frameCount-FirstFrame,"gc0",GC.CollectionCount(0)-StartGc,"missing",Missing.ToArray(),
            "callbacks",Enumerable.Range(0,Roots.Length).Where(r=>Stats[r,0].Count>0).Select(r=>Object("name",Roots[r],
                "calls",Stats[r,0].Count,"totalMs",Stats[r,0].Total,"meanMs",Stats[r,0].Total/Stats[r,0].Count,"maxMs",Stats[r,0].Max,
                "work",Enumerable.Range(1,Names.Length-1).Where(m=>Stats[r,m].Count>0).Select(m=>Object("name",Names[m],
                    "calls",Stats[r,m].Count,"totalMs",Stats[r,m].Total,"maxMs",Stats[r,m].Max)).ToArray())).ToArray(),
            "maxWorldCollectionsPerFrame",scans.Length==0?0:scans.GroupBy(s=>s.Frame).Max(g=>g.Count()),
            "busiestReviewFrames",scans.Where(s=>Roots[s.Root]=="review-buffers").GroupBy(s=>s.Frame).OrderByDescending(g=>g.Count()).Take(8)
                .Select(g=>Object("frame",g.Key,"worldCollections",g.Count())).ToArray());
    }
    public static object Remove(){Active=false;Skip=null;Harmony.GetType().GetMethod("UnpatchSelf").Invoke(Harmony,null);return "Mod trial patches removed.";}
}
