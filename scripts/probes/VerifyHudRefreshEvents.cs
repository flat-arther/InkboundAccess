using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using InkboundAccess.Diagnostics;
using InkboundAccess.Screens;
using InkboundAccess.UI;

// Two calls in a loaded world: force native hand invalidation, then verify its
// content event repaired a deliberately stale label without replacing controls
// or capturing/moving focus. No gameplay state, commands or desktop input.
public static class InkboundQuery
{
    public static object Run()
    {
        var previous = AppDomain.CurrentDomain.GetAssemblies().Where(a => a != typeof(InkboundQuery).Assembly)
            .Select(a => a.GetType("HudRefreshEventChecks")).FirstOrDefault(t => t != null);
        if (previous != null) return previous.GetMethod("Finish").Invoke(null, null);
        return HudRefreshEventChecks.Start();
    }
}
public static class HudRefreshEventChecks
{
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private static object Harmony;
    private static bool Inside;
    private static int Refreshes, Captures, Frame;
    private static string Focus, Label;
    private static readonly Dictionary<string, int> Identities = new Dictionary<string, int>();
    private static MethodInfo Method(Type type, string name) => type.GetMethod(name,
        Static | BindingFlags.Instance);
    private static void Patch(MethodInfo target, string before, string after)
    {
        var type = Harmony.GetType();
        var descriptor = type.Assembly.GetType("HarmonyLib.HarmonyMethod");
        type.GetMethods().Single(m => m.Name == "Patch" && m.GetParameters().Length == 5).Invoke(Harmony, new object[] {
            target, before == null ? null : Activator.CreateInstance(descriptor, Method(typeof(HudRefreshEventChecks), before)),
            after == null ? null : Activator.CreateInstance(descriptor, Method(typeof(HudRefreshEventChecks), after)), null, null });
    }
    public static object Start()
    {
        var manager = UIManager.Instance;
        var row = manager.Get("equipment:binding:0");
        if (row == null) throw new Exception("Enter a world and wait for the HUD.");
        var type = AppDomain.CurrentDomain.GetAssemblies().Single(a => a.GetName().Name == "0Harmony").GetType("HarmonyLib.Harmony");
        Harmony = Activator.CreateInstance(type, "InkboundAccess.Diagnostics.HudRefreshEventChecks");
        Patch(Method(typeof(EquipmentHud), "Refresh"), "Before", "After");
        Patch(Method(typeof(UIManager), "CaptureFocus"), "Capture", null);
        Focus = manager.FocusedWidget.Id;
        Label = row.GetLabel();
        foreach (var widget in manager.Get("equipment").Walk()) Identities[widget.Id] = RuntimeHelpers.GetHashCode(widget);
        row.Label = "HUD refresh diagnostic stale label";
        var hand = (ShinyShoe.AbilityHandScreenVisual)typeof(EquipmentHud).GetField("_bindingHand", Static).GetValue(null);
        typeof(ShinyShoe.AbilityHandScreenVisual).GetField("lastHash", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(hand, -1);
        Frame = UnityEngine.Time.frameCount;
        return "Forced native binding content invalidation. Invoke again after at least two frames.";
    }
    private static void Before() { Inside = true; Refreshes++; }
    private static void After() { Inside = false; }
    private static void Capture() { if (Inside) Captures++; }
    public static object Finish()
    {
        var manager = UIManager.Instance;
        try
        {
            if (UnityEngine.Time.frameCount <= Frame + 1) throw new Exception("Native refresh has not settled yet.");
            if (Refreshes != 1) throw new Exception("Expected one real content refresh followed by idle frames; got " + Refreshes);
            if (Captures != 0) throw new Exception("Unchanged HUD controls captured focus " + Captures + " times.");
            if (manager.Get("equipment:binding:0").GetLabel() != Label) throw new Exception("Native data change failed to repair the HUD label.");
            if (manager.FocusedWidget.Id != Focus) throw new Exception("HUD value refresh moved focus.");
            if (!Identities.All(p => manager.Get(p.Key) != null && RuntimeHelpers.GetHashCode(manager.Get(p.Key)) == p.Value))
                throw new Exception("HUD value refresh replaced a surviving widget.");
            return DevContext.Object("result", "PASS", "refreshes", Refreshes, "focusCaptures", Captures,
                "retainedWidgets", Identities.Count, "frames", UnityEngine.Time.frameCount - Frame);
        }
        finally
        {
            manager.Get("equipment:binding:0").Label = Label;
            Harmony.GetType().GetMethod("UnpatchSelf").Invoke(Harmony, null);
        }
    }
}
