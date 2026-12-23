using System;
using System.Collections.Generic;
using System.Collections;
using System.Linq;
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
        var details = root.Add(new Tree("details"));
        Field("_root").SetValue(null, root);
        Field("_details").SetValue(null, details);
        manager.Add(root, announce: false);
        manager.SetFocus(choice, announce: false);
        var rows = (IList)Field("Rows").GetValue(null);
        var model = Adapter.GetNestedType("Detail", BindingFlags.NonPublic);
        object Detail(string id, string label, string description = "") => Activator.CreateInstance(model,
            BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { id, label, description }, null);
        IList Children(object detail) => (IList)model.GetField("Children", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(detail);
        var loadouts = Detail("loadouts", "Loadouts");
        var first = Detail("slot:0", "Aspect: Star Captain, trinket: First");
        var duplicate = Detail("slot:2", "Aspect: Star Captain, trinket: Second");
        Children(first).Add(Detail("passive", "Passive", "Passive details"));
        Children(loadouts).Add(first); Children(loadouts).Add(duplicate); rows.Add(loadouts);
        rows.Add(Detail("modifiers", "Modifiers", "First modifier\nSecond modifier"));
        rows.Add(Detail("books", "Books", "Book 1\nVillain"));
        Call("SyncDetails");
        var branch = (TreeItem)details.Children.First(w => w.Id == "details:loadouts");
        Check(branch.Children.Count == 2 && branch.Children[0].Id != branch.Children[1].Id,
            "Repeated aspects lost their separate loadout rows");
        Check(details.Children.First(w => w.Id == "details:modifiers").GetDescription() == "First modifier\nSecond modifier",
            "Modifier overview lost its tooltip");
        Check(((TreeItem)details.Children.First(w => w.Id == "details:books")).IsLeaf(), "Books must be one leaf");
        branch.Expand(silent: true);
        var retained = (TreeItem)branch.Children[0];
        retained.Expand(silent: true);
        var passive = retained.Children[0];
        manager.SetFocus(passive, announce: false);
        Call("BeginLoading");
        Check(!branch.Destroyed && branch.IsLocallyHidden() && details.Children[0].Id == "details:loading"
            && !details.Children[0].IsLocallyHidden(), "Loading must retain old rows and expose its own row");
        Check((bool)Field("_pending").GetValue(null), "Loading is not pending");
        manager.SetFocus(choice, announce: false);
        Field("_pending").SetValue(null, false);
        Call("SyncDetails");
        Check(branch == details.Children.First(w => w.Id == "details:loadouts") && retained == branch.Children[0]
            && branch.Expanded && retained.Expanded && retained.Children[0] == passive,
            "Refresh replaced equivalent rows or lost expansion paths");
        Check(manager.FocusedWidget == choice, "Refresh stole player-count focus");
        manager.SetFocus(passive, announce: false);
        Children(first).Clear(); Children(first).Add(Detail("binding", "Binding"));
        Call("SyncDetails");
        Check(passive.Destroyed && manager.FocusedWidget != passive && details.Walk().Any(w => w == manager.FocusedWidget),
            "Changed subtree left invalid focus");
        var modal = new Panel("cover") { Layer = 100 };
        var button = modal.Add(new Button("cover:button"));
        manager.Add(modal, announce: false);
        Call("BeginLoading");
        Call("SyncDetails");
        Check(manager.FocusedWidget == button, "Background update stole modal focus");
        Adapter.GetMethod("RefreshFinished", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { null, 2 });
        Check(!(bool)Field("_pending").GetValue(null) && rows.Count == 1 && (string)model.GetField("Id", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(rows[0]) == "unavailable",
            "A missing-data completion must replace loading with the unavailable result");
        var lifecycle = typeof(UIManager).Assembly.GetType("InkboundAccess.Screens.ScreenLifecycle", true);
        var updates = (HashSet<Action>)lifecycle.GetField("Updates", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
        Check(System.Linq.Enumerable.Any(updates, action => action.Method.DeclaringType == Adapter && action.Method.Name == "Tick"),
            "A missing-data completion must schedule its accessible update without another visual event");
        Call("Shutdown");
        Check(root.Destroyed && !(bool)Field("_pending").GetValue(null) && rows.Count == 0,
            "Shutdown retained panel or pending data");
        manager.Destroy();
        return "PASS: " + checks + " installed daily challenge tree/loading/focus/lifecycle checks.";
    }
}
