using System;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Text;
using InkboundAccess.Diagnostics;
using UnityEngine;

// Run via invoke-http.ps1 -Source, then call Start and Report from /eval.
// Fixed storage, no frame logging, no changes to playback or game state.
public static class InkboundQuery
{
    public static object Run() => HazardTrace.Install();
}
public static class HazardTrace
{
    const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    static readonly Assembly Mod = typeof(DevContext).Assembly;
    static readonly string[] Targets = {
        "Exploration.HazardAudioSystem.Tick", "Exploration.HazardAudioSystem.CollectField",
        "Exploration.HazardAudioSystem.UpdateBed", "Exploration.HazardField.TryClosestClear",
        "Exploration.HazardAudioSystem.PlayPointer", "Audio.LoadstarMixer.Start",
        "Exploration.SonarSystem.Tick", "Ticker.LateUpdate"
    };
    static readonly long[,] Times = new long[6000, 8];
    static readonly long[] Frame = new long[6000], Play = new long[6000];
    static readonly int[] Gc = new int[6000];
    static readonly float[] Clock = new float[6000], Due = new float[6000];
    static readonly MethodBase[] Methods = new MethodBase[8];
    static object harmony;
    static int index = -1;
    static bool running, pointer;
    static long begin;
    public static string Install()
    {
        if (!(bool)Mod.GetType("InkboundAccess.Diagnostics.DebugTestMute").GetField("Muted", Flags).GetValue(null))
            throw new Exception("Muted session required");
        var ht = AppDomain.CurrentDomain.GetAssemblies().Single(a => a.GetName().Name == "0Harmony").GetType("HarmonyLib.Harmony");
        harmony = Activator.CreateInstance(ht, "InkboundAccess.Diagnostics.HazardTrace");
        var hm = ht.Assembly.GetType("HarmonyLib.HarmonyMethod");
        object Hook(string name) => Activator.CreateInstance(hm, typeof(HazardTrace).GetMethod(name, Flags));
        var patch = ht.GetMethods().Single(m => m.Name == "Patch" && m.GetParameters().Length == 5);
        try {
            for (int i = 0; i < Targets.Length; i++) {
                var t = Targets[i];
                int split = t.LastIndexOf('.');
                Methods[i] = Mod.GetType("InkboundAccess." + t.Substring(0, split), true).GetMethod(t.Substring(split+1), Flags);
                patch.Invoke(harmony, new object[] { Methods[i], Hook(i == 0 ? "Tick" : "Before"), Hook("After"), null, null });
            }
        } catch { Remove(); throw; }
        return "Installed";
    }
    public static string Remove() {
        running = false;
        harmony.GetType().GetMethod("UnpatchSelf").Invoke(harmony, null);
        return "Removed";
    }
    public static string Start() {
        running = false;
        Array.Clear(Times, 0, Times.Length);
        Array.Clear(Play, 0, Play.Length);
        pointer = false;
        index = -1;
        begin = Stopwatch.GetTimestamp();
        running = true;
        return "Started";
    }
    static void Tick(float ____nextPulse, out long __state) {
        __state = 0;
        if (!running) return;
        long now = Stopwatch.GetTimestamp();
        if (index >= Frame.Length - 1 || now - begin > 60 * Stopwatch.Frequency) { running = false; return; }
        ++index;
        Frame[index] = __state = now;
        Clock[index] = Time.unscaledTime;
        Due[index] = ____nextPulse;
        Gc[index] = GC.CollectionCount(0);
    }
    static void Before(MethodBase __originalMethod, out long __state) {
        __state = 0;
        if (!running || index < 0) return;
        if (__originalMethod == Methods[4]) pointer = true;
        __state = Stopwatch.GetTimestamp();
    }
    static void After(MethodBase __originalMethod, long __state) {
        if (__state == 0) return;
        long now = Stopwatch.GetTimestamp();
        int id = Array.IndexOf(Methods, __originalMethod);
        if (id < 0) return;
        if (id == 5 && pointer) Play[index] = now;
        if (id == 4) pointer = false;
        Times[index,id] += now - __state;
    }
    public static string Report() {
        running = false;
        var rows = new StringBuilder("us,unity_us,due_us,gc,play_us,hazard,field,bed,search,pointer,mixer,sonar,late\n");
        long Us(long ticks) => ticks * 1000000 / Stopwatch.Frequency;
        for (int i = 0; i < index; i++) {
            rows.Append(Us(Frame[i]-begin)).Append(',').Append((long)(Clock[i]*1000000d)).Append(',')
                .Append((long)(Due[i]*1000000d)).Append(',').Append(Gc[i]).Append(',').Append(Play[i] == 0 ? 0 : Us(Play[i]-begin));
            for (int j = 0; j < Targets.Length; j++) rows.Append(',').Append(Us(Times[i,j]));
            rows.AppendLine();
        }
        return rows.ToString();
    }
}
