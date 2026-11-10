using System;
using System.Linq;
using System.Reflection;
using InkboundAccess.Diagnostics;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;

// Check every available quest link, then a live tree refresh. No quest/reward activation.
public static class InkboundQuery
{
    public static object Run()
    {
        var flags = BindingFlags.NonPublic | BindingFlags.Instance;
        var adapter = typeof(UIManager).Assembly.GetType("InkboundAccess.Screens.LogbookScreen");
        var staticFlags = BindingFlags.NonPublic | BindingFlags.Static;
        var screen = (ShinyShoe.LogbookScreen)adapter.GetField("_screen", staticFlags).GetValue(null);
        var parameters = typeof(ShinyShoe.LogbookScreen).GetField("openParams", flags).GetValue(screen);
        var property = parameters.GetType().GetProperty("QuestData");
        var original = property.GetValue(parameters, null);
        var wrapper = (PlayerQuestsWrapper)typeof(ShinyShoe.LogbookScreen).GetField("playerQuestsWrapper", flags).GetValue(screen);
        var targets = wrapper.questSetContainerWrappers.Where(c => !c.IsLocked() && !c.ContainsMilestones() && !c.ContainsSeasonAchievements())
            .SelectMany(c => c.questSetWrappers).SelectMany(s => s.questCategoryWrappers).SelectMany(s => s.activeQuestInfos)
            .Select(q => q.QuestData).ToArray();
        int links = 0;
        try
        {
            foreach (var target in targets)
            {
                var page = new TabPage("quest-link-test");
                var fixture = new UIManager();
                var fixtureRoot = new Panel("quest-link-root");
                try
                {
                    property.GetSetMethod(true).Invoke(parameters, new object[] { target });
                    adapter.GetMethod("BuildQuests", staticFlags).Invoke(null, new object[] { page });
                    var item = page.Walk().OfType<TreeItem>().Single(n => n.Id.EndsWith(":" + target.Guid));
                    for (var ancestor = item.Parent; ancestor is TreeItem; ancestor = ancestor.Parent)
                        if (!((TreeItem)ancestor).Expanded) throw new Exception("Collapsed link ancestor: " + target.Guid);
                    if (string.IsNullOrWhiteSpace(item.GetLabel())) throw new Exception("Unlabeled linked quest");
                    var tabs = fixtureRoot.Add(new TabControl("quest-link-tabs") { FocusTabStripOnFirstEntry = true });
                    tabs.AddPage(new TabPage("quest-link-other"));
                    tabs.AddPage(page);
                    tabs.SetActivePage(1, focus: false);
                    string focusKey = (string)adapter.GetMethod("QuestFocusKey", staticFlags).Invoke(null, new object[] { page });
                    fixture.Add(fixtureRoot, announce: false, focusKey: focusKey);
                    if (fixture.FocusedWidget != item) throw new Exception("Mount did not focus linked quest: " + target.Guid);
                    if (tabs.ActivePage != page) throw new Exception("Mount changed the primed tab");
                    links++;
                }
                finally { fixtureRoot.Destroy(); page.Destroy(); fixture.Destroy(); }
            }
        }
        finally { property.GetSetMethod(true).Invoke(parameters, new[] { original }); }

        var manager = UIManager.Instance;
        manager.SetFocus(manager.Get("logbook:tabs:tab:logbook:Quests"));
        var root = manager.Get("logbook:quests:tree");
        Action<Widget> expand = null;
        expand = w =>
        {
            if (w is TreeItem item && !item.IsLeaf()) item.Expand(silent: true, skipAnnouncement: true);
            foreach (var child in w.GetChildren()) expand(child);
        };
        expand(root);
        var selected = root.Walk().First(w => w.Id.EndsWith(":" + targets[0].Guid));
        manager.SetFocus(selected, exact: true);
        string id = manager.FocusedWidget.Id;
        var expandedIds = root.Walk().OfType<TreeItem>().Where(w => w.Expanded).Select(w => w.Id).ToArray();
        var dirty = adapter.GetField("Dirty", staticFlags).GetValue(null);
        dirty.GetType().GetMethod("Add").Invoke(dirty, new object[] { Enum.Parse(typeof(LogbookScreenVisual).GetNestedType("Tab"), "Quests") });
        adapter.GetMethod("Tick", staticFlags).Invoke(null, null);
        if (manager.FocusedWidget.Id != id) throw new Exception("Quest refresh lost focus");
        foreach (string expanded in expandedIds)
            if (!(manager.Get(expanded) is TreeItem item) || !item.Expanded) throw new Exception("Quest refresh lost expansion: " + expanded);
        return DevContext.Object("questLinks", links, "expandedBranchesRestored", expandedIds.Length, "focusPreserved", true);
    }
}
