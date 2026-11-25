using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using InkboundAccess.Diagnostics;

// Inclusive timings: parent and child totals overlap. Second invocation stops
// recording, removes the instrumentation and returns the report.
public static class InkboundQuery
{
    public static object Run()
    {
        var previous = AppDomain.CurrentDomain.GetAssemblies().Where(a => a != typeof(InkboundQuery).Assembly)
            .Select(a => a.GetType("WorldCollectionMetrics")).FirstOrDefault(t => t != null);
        if (previous != null) return previous.GetMethod("Snapshot").Invoke(null, null);
        WorldCollectionMetrics.Install();
        return "Recording inclusive scanner/UI timings for up to 20 seconds. Invoke again for results.";
    }
}
public static class WorldCollectionMetrics
{
    private sealed class Sample { internal int Calls; internal double Total, Max; }
    private static readonly Dictionary<MethodBase, Sample> Samples = new Dictionary<MethodBase, Sample>();
    private static object Harmony;
    private static long EndAt;
    private static MethodInfo Method(string name) => typeof(WorldCollectionMetrics).GetMethod(name,
        BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
    public static void Install()
    {
        var type = AppDomain.CurrentDomain.GetAssemblies().Single(a => a.GetName().Name == "0Harmony").GetType("HarmonyLib.Harmony");
        Harmony = Activator.CreateInstance(type, "InkboundAccess.Diagnostics.WorldCollectionMetrics");
        var descriptor = type.Assembly.GetType("HarmonyLib.HarmonyMethod");
        var patch = type.GetMethods().Single(m => m.Name == "Patch" && m.GetParameters().Length == 5);
        var assembly = typeof(DevContext).Assembly;
        foreach (string entry in new[] {
            "Exploration.WorldModel:Collect,Build,IsVisible,ReadInteractableText,Classify,DescribeItem",
            "Exploration.QuestMarkers:Collect", "Exploration.RoomZones:Add,At", "Exploration.RoomPassages:AvailableHere,Number",
            "Screens.GameText:Key,Format,Resolve", "Screens.EquipmentHud:Refresh", "Screens.TrackedQuests:Refresh",
            "UI.Widget:Refresh", "UI.UIManager:RootStateChanged", "Exploration.SonarSystem:Refresh",
            "Screens.PartyHud:Refresh", "Exploration.InteractionTarget:Resolve" })
        {
            var parts = entry.Split(':');
            var target = assembly.GetType("InkboundAccess." + parts[0]);
            foreach (string name in parts[1].Split(','))
                foreach (var method in target.GetMethods(BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                    .Where(m => m.DeclaringType == target && m.Name == name && !m.ContainsGenericParameters))
                {
                    Samples[method] = new Sample();
                    patch.Invoke(Harmony, new object[] { method,
                        Activator.CreateInstance(descriptor, Method("Before")),
                        Activator.CreateInstance(descriptor, Method("After")), null, null });
                }
        }
        EndAt = Stopwatch.GetTimestamp() + 20 * Stopwatch.Frequency;
    }
    private static void Before(out long __state)
    {
        long now = Stopwatch.GetTimestamp();
        __state = now < EndAt ? now : 0;
    }
    private static void After(MethodBase __originalMethod, long __state)
    {
        if (__state == 0) return;
        double ms = (Stopwatch.GetTimestamp() - __state) * 1000.0 / Stopwatch.Frequency;
        var sample = Samples[__originalMethod];
        sample.Calls++; sample.Total += ms; sample.Max = Math.Max(sample.Max, ms);
    }
    public static object Snapshot()
    {
        EndAt = 0;
        Harmony.GetType().GetMethod("UnpatchSelf").Invoke(Harmony, null);
        return Samples.OrderByDescending(p => p.Value.Total).Select(p => DevContext.Object(
            "method", p.Key.DeclaringType.Name + "." + p.Key.Name, "calls", p.Value.Calls,
            "totalMs", Math.Round(p.Value.Total, 3), "meanMs", p.Value.Calls == 0 ? 0 : Math.Round(p.Value.Total / p.Value.Calls, 3),
            "maxMs", Math.Round(p.Value.Max, 3))).ToArray();
    }
}
