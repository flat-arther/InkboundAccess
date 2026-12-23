using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using InkboundAccess.Diagnostics;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using UnityEngine;

// Opt-in real-run diagnostic. Installation only observes. To perform ONE real action on
// the next ready draft, set DevContext.Values["liveDraftAction"] to leave/reroll/choice.
// Uses normal accessible widget activation; never changes native locks, video or resources.
// Run again to read results. All patches disappear when the game exits.
public static class InkboundQuery
{
    public static object Run()
    {
        var prior = AppDomain.CurrentDomain.GetAssemblies().Where(a => a != typeof(InkboundQuery).Assembly)
            .Select(a => a.GetType("LiveDraftMetrics")).FirstOrDefault(t => t != null);
        if (prior != null) return prior.GetMethod("Snapshot").Invoke(null, null);
        LiveDraftMetrics.Install();
        return LiveDraftMetrics.Snapshot();
    }
}

public static class LiveDraftMetrics
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static readonly List<object> Events = new List<object>();
    private static readonly Dictionary<int, Action> Originals = new Dictionary<int, Action>();
    private static readonly Dictionary<int, Action> Wrappers = new Dictionary<int, Action>();
    private static readonly Type Adapter = typeof(InkboundAccess.Screens.UpgradeDraftScreen);
    private static int generation;
    private static Widget lastRoot;
    private static object Field(object target, string name) => target.GetType().GetField(name, All).GetValue(target);
    private static object AdapterField(string name) => Adapter.GetField(name, All).GetValue(null);
    private static void Record(string kind, params object[] values)
    {
        if (Events.Count >= 200) return;
        var row = DevContext.Object("event", kind, "frame", Time.frameCount, "generation", generation);
        for (int i = 0; i < values.Length; i += 2) row[(string)values[i]] = values[i + 1];
        Events.Add(row);
    }
    public static object Snapshot() => DevContext.Object("events", Events.ToArray(),
        "armed", DevContext.Values.ContainsKey("liveDraftAction") ? DevContext.Values["liveDraftAction"] : null,
        "focus", UIManager.Instance?.FocusedWidget?.Id);
    public static void Install()
    {
        var ht = AppDomain.CurrentDomain.GetAssemblies().Single(a => a.GetName().Name == "0Harmony").GetType("HarmonyLib.Harmony");
        var h = Activator.CreateInstance(ht, "InkboundAccess.Diagnostics.LiveDraft");
        foreach (string name in new[] { "Set", "SetContainerActive" })
        {
            var info = ht.GetMethod("GetPatchInfo").Invoke(null, new object[] { typeof(UpgradeDraftScreenVisual).GetMethod(name) });
            var prefixes = info?.GetType().GetField("Prefixes").GetValue(info) as System.Collections.IEnumerable;
            bool installed = prefixes != null && prefixes.Cast<object>().Any(p =>
                ((MethodInfo)p.GetType().GetProperty("PatchMethod").GetValue(p)).DeclaringType.FullName == "InkboundAccess.Screens.DraftPresentation");
            if (!installed) throw new InvalidOperationException("Draft lifecycle cleanup patch missing on " + name);
        }
        Patch(h, typeof(UpgradeDraftScreenVisual).GetMethod("Set"), "Data", false);
        Patch(h, typeof(UpgradeDraftScreenVisual).GetMethod("SetContainerActive"), "Container", false);
        var presentation = Adapter.Assembly.GetType("InkboundAccess.Screens.DraftPresentation");
        var prepare = presentation.GetMethod("PrepareForAction", All, null, new[] { typeof(UpgradeDraftScreenVisual) }, null);
        Patch(h, prepare, "Preparing", true);
        Patch(h, prepare, "Prepared", false);
        Patch(h, typeof(UIManager).GetMethod("EndTick"), "Tick", false);
        foreach (string name in new[] { "OnLeaveSelected", "OnRerollSelected", "OnItemSelected", "OnAbilitySelected", "OnAbilityUpgradeSelected" })
            Patch(h, typeof(ShinyShoe.UpgradeDraftScreen).GetMethod(name, All), "NativeAction", true);
        Record("installed");
    }
    private static void Patch(object h, MethodInfo original, string callback, bool prefix)
    {
        if (original == null) throw new InvalidOperationException("Missing target for " + callback);
        var hm = h.GetType().Assembly.GetType("HarmonyLib.HarmonyMethod");
        var hook = Activator.CreateInstance(hm, typeof(LiveDraftMetrics).GetMethod(callback, All));
        h.GetType().GetMethods().Single(m => m.Name == "Patch" && m.GetParameters().Length == 5)
            .Invoke(h, new object[] { original, prefix ? hook : null, prefix ? null : hook, null, null });
    }
    private static void Data(UpgradeDraftScreenVisual __instance)
    {
        generation++;
        Record("data", "visual", __instance.GetInstanceID(), "mode", Field(__instance, "mode").ToString());
    }
    private static void Container(UpgradeDraftScreenVisual __instance, bool setActive)
    {
        Record(setActive ? "intro-start" : "close", "visual", __instance.GetInstanceID(),
            "waiter", Field(__instance, "introVideoPlayCoroutine") != null);
        if (!setActive) return;
        var f = typeof(UpgradeDraftScreenVisual).GetField("OnIntroAnimationCompleted", All);
        int id = __instance.GetInstanceID();
        var original = (Action)f.GetValue(__instance);
        if (Wrappers.TryGetValue(id, out var wrapper) && ReferenceEquals(original, wrapper)) original = Originals[id];
        int opening = generation, count = 0, visualId = __instance.GetInstanceID();
        Action next = () => {
            Record("intro-completion", "opening", opening, "visual", visualId, "count", ++count);
            original?.Invoke();
        };
        Originals[id] = original;
        Wrappers[id] = next;
        f.SetValue(__instance, next);
    }
    private static void Preparing(UpgradeDraftScreenVisual visual)
    {
        Record("prepare-before", "done", visual.IsDraftDoneOpening,
            "video", visual.IsVideoPlaying, "timer", Field(visual, "draftLockTimeRemaining"),
            "waiter", Field(visual, "introVideoPlayCoroutine") != null);
    }
    private static void Prepared(UpgradeDraftScreenVisual visual)
    {
        Record("prepare-after", "done", visual.IsDraftDoneOpening,
            "timer", Field(visual, "draftLockTimeRemaining"), "waiter", Field(visual, "introVideoPlayCoroutine") != null,
            "scheduled", Field(visual, "tryLoadNextUpdate"));
    }
    private static void NativeAction(MethodBase __originalMethod) => Record("native-action", "method", __originalMethod.Name);
    private static void Tick()
    {
        try
        {
            var root = AdapterField("_root") as Widget;
            if (root == null || UIManager.Instance?.ActiveRoot != root || !root.IsEnabled()) return;
            if (!ReferenceEquals(root, lastRoot))
            {
                Record("mounted", "samePreviousRoot", ReferenceEquals(root, lastRoot));
                lastRoot = root;
            }
            if (!DevContext.Values.TryGetValue("liveDraftAction", out var value)) return;
            string action = value as string;
            var target = root.Walk().FirstOrDefault(w => (action == "choice" ? w.Id.StartsWith("upgradedraft:choice:")
                : w.Id == "upgradedraft:" + action) && w is IActivatable && !w.IsHidden() && w.IsEnabled());
            if (target == null) return;
            DevContext.Values.Remove("liveDraftAction");
            var visual = (UpgradeDraftScreenVisual)AdapterField("_visual");
            if (DevContext.Values.TryGetValue("liveDraftDuringVideo", out var during) && Equals(during, true)
                && !visual.IsVideoPlaying)
            {
                DevContext.Values["liveDraftAction"] = action;
                return;
            }
            Record("activate", "action", action, "target", target.Id, "label", target.GetLabel(),
                "done", visual.IsDraftDoneOpening, "video", visual.IsVideoPlaying,
                "timer", Field(visual, "draftLockTimeRemaining"), "rootIdentity", root.GetHashCode());
            UIManager.Instance.SetFocus(target);
            ((IActivatable)target).Activate();
        }
        catch (Exception e) { DevContext.Values.Remove("liveDraftAction"); Record("error", "message", e.ToString()); }
    }
}
