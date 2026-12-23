using System;
using System.Reflection;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;

// Exercise production loading transitions without Unity, network requests or speech.
public static class RunConfigChecks
{
    private static readonly Type Adapter = typeof(UIManager).Assembly.GetType("InkboundAccess.Screens.RunConfigScreen", true);
    private static FieldInfo Field(string name) => Adapter.GetField(name, BindingFlags.Static | BindingFlags.NonPublic);
    private static void Call(string name, params object[] args) => Adapter.GetMethod(name,
        BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, args);
    private static int checks;
    private static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
        checks++;
    }

    public static string Run()
    {
        var manager = new UIManager();
        var root = new Panel("config-test");
        var choice = root.Add(new Button("choice"));
        var details = root.Add(new Tree("details"));
        var oldRow = details.Add(new TreeItem("details:modifiers") { Label = "old details" });
        var oldChild = oldRow.Add(new TreeItem("details:modifiers:effect"));
        oldRow.Expand(silent: true);
        Field("_details").SetValue(null, details);
        Field("_root").SetValue(null, root);
        manager.Add(root, announce: false);
        manager.SetFocus(choice, announce: false);
        Call("BeginLoading", 0, "casual");
        Check(manager.FocusedWidget == choice, "Loading stole dropdown focus");
        Check(!root.Destroyed && root.Manager == manager, "Loading unmounted the panel");
        Check(details.GetVisibleChildren().Count == 1 && details.Children[0] is TreeItem
            && details.Children[0].Id == details.Id + ":loading", "Missing single loading text row");
        Check(!oldRow.Destroyed && oldRow.IsLocallyHidden() && oldRow.Expanded && oldRow.Children[0] == oldChild,
            "Loading must hide stale details while retaining the modifier branch and expansion path");
        Call("FinishLoading");
        Check(!oldRow.IsLocallyHidden() && oldRow.Expanded, "Completion lost the retained modifier expansion");
        manager.SetFocus(oldChild, announce: false);
        Call("SyncTreeRows", details, new (string, Dynamic<string>)[] { ("current", "Summary"), ("modifiers", "Modifiers") });
        Call("SyncTreeRows", oldRow, new (string, Dynamic<string>)[] { ("effect", "Updated effect") });
        Check(details.Children[1] == oldRow && oldRow.Expanded && oldRow.Children[0] == oldChild,
            "Tree reconciliation replaced the modifier branch, child or expansion path");
        Check(manager.FocusedWidget == oldChild && oldChild.GetLabel() == "Updated effect",
            "Equivalent modifier refresh lost focus or failed to update text");
        manager.SetFocus(choice, announce: false);
        details.ClearChildren();
        Call("BeginLoading", 0, "casual");
        Check(details.Children.Count == 1 && details.Children[0].Id == details.Id + ":loading",
            "Loading must populate empty details without depending on a previous row");
        Check((bool)Field("_pending").GetValue(null), "Submission is not pending");
        Call("FinishLoading");
        Check(!(bool)Field("_pending").GetValue(null) && (bool)Field("_dirty").GetValue(null),
            "Completion did not request authoritative repopulation");
        var lifecycle = typeof(UIManager).Assembly.GetType("InkboundAccess.Screens.ScreenLifecycle", true);
        var updates = (System.Collections.Generic.HashSet<Action>)lifecycle.GetField("Updates", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
        Check(System.Linq.Enumerable.Any(updates, action => action.Method.DeclaringType == Adapter && action.Method.Name == "Tick"),
            "Completion without a native visual refresh must schedule the accessible update");
        var modal = new Panel("cover") { Layer = 100 };
        var modalButton = modal.Add(new Button("cover:button"));
        manager.Add(modal, announce: false);
        Call("BeginLoading", 1, null);
        Check(manager.FocusedWidget == modalButton, "Background loading stole modal focus");
        int generation = (int)Field("_requestGeneration").GetValue(null);
        Call("Shutdown");
        Check(!(bool)Field("_pending").GetValue(null)
            && (int)Field("_requestGeneration").GetValue(null) != generation,
            "Shutdown did not invalidate pending callbacks");
        manager.Destroy();
        return "PASS: " + checks + " installed run-configuration loading/focus/lifecycle checks.";
    }
}
