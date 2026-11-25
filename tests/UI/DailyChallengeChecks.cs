using System;
using System.Collections.Generic;
using System.Reflection;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;

public static class DailyChallengeChecks
{
    private static readonly Type Adapter = typeof(UIManager).Assembly.GetType("InkboundAccess.Screens.DailyChallengeDetailsScreen", true);
    private static FieldInfo Field(string name) => Adapter.GetField(name, BindingFlags.Static | BindingFlags.NonPublic);
    private static void Call(string name) => Adapter.GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
    private static int checks;
    private static void Check(bool value, string message)
    { if (!value) throw new InvalidOperationException(message); checks++; }

    public static string Run()
    {
        var manager = new UIManager();
        var root = new Panel("daily-test");
        var choice = root.Add(new Button("choice"));
        var details = root.Add(new ListWidget("details"));
        var old = details.Add(new StaticText("old"));
        Field("_root").SetValue(null, root);
        Field("_details").SetValue(null, details);
        manager.Add(root, announce: false);
        manager.SetFocus(choice, announce: false);
        Call("BeginLoading");
        Check(old.Destroyed && details.Children.Count == 1 && details.Children[0].Id == "details:loading",
            "Loading did not replace stale details");
        Check(manager.FocusedWidget == choice && !root.Destroyed && root.Manager == manager,
            "Loading disturbed focus or root");
        Check((bool)Field("_pending").GetValue(null), "Loading is not pending");
        var rows = (List<(string, string)>)Field("Rows").GetValue(null);
        rows.Add(("book:0", "First book"));
        Field("_pending").SetValue(null, false);
        Call("SyncDetails");
        Check(details.Children.Count == 1 && details.Children[0].GetLabel() == "First book",
            "Ready details did not replace loading");
        var retained = details.Children[0];
        rows[0] = ("book:0", "Changed book");
        Call("SyncDetails");
        Check(details.Children[0] == retained && retained.GetLabel() == "Changed book",
            "Refresh replaced an unchanged row identity");
        var modal = new Panel("cover") { Layer = 100 };
        var button = modal.Add(new Button("cover:button"));
        manager.Add(modal, announce: false);
        Call("BeginLoading");
        Call("SyncDetails");
        Check(manager.FocusedWidget == button, "Background update stole modal focus");
        Adapter.GetMethod("RefreshFinished", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { null, 2 });
        Check(!(bool)Field("_pending").GetValue(null) && rows.Count == 1 && rows[0].Item1 == "unavailable",
            "A missing-data completion must replace loading with the unavailable result");
        var lifecycle = typeof(UIManager).Assembly.GetType("InkboundAccess.Screens.ScreenLifecycle", true);
        var updates = (HashSet<Action>)lifecycle.GetField("Updates", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
        Check(System.Linq.Enumerable.Any(updates, action => action.Method.DeclaringType == Adapter && action.Method.Name == "Tick"),
            "A missing-data completion must schedule its accessible update without another visual event");
        Call("Shutdown");
        Check(root.Destroyed && !(bool)Field("_pending").GetValue(null) && rows.Count == 0,
            "Shutdown retained panel or pending data");
        manager.Destroy();
        return "PASS: " + checks + " installed daily challenge loading/focus/lifecycle checks.";
    }
}
