using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using InkboundAccess;
using InkboundAccess.UI;
using InkboundAccess.Input;
using UnityEngine.InputSystem;

// Measures synchronous key dispatch and panel construction without desktop input.
public static class InkboundQuery
{
    static readonly Dictionary<string, double> Times = new Dictionary<string, double>();
    static readonly Dictionary<string, int> Counts = new Dictionary<string, int>();
    static void Before(out long __state) { __state = Stopwatch.GetTimestamp(); }
    static void After(MethodBase __originalMethod, long __state)
    {
        string name = __originalMethod.DeclaringType.Name + "." + __originalMethod.Name;
        double ms = (Stopwatch.GetTimestamp() - __state) * 1000.0 / Stopwatch.Frequency;
        Times[name] = (Times.ContainsKey(name) ? Times[name] : 0) + ms;
        Counts[name] = (Counts.ContainsKey(name) ? Counts[name] : 0) + 1;
    }
    public static object Run()
    {
        const BindingFlags flags = BindingFlags.Static | BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        var settings = typeof(Plugin).Assembly.GetType("InkboundAccess.Screens.ModSettingsScreen");
        var close = settings.GetMethod("Close", flags);
        var inject = typeof(ModInput).GetMethod("InjectTransition", flags);
        var manager = UIManager.Instance;
        if (!(bool)typeof(Plugin).Assembly.GetType("InkboundAccess.Diagnostics.DebugTestMute").GetField("Muted", flags).GetValue(null))
            throw new Exception("Use a muted development session");
        if (manager.Get("modsettings") != null) throw new Exception("Close settings before measuring");
        var harmonyAssembly = AppDomain.CurrentDomain.GetAssemblies();
        var harmonyClass = Array.Find(harmonyAssembly, a => a.GetName().Name == "0Harmony").GetType("HarmonyLib.Harmony");
        var methodClass = harmonyClass.Assembly.GetType("HarmonyLib.HarmonyMethod");
        var harmony = Activator.CreateInstance(harmonyClass, new object[] { "InkboundAccess.MeasureSettings" });
        var patchMethod = Array.Find(harmonyClass.GetMethods(), m => m.Name == "Patch" && m.GetParameters().Length == 6);
        Action<MethodInfo> patch = method => patchMethod.Invoke(harmony, new object[] {
            method, Activator.CreateInstance(methodClass, new object[] { typeof(InkboundQuery).GetMethod("Before", flags) }),
            Activator.CreateInstance(methodClass, new object[] { typeof(InkboundQuery).GetMethod("After", flags) }), null, null, null });
        try
        {
            var samples = new List<object>();
            for (int i = 0; i < 8; i++)
            {
                if (i == 4)
                {
                    foreach (var name in new[] { "BuildControls", "BuildSpeech", "Section", "BuildUI" }) patch(settings.GetMethod(name, flags));
                    foreach (var name in new[] { "OccupiedIds", "CheckChild" }) patch(typeof(Widget).GetMethod(name, flags));
                }
                Times.Clear(); Counts.Clear();
                manager.BeginTick();
                var watch = Stopwatch.StartNew();
                inject.Invoke(null, new object[] { Key.F12, true });
                double dispatch = watch.Elapsed.TotalMilliseconds;
                bool mounted = manager.Get("modsettings") != null;
                manager.EndTick();
                double settled = watch.Elapsed.TotalMilliseconds;
                inject.Invoke(null, new object[] { Key.F12, false });
                samples.Add(new Dictionary<string, object> { ["profiled"] = i >= 4, ["dispatchMs"] = dispatch, ["settledMs"] = settled, ["mounted"] = mounted,
                    ["times"] = new Dictionary<string, double>(Times), ["counts"] = new Dictionary<string, int>(Counts) });
                close.Invoke(null, null); manager.BeginTick(); manager.EndTick();
            }
            return samples;
        }
        finally { harmonyClass.GetMethod("UnpatchSelf").Invoke(harmony, null); if (manager.Get("modsettings") != null) close.Invoke(null, null); }
    }
}
