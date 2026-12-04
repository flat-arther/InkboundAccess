using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using InkboundAccess.Diagnostics;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using ShinyShoe.Ares.Networking;

// Requires a ready logbook. Detached/isolated widgets; no network, claims or desktop input.
public static class InkboundQuery
{
    const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;
    const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;
    static readonly Type Adapter = typeof(UIManager).Assembly.GetType("InkboundAccess.Screens.LogbookScreen");
    static int checks;
    static FieldInfo Field(string name) => Adapter.GetField(name, Static);
    static object Call(string name, params object[] args) => Adapter.GetMethod(name, Static).Invoke(null, args);
    static void Check(bool value, string message)
    {
        if (!value) throw new Exception(message);
        checks++;
    }
    static object[] Rows(DataTable table) => table.Children.OfType<DataTableRow>().Where(r => r.Row != null).Select(r => r.Row).ToArray();
    static int Compare(object a, object b) => a is IComparable && a.GetType() == b.GetType()
        ? ((IComparable)a).CompareTo(b) : string.CompareOrdinal(a.ToString(), b.ToString());
    static void CheckOrder(DataTable table, DataTableColumn column, bool ascending)
    {
        var values = Rows(table).Select(column.SortKey).ToArray();
        bool missing = false;
        object previous = null;
        foreach (var value in values)
        {
            if (value == null) { missing = true; continue; }
            Check(!missing, "Unloaded/blank row precedes a known sort value");
            if (previous != null) Check(ascending ? Compare(previous, value) <= 0 : Compare(previous, value) >= 0,
                "Incorrect order: " + column.Key);
            previous = value;
        }
    }
    static void CheckSorts(DataTable table)
    {
        table.SetDefaultSort(null, false);
        table.Rebuild();
        var original = Rows(table).Select(table.RowKeyGetter).ToArray();
        foreach (var column in table.Columns)
        {
            Check(column.SortKey != null, "Column not sortable: " + column.Key);
            int index = table.GetColumnIndex(column.Key);
            Check(table.GetHeader(index).Activate(), "Header cannot sort");
            CheckOrder(table, column, false);
            Check(table.GetHeader(index).Activate(), "Header cannot reverse sort");
            CheckOrder(table, column, true);
            Check(table.GetHeader(index).Activate(), "Header cannot restore natural order");
            Check(original.SequenceEqual(Rows(table).Select(table.RowKeyGetter)), "Natural order changed");
        }
    }
    public static object Run()
    {
        Check(UIManager.Instance.Get("logbook")?.IsEnabled() == true && (bool)Adapter.GetProperty("Ready", Static).GetValue(null, null), "Open a ready logbook first");
        var previousRoot = Field("_root").GetValue(null);
        var root = new Panel("logbook-table-fixture");
        var fixture = new UIManager();
        var visual = (LogbookScreenVisual)Field("_visual").GetValue(null);
        var area = (LeaderboardInnerAreaUI)typeof(LogbookScreenVisual).GetField("leaderboardInnerAreaUI", Instance).GetValue(visual);
        var received = typeof(LeaderboardInnerAreaUI).GetField("hasReceivedFirstSet", Instance);
        bool wasReceived = (bool)received.GetValue(area);
        var names = new[] { "_leaderCount", "_leaderPageSize", "_leaderRequest", "_leaderError" };
        var saved = names.ToDictionary(n => n, n => Field(n).GetValue(null));
        var pages = (Dictionary<int, DailyChallengeLeaderboardWrapper>)Field("LeaderPages").GetValue(null);
        var savedPages = pages.ToArray();
        var syncs = (List<Action>)Field("SyncFilters").GetValue(null);
        int syncCount = syncs.Count;
        int milestones = 0, objectives = 0;
        try
        {
            Field("_root").SetValue(null, root);
            var milestonePage = root.Add(new TabPage("fixture:milestones"));
            Call("BuildMilestones", milestonePage);
            var milestoneTable = milestonePage.Children.OfType<DataTable>().SingleOrDefault();
            if (milestoneTable != null)
            {
                CheckSorts(milestoneTable);
                milestones = milestoneTable.RowCount;
                foreach (var row in Rows(milestoneTable))
                {
                    var fraction = row.GetType().GetField("ProgressFraction", Instance).GetValue(row);
                    Check(fraction == null || fraction is double && (double)fraction >= 0 && (double)fraction <= 1, "Progress not a numeric ratio");
                }
            }
            var victoryPage = root.Add(new TabPage("fixture:victory"));
            Call("BuildVictory", victoryPage);
            var tree = (Tree)victoryPage.Children[0];
            var quests = ((IEnumerable<ActiveQuestInfo>)Call("VictoryQuests")).ToArray();
            Check(tree.Children.Count == 2, "Missing completion categories");
            foreach (bool complete in new[] { true, false })
            {
                var group = tree.Children.Single(g => g.Id.EndsWith(complete ? ":complete" : ":incomplete"));
                var expected = quests.Where(q => q.IsComplete == complete).Select(q => q.QuestData.Guid).ToArray();
                Check(group.Children.Count == expected.Length, "Wrong category count");
                foreach (var guid in expected) Check(group.Children.Count(w => w.Id.EndsWith(":" + guid)) == 1, "Missing/duplicate objective");
            }
            objectives = quests.Length;
            var rewards = (DataTable)victoryPage.Children[1];
            Check(rewards.Columns.Select(c => c.Key).SequenceEqual(new[] { "name", "state", "threshold" }), "Reward column order");
            CheckSorts(rewards);
            foreach (var row in rewards.Children.OfType<DataTableRow>().Where(r => r.Row != null))
                Check(row.IsEnabled() == (!(bool)Field("_pending").GetValue(null) && (bool)Call("VictoryClaimable", row.Row)), "Sort lost reward enabled predicate");

            pages.Clear();
            pages[0] = new DailyChallengeLeaderboardWrapper { currentPage = 0, leaderboardEntries = new[] {
                new DailyChallengeLeaderboardEntry { rank = 1, score = 10, durationSeconds = 100, partyMemberCharacterDisplayNames = new[] { "Zed", "Partner" } },
                new DailyChallengeLeaderboardEntry { rank = 2, score = 2, durationSeconds = 20, partyMemberCharacterDisplayNames = new[] { "Alice" } } } };
            pages[2] = new DailyChallengeLeaderboardWrapper { currentPage = 2, leaderboardEntries = new[] {
                new DailyChallengeLeaderboardEntry { rank = 5, score = 100, durationSeconds = 3, partyMemberCharacterDisplayNames = new[] { "Bob" } } } };
            Field("_leaderCount").SetValue(null, 5);
            Field("_leaderPageSize").SetValue(null, 2);
            Field("_leaderRequest").SetValue(null, -1);
            Field("_leaderError").SetValue(null, false);
            received.SetValue(area, true);
            var leaderPage = root.Add(new TabPage("fixture:leaderboard"));
            Call("BuildLeaderboard", leaderPage);
            var filters = leaderPage.Children[0];
            var table = (DataTable)leaderPage.Children[1];
            var status = leaderPage.Children[2];
            Check(leaderPage.Children.Count == 3 && table.Parent == filters.Parent && status.Parent == filters.Parent, "Leaderboard has nested results");
            Check(status.IsLocallyHidden(), "Empty status list visible");
            Check(table.GetCell(1, 1).GetLabel() == "Zed\nPartner", "Players column lost party names");
            CheckSorts(table);
            Field("_leaderRequest").SetValue(null, 1);
            Check(!status.IsLocallyHidden(), "Loading status hidden");
            Field("_leaderRequest").SetValue(null, -1);
            Field("_leaderError").SetValue(null, true);
            Check(!status.IsLocallyHidden() && !status.Children[1].IsLocallyHidden(), "Error/retry hidden");
            Field("_leaderError").SetValue(null, false);
            Field("_leaderCount").SetValue(null, 0);
            Check(!status.IsLocallyHidden(), "No-results status hidden");
            Field("_leaderCount").SetValue(null, 5);
            root.RemoveChild(milestonePage, destroy: true);
            root.RemoveChild(victoryPage, destroy: true);
            fixture.Add(root, announce: false);
            fixture.SetFocus(table.GetHeader(2), announce: false);
            table.CycleSort("score");
            table.CycleSort("score");
            string focusedKey = fixture.FocusedWidget.EffectiveFocusKey;
            pages[1] = new DailyChallengeLeaderboardWrapper { currentPage = 1, leaderboardEntries = new[] {
                new DailyChallengeLeaderboardEntry { rank = 3, score = 3, durationSeconds = 50, partyMemberCharacterDisplayNames = new[] { "C" } },
                new DailyChallengeLeaderboardEntry { rank = 4, score = 4, durationSeconds = 40, partyMemberCharacterDisplayNames = new[] { "D" } } } };
            Call("BuildLeaderboard", leaderPage);
            table = (DataTable)leaderPage.Children[1];
            Check(table.SortColumnKey == "score" && table.SortAscending, "Refresh lost sorting");
            CheckOrder(table, table.Columns[2], true);
            Check(fixture.FocusedWidget.EffectiveFocusKey == focusedKey, "Refresh lost header focus");
            Check(leaderPage.Children[0] == filters, "Refresh replaced filters");
            return DevContext.Object("checks", checks, "milestoneRows", milestones, "victoryObjectives", objectives, "leaderboardFixtureRows", 5);
        }
        finally
        {
            root.Destroy(); fixture.Destroy();
            Field("_root").SetValue(null, previousRoot);
            foreach (var name in names) Field(name).SetValue(null, saved[name]);
            pages.Clear(); foreach (var entry in savedPages) pages.Add(entry.Key, entry.Value);
            received.SetValue(area, wasReceived);
            syncs.RemoveRange(syncCount, syncs.Count - syncCount);
        }
    }
}
