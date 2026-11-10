using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using InkboundAccess.Diagnostics;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;

// Requires an open, ready logbook. Tests browsing and temporary presentation flags only.
public static class InkboundQuery
{
    private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic;
    private static int checks;
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
        checks++;
    }
    public static object Run()
    {
        var manager = UIManager.Instance;
        var root = manager.Get("logbook");
        var tabs = (TabControl)manager.Get("logbook:tabs");
        var visual = UnityEngine.Object.FindObjectOfType<LogbookScreenVisual>();
        var offlineField = typeof(LogbookScreenVisual).GetField("isOfflineMode", Fields);
        bool offline = (bool)offlineField.GetValue(visual);
        Check(root != null && !root.IsHidden() && root.IsEnabled(), "Logbook not ready");
        var leader = manager.Get("logbook:tabs:tab:logbook:Leaderboard");
        Check(leader.IsHidden() == offline, "Offline leaderboard visibility wrong");
        var labels = new List<object>();
        foreach (var tab in tabs.TabStrip.GetVisibleChildren())
        {
            if (tab == leader) continue; // No remote leaderboard request in this test.
            manager.SetFocus(tab);
            string native = typeof(LogbookScreenVisual).GetField("currentTab", Fields).GetValue(visual).ToString();
            Check(tab.Id.EndsWith(":" + native), "Hidden-tab indexing selected the wrong native page");
            Check(tab.IsEnabled(), "Available tab disabled");
        }
        try
        {
            offlineField.SetValue(visual, true);
            Check(leader.IsHidden(), "Leaderboard visible offline");
            tabs.SetActivePageById("logbook:VictoryBoard");
            Check(tabs.ChangePage(1), "Cannot advance past hidden leaderboard");
            Check(tabs.ActivePage.Id == "logbook:Superlatives", "Navigation did not skip offline leaderboard");
            offlineField.SetValue(visual, false);
            Check(!leader.IsLocallyHidden() && !manager.Get("logbook:Leaderboard").IsLocallyHidden(), "Leaderboard stays hidden online");
        }
        finally { offlineField.SetValue(visual, offline); }

        manager.SetFocus(manager.Get("logbook:tabs:tab:logbook:Collection"));
        var tree = manager.Get("logbook:collection:tree");
        Check(tree.Parent == manager.Get("logbook:Collection"), "Collection results panel remains");
        Check(manager.Get("logbook:collection:search") == null, "Search box remains");
        Check(manager.Get("logbook:collection:results") == null, "Extra results wrapper remains");
        Check(manager.Get("logbook:collection:filters").Children.Count == 4, "Unexpected collection filters");

        manager.SetFocus(manager.Get("logbook:tabs:tab:logbook:Season"));
        var season = manager.Get("logbook:season:list");
        Check(string.IsNullOrEmpty(season.GetLabel()), "Redundant Progression list label remains");
        Check(manager.Get("logbook:season:progress").GetLabel().StartsWith("Level "), "Progression level unlabeled");
        foreach (var row in season.GetVisibleChildren())
        {
            Check(row.GetLabel().Any(char.IsLetter), "Bare numerical Season row");
            labels.Add(DevContext.Object("label", row.GetLabel(), "tooltip", row.GetDescription()));
        }
        Check(manager.Get("logbook:season:solo:rank") == null && manager.Get("logbook:season:group:rank") == null, "Separate rank widgets remain");
        foreach (string id in new[] { "solo", "group" })
        {
            var row = manager.Get("logbook:season:reward:" + id);
            Check(row.GetLabel().StartsWith(id == "solo" ? "Solo Rank " : "Group Rank "), "Combined rank value missing");
            Check(row.GetLabel().Contains("\nReward "), "Combined reward name missing");
            Check(row is Button, "Available rank reward lost its action");
            Check(!string.IsNullOrWhiteSpace(row.GetDescription()), "Combined reward tooltip missing");
        }
        Check(season.GetVisibleChildren().Count == (manager.Get("logbook:season:home").IsHidden() ? 5 : 6), "Unexpected progression focus stops");

        // Data-backed navigation and Close must remain available during visual reward sequences.
        var adapter = typeof(UIManager).Assembly.GetType("InkboundAccess.Screens.LogbookScreen");
        var presented = adapter.GetField("_presented", BindingFlags.Static | BindingFlags.NonPublic);
        bool oldPresented = (bool)presented.GetValue(null);
        var animation = typeof(LogbookScreenVisual).GetField("animationController", Fields).GetValue(visual);
        var inProgress = animation.GetType().GetProperty("IsAnimationInProgress");
        bool wasAnimating = (bool)inProgress.GetValue(animation, null);
        try
        {
            presented.SetValue(null, false);
            inProgress.GetSetMethod(true).Invoke(animation, new object[] { true });
            root.Refresh(); tabs.Refresh();
            Check(!root.IsHidden() && root.IsEnabled(), "Post-run animation hides the whole logbook");
            Check(!tabs.IsHidden() && tabs.IsEnabled(), "Initial animation blocks data-backed tabs");
            Check(!manager.Get("logbook:close").IsHidden() && manager.Get("logbook:close").IsEnabled(), "Close unavailable during initial post-run animation");
            presented.SetValue(null, oldPresented);
            manager.SetFocus(manager.Get("logbook:tabs:tab:logbook:Quests"));
            string focusId = manager.FocusedWidget.Id;
            visual.SetNextTab(LogbookScreenVisual.Tab.Season);
            var tick = adapter.GetMethod("Tick", BindingFlags.Static | BindingFlags.NonPublic);
            tick.Invoke(null, null);
            Check(tabs.ActiveIndex == (int)LogbookScreenVisual.Tab.Quests - 1, "Visual sequence moved accessible tab");
            Check(manager.FocusedWidget.Id == focusId, "Visual sequence stole accessible focus");
            inProgress.GetSetMethod(true).Invoke(animation, new object[] { false });
            tick.Invoke(null, null);
            Check((LogbookScreenVisual.Tab)typeof(LogbookScreenVisual).GetField("currentTab", Fields).GetValue(visual)
                == LogbookScreenVisual.Tab.Quests, "Finished sequence did not restore selected native tab");
            Check(manager.FocusedWidget.Id == focusId, "Sequence completion moved accessible focus");
        }
        finally
        {
            inProgress.GetSetMethod(true).Invoke(animation, new object[] { wasAnimating });
            presented.SetValue(null, oldPresented);
            root.Refresh(); tabs.Refresh();
            manager.SetFocus(manager.Get("logbook:tabs:tab:logbook:Quests"));
        }
        return DevContext.Object("checks", checks, "offline", offline, "visibleTabs", tabs.TabStrip.GetVisibleChildren().Count, "season", labels);
    }
}
