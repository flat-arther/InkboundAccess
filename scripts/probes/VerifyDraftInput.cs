using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using InkboundAccess.Diagnostics;
using ShinyShoe;

// Checks production transpilers against the installed game's real native method bodies.
// No patches, game state, input or speech are changed. Also usable outside the game.
public static class InkboundQuery
{
    public static object Run()
    {
        var harmony = Assembly.Load("0Harmony");
        var processor = harmony.GetType("HarmonyLib.PatchProcessor");
        var original = processor.GetMethods().Single(m => m.Name == "GetOriginalInstructions"
            && !m.GetParameters()[1].ParameterType.IsByRef);
        var adapter = typeof(InkboundAccess.Plugin).Assembly.GetType("InkboundAccess.Screens.DraftInput");
        int checks = 0;
        // Construct Harmony's real class processor, which discovers reserved hook names before
        // applying patches. An overloaded helper named Prepare previously broke all lifecycle hooks.
        var presentation = adapter.Assembly.GetType("InkboundAccess.Screens.DraftPresentation");
        var harmonyType = harmony.GetType("HarmonyLib.Harmony");
        var instance = Activator.CreateInstance(harmonyType, "InkboundAccess.Diagnostics.DraftDiscovery");
        harmonyType.GetMethod("CreateClassProcessor", new[] { typeof(Type) }).Invoke(instance, new object[] { presentation });
        checks++;
        foreach (var visual in new[] { typeof(UpgradeDraftScreenVisual), typeof(SwapScreenVisual) })
        {
            var native = visual.GetMethod("ApplyScreenInput", BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
            if (native == null) throw new Exception("Native input target is not declared on " + visual.Name);
            var code = original.Invoke(null, new object[] { native, null });
            var before = ((IEnumerable)code).Cast<object>().Select(Describe).ToArray();
            var hook = adapter.GetMethod(visual == typeof(UpgradeDraftScreenVisual) ? "Draft" : "Swap", BindingFlags.NonPublic | BindingFlags.Static);
            var result = ((IEnumerable)hook.Invoke(null, new[] { code })).Cast<object>().Select(Describe).ToArray();
            int expected = Array.FindIndex(before, s => s.Contains(visual.Name + ".get_IsVideoPlaying"));
            if (expected < 0 || before.Count(s => s.Contains(visual.Name + ".get_IsVideoPlaying")) != 1)
                throw new Exception("Expected exactly one original video gate on " + visual.Name);
            if (before.Length != result.Length) throw new Exception("Transpiler changed instruction count");
            if (!result[expected].Contains(visual.Name + ".get_IsOutroVideoPlaying")) throw new Exception("Intro still blocks native submits");
            for (int i = 0; i < before.Length; i++)
                if (i != expected && before[i] != result[i]) throw new Exception("Changed unrelated input instruction " + i);
            // Verify transaction/opening gates remain in the real native method, not only a fixture.
            if (!result.Any(s => s.Contains("isLocked"))) throw new Exception("Missing transaction lock");
            string opening = visual == typeof(UpgradeDraftScreenVisual) ? "get_IsDraftDoneOpening" : "get_IsScreenOpening";
            if (!result.Any(s => s.Contains(opening))) throw new Exception("Missing native opening bookkeeping gate");
            checks += 6;
        }
        return DevContext.Object("checks", checks, "result", "PASS: actual native input bodies retain every instruction except intro-to-outro playback gate");
    }
    private static string Describe(object instruction)
    {
        var type = instruction.GetType();
        var operand = type.GetField("operand").GetValue(instruction);
        string value = operand is MemberInfo member ? member.DeclaringType.FullName + "." + member.Name : operand?.ToString();
        int labels = ((ICollection)type.GetField("labels").GetValue(instruction)).Count;
        int blocks = ((ICollection)type.GetField("blocks").GetValue(instruction)).Count;
        return type.GetField("opcode").GetValue(instruction) + " " + value + " labels=" + labels + " blocks=" + blocks;
    }
}
