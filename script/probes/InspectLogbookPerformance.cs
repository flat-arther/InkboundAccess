using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using InkboundAccess.Diagnostics;
using InkboundAccess.UI;
using ShinyShoe;

// Run before opening the logbook, then again to read accumulated game-thread timings.
// Instrumentation lasts until game exit; it never changes focus or sends input.
public static class InkboundQuery
{
    public static object Run()
    {
        var previous = AppDomain.CurrentDomain.GetAssemblies()
            .Where(a => a != typeof(InkboundQuery).Assembly)
            .Select(a => a.GetType("LogbookPerformanceMetrics")).FirstOrDefault(t => t != null);
        if (previous != null) return previous.GetMethod("Snapshot").Invoke(null, null);
        LogbookPerformanceMetrics.Install();
        return "Logbook timings installed. Open/browse the logbook, then run this probe again.";
    }
}

public static class LogbookPerformanceMetrics
{
    private sealed class Sample { internal int Calls; internal double TotalMs, MaxMs; }
    private static readonly Dictionary<string, Sample> Samples = new Dictionary<string, Sample>();

    public static void Install()
    {
        var harmonyType = AppDomain.CurrentDomain.GetAssemblies().Single(a => a.GetName().Name == "0Harmony").GetType("HarmonyLib.Harmony");
        var harmony = Activator.CreateInstance(harmonyType, "InkboundAccess.Diagnostics.LogbookPerformance");
        var adapter = typeof(UIManager).Assembly.GetType("InkboundAccess.Screens.LogbookScreen");
        foreach (string name in new[] { "Build", "BuildPage", "BuildQuests", "BuildCollection" })
            Patch(harmony, Method(adapter, name));
        Patch(harmony, Method(adapter, "Present"));
        Patch(harmony, Method(typeof(LogbookScreen), "InitializeInternal"));
        Patch(harmony, Method(typeof(LogbookScreen), "OnRegisterVisual"));
        Patch(harmony, Method(typeof(LogbookScreenVisual), "Initialize"));
        foreach (var area in new[] { typeof(QuestsInnerAreaUI), typeof(SeasonInnerAreaUI),
            typeof(MilestonesInnerAreaUI), typeof(CollectionInnerAreaUI), typeof(VictoryBoardInnerAreaUI),
            typeof(LeaderboardInnerAreaUI), typeof(SuperlativeInnerAreaUI) })
            Patch(harmony, Method(area, "Initialize"));
        foreach (string name in new[] { "SetQuestsWrapper", "SetSeasonWrapper", "SetSuperlativesWrapper" })
            Patch(harmony, Method(typeof(LogbookScreenVisual), name));
        Patch(harmony, Method(typeof(LogbookScreenVisual), "SetNextTab"));
        Patch(harmony, Method(typeof(CollectionInnerAreaUI), "CheckFilterChanged"));
        Patch(harmony, Method(typeof(Widget), "OccupiedIds"));
        Patch(harmony, Method(typeof(QuestsInnerAreaUI), "Set"));
        Patch(harmony, Method(typeof(InkboundAccess.Screens.GameText), "Format"));
        Patch(harmony, Method(typeof(InkboundAccess.Screens.GameText), "Resolve"));
        var harmonyMethod = harmonyType.Assembly.GetType("HarmonyLib.HarmonyMethod");
        var patch = harmonyType.GetMethods().Single(m => m.Name == "Patch" && m.GetParameters().Length == 5);
        patch.Invoke(harmony, new[] { (object)Method(typeof(ScreenSystem), "OpenScreen"),
            Activator.CreateInstance(harmonyMethod, Method(typeof(LogbookPerformanceMetrics), "Opening")), null, null, null });
        patch.Invoke(harmony, new[] { (object)Method(typeof(SceneSystem), "LoadScene"),
            Activator.CreateInstance(harmonyMethod, Method(typeof(LogbookPerformanceMetrics), "Loading")), null, null, null });
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += (scene, mode) => {
            if (scene.name == "Logbook") Mark("Unity sceneLoaded");
        };
    }

    private static MethodInfo Method(Type type, string name) => type.GetMethod(name,
        BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
    private static void Patch(object harmony, MethodInfo method)
    {
        var type = harmony.GetType();
        var harmonyMethod = type.Assembly.GetType("HarmonyLib.HarmonyMethod");
        var patch = type.GetMethods().Single(m => m.Name == "Patch" && m.GetParameters().Length == 5);
        patch.Invoke(harmony, new[] { (object)method,
            Activator.CreateInstance(harmonyMethod, Method(typeof(LogbookPerformanceMetrics), "Before")),
            Activator.CreateInstance(harmonyMethod, Method(typeof(LogbookPerformanceMetrics), "After")), null, null });
    }

    private static void Before(out long __state) => __state = Stopwatch.GetTimestamp();
    private static long started;
    private static readonly List<object> Timeline = new List<object>();
    private static void Opening(ScreenName screenName) {
        if (screenName != ScreenName.Logbook) return;
        started = Stopwatch.GetTimestamp();
        Timeline.Add(DevContext.Object("stage", "OpenScreen", "ms", 0));
    }
    private static void Loading(string sceneName) { if (sceneName == "Logbook") Mark("scene load requested"); }
    private static void Mark(string stage) {
        if (started != 0) Timeline.Add(DevContext.Object("stage", stage, "ms",
            Math.Round((Stopwatch.GetTimestamp() - started) * 1000.0 / Stopwatch.Frequency, 2)));
    }
    private static void After(MethodBase __originalMethod, long __state)
    {
        double ms = (Stopwatch.GetTimestamp() - __state) * 1000.0 / Stopwatch.Frequency;
        string key = __originalMethod.DeclaringType.FullName + "." + __originalMethod.Name;
        if (!Samples.TryGetValue(key, out var sample)) Samples.Add(key, sample = new Sample());
        sample.Calls++;
        sample.TotalMs += ms;
        sample.MaxMs = Math.Max(sample.MaxMs, ms);
        if (__originalMethod.Name == "OnRegisterVisual" || __originalMethod.Name == "Present") Mark(key + " complete");
    }

    public static object Snapshot() => DevContext.Object("methods", Samples.Select(p => DevContext.Object("method", p.Key,
        "calls", p.Value.Calls, "totalMs", Math.Round(p.Value.TotalMs, 2),
        "maxMs", Math.Round(p.Value.MaxMs, 2))).ToArray(), "timeline", Timeline.ToArray());
}
