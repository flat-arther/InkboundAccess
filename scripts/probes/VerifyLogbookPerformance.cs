using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using InkboundAccess.Diagnostics;
using InkboundAccess.Input;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using UnityEngine;
using UnityEngine.InputSystem;

// Requires an open, interactable logbook. Changes browsing/filter state only.
// No claims, tracking changes, gameplay actions, desktop input or saved-run advancement.
public static class InkboundQuery
{
    private const BindingFlags PrivateStatic = BindingFlags.NonPublic | BindingFlags.Static;
    private const BindingFlags Fields = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
    private static int checks;
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
        checks++;
    }

    public static object Run()
    {
        var manager = UIManager.Instance;
        Check(manager.Get("logbook")?.IsEnabled() == true, "Open the logbook and wait for its animation first.");
        CheckLazyTree();
        var results = new List<object>();
        var visual = UnityEngine.Object.FindObjectOfType<LogbookScreenVisual>();
        var area = (CollectionInnerAreaUI)typeof(LogbookScreenVisual).GetField("collectionInnerAreaUI", Fields).GetValue(visual);
        var dropdown = (ArtemisDropdown)typeof(CollectionInnerAreaUI).GetField("modeFilterDropdown", Fields).GetValue(area);
        int originalMode = dropdown.CurrentOptionIndex;
        try
        {
            manager.SetFocus(manager.Get("logbook:tabs:tab:logbook:Collection"));
            foreach (int mode in new[] { 1, 0, 2, 3 })
            {
                foreach (var row in manager.Get("logbook:collection:tree").Children.OfType<TreeItem>()) row.Collapse(silent: true);
                dropdown.SetCurrentOption(mode);
                area.CheckFilterChanged(true);
                MarkCollectionDirty();
                var timer = Stopwatch.StartNew();
                TickAdapter();
                double buildMs = timer.Elapsed.TotalMilliseconds;
                var tree = (Tree)manager.Get("logbook:collection:tree");
                Check(tree.Parent.Id == "logbook:Collection", "Collection tree is wrapped in an extra panel.");
                Check(manager.Get("logbook:collection:search") == null, "Collection search box remains.");
                var rows = tree.Children.OfType<TreeItem>().ToArray();
                Check(rows.Length > 0, "Collection mode has no rows: " + mode);
                Check(rows.All(row => row.Children.Count == 0), "Collapsed children were built eagerly.");
                var native = (PlayerCollectionsWrapper)typeof(CollectionInnerAreaUI).GetField("currentPlayerCollectionsWrapper", Fields).GetValue(area);
                timer.Restart();
                for (int rowIndex = 0; rowIndex < rows.Length; rowIndex++)
                {
                    var row = rows[rowIndex];
                    Check(!string.IsNullOrWhiteSpace(row.GetDescription()), "Parent tooltip missing before expansion.");
                    Check(row.Children.Count == 0, "Reading tooltip materialized children.");
                    row.Expand(silent: true, skipAnnouncement: true);
                    Check(row.ChildrenProvider == null, "Expansion did not load children.");
                    Check(row.Walk().All(child => !child.Id.EndsWith(":description")), "Details remain a separate child instead of a tooltip.");
                    foreach (var child in row.Children)
                        Check(!string.IsNullOrWhiteSpace(child.GetLabel()) && !string.IsNullOrWhiteSpace(child.GetDescription()), "Child label/tooltip missing.");
                    if (mode == 0 || mode == 3)
                    {
                        var entry = native.abilityWrappers[rowIndex];
                        int count = mode == 0 ? entry.ascenionAbilityWrappers.Count : entry.augmentWrappers.Count;
                        Check(row.Children.Count == count, "Ascension/augment children differ from the native catalogue.");
                    }
                    if (mode == 3) Check(row.Children.All(child => child.Id.Contains(":augment:")), "Augments mode has unrelated children.");
                    if (mode == 1) Check(row.Children.All(child => child.Id.Contains(":set:") || child.Id.EndsWith(":lore")), "Vestige children must be sets/lore.");
                    if (mode == 2) Check(row.IsLeaf(), "Consumable should be a leaf with its details in the tooltip.");
                }
                double detailMs = timer.Elapsed.TotalMilliseconds;
                // A filter/data refresh must restore expansion and focus through replacement.
                var selected = rows.SelectMany(row => row.Children).FirstOrDefault() ?? rows[0];
                bool nested = selected.Parent is TreeItem;
                manager.SetFocus(selected);
                string focusId = manager.FocusedWidget.Id;
                MarkCollectionDirty();
                TickAdapter();
                Check(manager.FocusedWidget.Id == focusId, "Rebuilding lost detail focus.");
                if (nested) Check(manager.Get(focusId)?.Parent is TreeItem parent && parent.Expanded, "Rebuilding lost expansion.");
                Check(!string.IsNullOrWhiteSpace(manager.Get(focusId)?.GetDescription()), "Rebuilding lost tooltip.");
                results.Add(DevContext.Object("mode", ((CollectionInnerAreaUI.Mode)mode).ToString(),
                    "rows", rows.Length, "buildMs", Math.Round(buildMs, 2), "allTopLevelDetailsMs", Math.Round(detailMs, 2)));
            }
            CheckRepeat(manager);
            CheckQuests(manager);
            return DevContext.Object("checks", checks, "collection", results);
        }
        finally
        {
            ModInput.ResetState();
            dropdown.SetCurrentOption(originalMode);
            area.CheckFilterChanged(true);
            MarkCollectionDirty();
            TickAdapter();
            manager.SetFocus(manager.Get("logbook:tabs:tab:logbook:Collection"));
        }
    }

    private static Type Adapter => typeof(UIManager).Assembly.GetType("InkboundAccess.Screens.LogbookScreen");
    private static void TickAdapter() => Adapter.GetMethod("Tick", PrivateStatic).Invoke(null, null);
    private static void MarkCollectionDirty() => MarkDirty("Collection");
    private static void MarkDirty(string tab)
    {
        var dirty = Adapter.GetField("Dirty", PrivateStatic).GetValue(null);
        dirty.GetType().GetMethod("Add").Invoke(dirty, new object[] { Enum.Parse(typeof(LogbookScreenVisual).GetNestedType("Tab"), tab) });
    }

    private static void CheckLazyTree()
    {
        int calls = 0;
        var item = new TreeItem("logbook-test:lazy") { ChildrenProvider = () =>
        {
            calls++;
            if (calls == 1) throw new InvalidOperationException("Expected factory failure");
            return new[] { new TreeItem("logbook-test:child") { Label = "fixture" } };
        } };
        Check(!item.IsLeaf() && item.Children.Count == 0, "Deferred branch appears as a leaf.");
        try { item.Expand(silent: true); } catch (InvalidOperationException) { }
        Check(item.ChildrenProvider != null && item.Children.Count == 0, "Failed factory cannot retry.");
        Check(item.Expand(silent: true) && calls == 2, "Silent expansion did not load children.");
        item.Collapse(silent: true);
        item.Expand(silent: true);
        Check(calls == 2, "Repeated expansion reran the factory.");
        item.Destroy();
    }

    private static void CheckRepeat(UIManager manager)
    {
        manager.SetFocus(manager.Get("logbook:tabs:tab:logbook:Milestones"));
        MarkCollectionDirty();
        var inject = typeof(ModInput).GetMethod("InjectTransition", PrivateStatic);
        var held = (Dictionary<Key, double>)typeof(ModInput).GetField("_held", PrivateStatic).GetValue(null);
        // Expire the deadline inside dispatch, deterministically simulating a slow handler.
        using (ModInput.Input.Subscribe(e => { if (e.Key == Key.RightArrow && e.Phase == InputPhase.Press) held[e.Key] = Time.realtimeSinceStartupAsDouble - 1; }, int.MaxValue))
        {
            inject.Invoke(null, new object[] { Key.RightArrow, true });
            Check(manager.FocusedWidget.Id.EndsWith(":Collection"), "Right did not land on Collection.");
            ModInput.Tick();
            Check(manager.FocusedWidget.Id.EndsWith(":Collection"), "Expired press deadline caused an immediate repeat.");
            held[Key.RightArrow] = Time.realtimeSinceStartupAsDouble - 1;
            ModInput.Tick();
            Check(manager.FocusedWidget.Id.EndsWith(":VictoryBoard"), "Intentional held repeat did not navigate.");
            ModInput.Tick();
            Check(manager.FocusedWidget.Id.EndsWith(":VictoryBoard"), "Repeat handler left an overdue repeat deadline.");
            inject.Invoke(null, new object[] { Key.RightArrow, false });
            Check(!ModInput.IsPressed(Key.RightArrow), "Release left the key held.");
        }
    }

    private static void CheckQuests(UIManager manager)
    {
        manager.SetFocus(manager.Get("logbook:tabs:tab:logbook:Quests"));
        manager.Get("logbook:Quests").ClearChildren();
        MarkDirty("Quests");
        TickAdapter();
        var tree = (Tree)manager.Get("logbook:quests:tree");
        // Identical group/set headings can share a single branch (e.g. Daily Quests).
        var sets = tree.Walk().OfType<TreeItem>().Where(item => item.ChildrenProvider != null).ToArray();
        Check(sets.Length > 0, "Deferred quest set branches missing.");
        foreach (var set in sets)
        {
            set.Expand(silent: true, skipAnnouncement: true);
            Check(set.ChildrenProvider == null, "Quest set failed to materialize.");
        }
        Check(tree.Walk().Count() > 100, "Quest objectives and rewards disappeared.");
    }
}
