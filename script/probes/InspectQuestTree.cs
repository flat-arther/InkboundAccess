using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using InkboundAccess.Diagnostics;
using InkboundAccess.Screens;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;

// Expand and inspect the entire live Quests tree; no quest tracking/reward actions.
public static class InkboundQuery
{
    public static object Run()
    {
        var manager = UIManager.Instance;
        manager.SetFocus(manager.Get("logbook:tabs:tab:logbook:Quests"));
        var tree = manager.Get("logbook:quests:tree");
        if (tree == null) throw new Exception("Open the logbook and wait for its opening animation.");
        Action<Widget> expand = null;
        expand = widget =>
        {
            if (widget is TreeItem item && !item.IsLeaf()) item.Expand(silent: true, skipAnnouncement: true);
            foreach (var child in widget.GetChildren()) expand(child);
        };
        expand(tree);
        var flags = BindingFlags.NonPublic | BindingFlags.Instance;
        var adapter = typeof(UIManager).Assembly.GetType("InkboundAccess.Screens.LogbookScreen");
        var screen = (ShinyShoe.LogbookScreen)adapter.GetField("_screen", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
        var wrapper = (PlayerQuestsWrapper)typeof(ShinyShoe.LogbookScreen).GetField("playerQuestsWrapper", flags).GetValue(screen);
        var native = new List<object>();
        foreach (var group in wrapper.questSetContainerWrappers)
        {
            if (group.ContainsMilestones() || group.ContainsSeasonAchievements()) continue;
            foreach (var set in group.questSetWrappers)
                native.Add(DevContext.Object("group", GameText.Key(group.questSetContainerData.NameKey),
                    "groupId", group.questSetContainerData.Guid, "groupVisible", !group.IsLocked(),
                    "groupKey", group.questSetContainerData.NameKey, "set", GameText.Key(set.questSetData.NameKey),
                    "setKey", set.questSetData.NameKey, "setId", set.questSetData.Guid,
                    "category", set.questSetData.Category.ToString(),
                    "sections", set.questCategoryWrappers.Select(s => DevContext.Object(
                        "key", s.questSetSection.TitleKey, "title", GameText.Key(s.questSetSection.TitleKey),
                        "description", GameText.Key(s.questSetSection.DescriptionKey), "locked", s.isLocked,
                        "bindings", s.activeQuestInfos.Select(q => q.QuestData.AssociatedAbilityData)
                            .Where(a => a != null).GroupBy(a => a.Guid).Select(g => GameText.Key(g.First().NameKey)).ToArray(),
                        "quests", s.activeQuestInfos.Select(q => DevContext.Object("id", q.QuestData.Guid,
                            "nameKey", q.QuestData.NameKey, "name", GameText.Key(q.QuestData.NameKey),
                            "type", q.QuestData.QuestAbilityType.ToString(), "unlocked", q.IsUnlocked,
                            "verbose", set.questSetData.Category == QuestSetCategory.CoreAbility || ShinyShoe.Ares.QuestHelper.ShouldQuestUseVerboseViewInUI(q.QuestData),
                            "singleCountedDaily", set.questSetData.Category == QuestSetCategory.Daily
                                && q.QuestData.Objectives.Count == 1 && (QuestItemUI.TryGetProgressIfOnlyOneSubObjective(q, out _, out _)
                                    || (q.QuestData.Objectives[0].IsCompositeObjective && !q.QuestData.Objectives[0].HideCompositveObjectiveCount)),
                            "hiddenObjectiveCount", q.SubObjectiveProgress.Count(p => !p.ObjectiveData.IsCompositeObjective
                                && p.SubObjectiveData.ObfuscateSubobjectiveUntilCompleted && !p.IsFinished()))).ToArray())).ToArray()));
        }
        return DevContext.Object("nodes", tree.Walk().Select(w => DevContext.Object(
            "id", w.Id, "parent", w.Parent?.Id, "label", w.GetLabel(), "description", w.GetDescription(),
            "value", w.GetValue(), "speech", w.BuildSpeech(), "hidden", w.IsHidden(), "children", w.Children.Count)).ToArray(),
            "native", native);
    }
}
