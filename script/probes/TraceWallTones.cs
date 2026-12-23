using System;
using System.Collections.Generic;
using System.Reflection;
using InkboundAccess;

// Invoke once to start and again to stop. Captures every walltone update during key holds.
public static class InkboundProbe
{
    const string Key = "InkboundAccess.Diagnostics.WallToneTrace";
    const BindingFlags Flags = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
    static FieldInfo Volumes;
    static readonly List<float[]> Samples = new List<float[]>();

    public static string Run()
    {
        var previous = AppDomain.CurrentDomain.GetData(Key) as object[];
        if (previous != null)
        {
            previous[0].GetType().GetMethod("UnpatchSelf", Type.EmptyTypes).Invoke(previous[0], null);
            var samples = (List<float[]>)previous[1];
            AppDomain.CurrentDomain.SetData(Key, null);
            if (samples.Count == 0) throw new InvalidOperationException("No captured frames.");
            var names = new[] { "N", "S", "E", "W" };
            string result = "Frames=" + samples.Count;
            for (int i = 0; i < 4; i++)
            {
                float min = float.MaxValue, max = float.MinValue;
                int transitions = 0;
                for (int j = 0; j < samples.Count; j++)
                {
                    min = Math.Min(min, samples[j][i]); max = Math.Max(max, samples[j][i]);
                    if (j > 0 && (samples[j][i] > .01f) != (samples[j - 1][i] > .01f)) transitions++;
                }
                result += "; " + names[i] + " min=" + min + " max=" + max + " audibleTransitions=" + transitions;
            }
            return result;
        }
        var assembly = typeof(Plugin).Assembly;
        Volumes = assembly.GetType("InkboundAccess.Exploration.WallToneSystem").GetField("Volumes", Flags);
        // The game ships both Harmony generations. Use the mod's exact loaded type.
        var harmonyType = typeof(Plugin).GetField("Harmony", Flags).FieldType;
        var harmony = Activator.CreateInstance(harmonyType, "inkbound.access.diagnostics.walltones." + Guid.NewGuid().ToString("N"));
        var methodType = harmonyType.Assembly.GetType("HarmonyLib.HarmonyMethod");
        var postfix = Activator.CreateInstance(methodType, typeof(InkboundProbe).GetMethod("AfterTick", Flags));
        foreach (var method in harmonyType.GetMethods())
        {
            if (method.Name != "Patch") continue;
            var parameters = method.GetParameters();
            var args = new object[parameters.Length];
            args[0] = assembly.GetType("InkboundAccess.Ticker").GetMethod("Update", Flags | BindingFlags.Instance);
            for (int i = 1; i < parameters.Length; i++)
                if (parameters[i].Name == "postfix") args[i] = postfix;
            method.Invoke(harmony, args);
            break;
        }
        AppDomain.CurrentDomain.SetData(Key, new object[] { harmony, Samples });
        return "Started per-frame tone trace. Invoke again to stop and summarize.";
    }

    static void AfterTick()
    {
        if (Samples.Count < 10000) Samples.Add((float[])((float[])Volumes.GetValue(null)).Clone());
    }
}
