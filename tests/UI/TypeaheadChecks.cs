using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using BepInEx.Logging;
using InkboundAccess;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using NodeUI;
using NodeUI.Widgets;
using UnityEngine.InputSystem;
using InputBinding = NodeUI.InputBinding;

public static class TypeaheadChecks
{
    const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
    const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    static int Checks;
    static void Check(bool value, string message) { if (!value) throw new Exception(message); Checks++; }
    static void Set(object input, string name, object value) => input.GetType().GetProperty(name).GetSetMethod(true).Invoke(input, new[] { value });
    static void Send(UIManager manager, Key key)
    {
        foreach (var phase in new[] { InputPhase.Press, InputPhase.Release })
        {
            var input = new KeyboardInput(); Set(input, "Key", key); Set(input, "Phase", phase); manager.Dispatch(input);
        }
    }
    static void Type(UIManager manager, string text)
    {
        var input = new CharInputEvent(); Set(input, "Text", text); manager.DispatchChar(input);
    }
    static string Query(UIManager manager)
    {
        var session = typeof(UIManager).GetProperty("TypeToFind", Instance).GetValue(manager, null);
        return (string)session.GetType().GetProperty("Query", Instance).GetValue(session, null);
    }
    static Button Item(Container parent, string id, string label, string tooltip = null) => parent.Add(new Button(id) { Label = label, Description = tooltip ?? "" });
    static void Focus(UIManager manager, Widget widget) => manager.SetFocus(widget, announce: false, exact: true);
    static string[] Labels(Container root, string text, Widget anchor = null) => TypeaheadSearch.FindResults(root, text, anchor ?? root).Select(r => r.Candidate.Label).ToArray();

    public static string Run(string repository)
    {
        typeof(Plugin).GetField("Log", Static).SetValue(null, new ManualLogSource("TypeaheadChecks"));
        var tables = (Dictionary<string, Dictionary<string, string>>)typeof(LocalizationManager).GetField("_fallbackTables", Static).GetValue(null);
        tables["ui"] = ((Dictionary<string, object>)Json.Parse(File.ReadAllText(Path.Combine(repository, "assets/locale/en-US/ui.json")))).ToDictionary(p => p.Key, p => (string)p.Value);
        Message.LocalizationResolver = LocalizationManager.Get;
        typeof(Plugin).Assembly.GetType("InkboundAccess.UI.NodeAdapter").GetMethod("Initialize",
            BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
        Matching(); Ranking(); Session(); GridAndTable(); ImeSearch();
        return "PASS: " + Checks + " complete typeahead matcher, ranking, provider, Unicode and lifecycle checks; no Unity or speech.";
    }

    static void ImeSearch()
    {
        var manager = new UIManager();
        var root = new Panel("ime");
        var list = root.Add(new ListWidget("ime:list"));
        var first = Item(list, "ime:first", "Start");
        var partial = Item(list, "ime:partial", "\u65E5");
        var match = Item(list, "ime:match", "\u65E5\u672C");
        var editor = list.Add(new EditBox("ime:edit") { AlwaysEdit = true });
        var reader = list.Add(new EditBox("ime:reader") { AlwaysEdit = true, ReadOnly = true });
        manager.Add(root, announce: false, focusTarget: first);
        Func<string, bool> Target() => (Func<string, bool>)typeof(UIManager)
            .GetMethod("ImeTargetForFocus", Instance).Invoke(manager, null);

        var compose = Target();
        Check(compose?.Target == list, "Search accepts IME before there is a query");
        Check(compose("\u306B") && manager.FocusedWidget == first && Query(manager) == "",
            "Preedit leaves the query and focus alone");
        compose("");
        Check(manager.FocusedWidget == first && Query(manager) == "", "Cancellation does not search");
        int partialVisits = 0;
        partial.OnFocus.Subscribe(e => partialVisits++);
        compose("\u65E5\u672C");
        compose("");
        Type(manager, "\u65E5\u672C");
        Check(manager.FocusedWidget == match && Query(manager) == "\u65E5\u672C" && partialVisits == 0,
            "The committed text searches once, with no intermediate result");
        Check(Target() == compose, "Moving between results retains the same IME owner");
        Focus(manager, editor);
        Check(Target()?.Target == editor, "An active editor takes precedence over its search scope");
        Focus(manager, reader);
        Check(Target() == null, "A read-only reader does not start composition in its parent scope");
        manager.Destroy();
    }

    static void Matching()
    {
        var cases = new[] {
            ("Health remaining", "health ", SearchMatchTier.StartWholeWord, 1),
            ("Health", "hea", SearchMatchTier.StartPrefix, 1),
            ("Max health remaining", "health ", SearchMatchTier.WholeWord, 5),
            ("Max health", "hea", SearchMatchTier.Prefix, 5),
            ("Unhealthy", "heal", SearchMatchTier.Substring, 3),
            ("Global master volume", "g m v", SearchMatchTier.WordPrefixAbbreviation, 1),
            ("Global master volume", "m v", SearchMatchTier.WordPrefixAbbreviation, 8),
            ("maximum-health", "m h", SearchMatchTier.WordPrefixAbbreviation, 1),
            ("界 healing", "hea", SearchMatchTier.Prefix, 5),
            ("éx healing", "hea", SearchMatchTier.Prefix, 4),
        };
        foreach (var test in cases)
        {
            var result = TypeaheadSearch.MatchSearchText(test.Item1, test.Item2);
            Check(result != null && result.Tier == test.Item3 && result.MatchPosition == test.Item4, "Reference match tier/position: " + test.Item1 + "/" + test.Item2);
            Check(result.TextLength == Encoding.UTF8.GetByteCount(test.Item1), "Reference UTF-8 text length");
        }
        Check(TypeaheadSearch.MatchSearchText("Global master volume", "g v") == null, "Abbreviations require consecutive words");
        Check(TypeaheadSearch.MatchSearchText("Health", "health").Tier == SearchMatchTier.StartPrefix, "Preserve reference whole-word end-boundary convention");
        Check(TypeaheadSearch.MatchSearchText("", "h") == null && TypeaheadSearch.MatchSearchText("Health", "") == null, "Empty input");
        Check(TypeaheadSearch.FoldText("Château Łódź İSTANBUL ȘȚ") == "chateau lodz istanbul st", "Reference Latin folding map");
        Check(TypeaheadSearch.FoldText("中文😀 Ωω e\u0301") == "中文😀 Ωω e\u0301", "Preserve other scripts and combining code points");
        foreach (char c in "0123456789 \"'/\\<>|?*:;.,()[]{}+=%`~!@#$^&_-\t\n")
            Check(!TypeaheadSearch.IsValidSearchStartCharacter(c.ToString()), "Reject reference invalid start: " + (int)c);
        foreach (string text in new[] { "a", "Z", "中", "é", "😀", "١", "。" })
            Check(TypeaheadSearch.IsValidSearchStartCharacter(text), "Accept reference international start: " + text);
    }

    static void Ranking()
    {
        var root = new Tree("rank");
        Item(root, "length-long", "Healer"); Item(root, "length-short", "Heal");
        Check(Labels(root, "hea").SequenceEqual(new[] { "Heal", "Healer" }), "Text length tie-break");
        root = new Tree("position");
        Item(root, "later", "Some healing"); Item(root, "earlier", "The healing");
        Check(Labels(root, "heal").First() == "The healing", "Match position tie-break");
        root = new Tree("tiers");
        Item(root, "abbreviation", "High energy amplifier"); Item(root, "substring", "Wheat");
        Item(root, "word-prefix", "Max health"); Item(root, "first-prefix", "Health");
        Check(Labels(root, "hea").SequenceEqual(new[] { "Health", "Max health", "Wheat" }), "Tiers order every matching label");
        Check(Labels(root, "h e a").Single() == "High energy amplifier", "Word-prefix abbreviation pipeline");
        var near = root.Add(new Item("near") { Label = "Nearby group" });
        var tooltip = Item(near, "tooltip", "Tooltip item", "health");
        var ranked = TypeaheadSearch.FindResults(root, "health", tooltip);
        Check(ranked.Last().Candidate.Widget == tooltip && ranked.Last().SourceRank == 1, "All label hits precede closer tooltip hits");
        Check(!TypeaheadSearch.FindResults(root, "health", root, false).Any(r => r.SourceRank == 1), "Provider include-tooltips contract");
        root.TypeToFindCandidateProvider = include => new[] {
            new SearchCandidate(tooltip, "Same", 9), new SearchCandidate(near, "Same", 2) };
        Check(TypeaheadSearch.FindResults(root, "same", root).First().Candidate.Widget == near, "Breadth-first index is final tie-break");
        Check(TypeaheadSearch.CollectCandidates(new ListWidget(), 2).Count() == 0, "Empty candidates");
        var depth = new ListWidget("depth"); var one = depth.Add(new Item("one"));
        var two = one.Add(new Item("two")); var three = two.Add(new Item("three"));
        var four = Item(three, "four", "Depth target");
        Check(!TypeaheadSearch.FindResults(depth, "target").Any(), "List default depth two");
        depth.SearchDepth = 3;
        Check(TypeaheadSearch.FindResults(depth, "target").Single().Candidate.Widget == four, "Per-widget depth override searches closed descendants");
        three.Hidden = true;
        Check(!TypeaheadSearch.FindResults(depth, "target").Any(), "Own hidden subtree excluded");
        var dropdown = depth.Add(new Dropdown("closed", new[] { new DropdownOption { Id = "x", Label = "Closed option target" } }));
        Check(!TypeaheadSearch.FindResults(depth, "option target").Any(), "Closed dropdown options stay ineligible");
        var tabs = depth.Add(new TabControl("tabs")); tabs.AddPage("First").Add(new Button("active") { Label = "Active target" });
        tabs.AddPage("Second").Add(new Button("inactive") { Label = "Inactive target" });
        depth.SearchDepth = 8;
        Check(TypeaheadSearch.FindResults(depth, "Inactive").Count == 0, "Inactive tab page excluded");
    }

    static void Session()
    {
        var manager = new UIManager(); var root = new Panel("session"); var tree = root.Add(new Tree("search-tree"));
        var near = tree.Add(new Item("near") { Label = "Near" });
        var origin = Item(near, "origin", "Origin"); origin.FocusKey = "origin-key";
        var nearMatch = Item(near, "near-match", "Healing long");
        var far = tree.Add(new Item("far") { Label = "Far" }); var farMatch = Item(far, "far-match", "Heal");
        var outside = root.Add(new Button("outside") { Label = "Outside" }); manager.Add(root, announce: false);
        Focus(manager, outside);
        foreach (var key in new[] { Key.Backspace, Key.Escape })
        {
            var input = new KeyboardInput(); Set(input, "Key", key); Set(input, "Phase", InputPhase.Press);
            manager.Dispatch(input);
            Check(!(bool)typeof(KeyboardInput).GetField("_speechSilenced", Instance).GetValue(input),
                "Inactive search leaves unbound " + key + " speech uninterrupted");
        }
        Focus(manager, origin); Type(manager, "h");
        Check(manager.FocusedWidget == nearMatch, "Focus proximity outranks match length");
        Send(manager, Key.DownArrow); Check(manager.FocusedWidget == farMatch, "Farther match remains reachable");
        Type(manager, "e"); Check(manager.FocusedWidget == nearMatch && Query(manager) == "he", "Query anchor stays fixed as focus moves");
        int wraps = 0; tree.OnNavigationWrap.Subscribe(e => wraps++);
        Send(manager, Key.UpArrow); Check(manager.FocusedWidget == farMatch && wraps == 1, "Reverse result wrap event");
        Send(manager, Key.DownArrow); Check(manager.FocusedWidget == nearMatch && wraps == 2, "Forward result wrap event");
        var replacement = new Button("new-origin") { Label = "Origin", FocusKey = "origin-key" };
        manager.Batch(() => { near.RemoveChild(origin, destroy: true); near.Add(replacement, 0); });
        Check(Query(manager) == "he", "Refresh retains query and resolves anchor by stable key");
        Send(manager, Key.DownArrow); Type(manager, "a");
        Check(manager.FocusedWidget == nearMatch, "Refresh retains original anchoring");
        Focus(manager, outside); Check(Query(manager) == "", "Leaving owner clears query");
        Focus(manager, nearMatch); Type(manager, "h"); Send(manager, Key.Enter);
        Check(Query(manager) == "", "Activation clears query before deferred callback");
        var check = near.Add(new Checkbox("checkbox") { Label = "Healing checkbox" });
        Focus(manager, check); Type(manager, "h"); check.SetChecked(true);
        Check(Query(manager) == "", "Value change clears query");
        var menu = near.Add(new Item("submenu") { ExpansionMode = ExpansionMode.Submenu, Label = "Healing menu" }); Item(menu, "menu-item", "Entry");
        Focus(manager, menu); Type(manager, "h"); menu.Expand(); Check(Query(manager) == "", "Submenu expansion clears query");
        Type(manager, "h"); menu.Collapse(); Check(Query(manager) == "", "Submenu collapse clears query");
        var choice = near.Add(new Dropdown("choice", new[] { new DropdownOption { Id = "a", Label = "Alpha" } }) { Label = "Healing choice" });
        Focus(manager, choice); Type(manager, "h"); choice.Open(); Check(Query(manager) == "", "Dropdown opening clears query"); choice.Close();
        Focus(manager, origin = replacement); Type(manager, "中"); Type(manager, "中");
        Check(Query(manager) == "中中", "Multibyte repeat appends rather than cycling");
        Send(manager, Key.Backspace); Check(Query(manager) == "中", "Backspace removes full Unicode character");
        Send(manager, Key.Escape); Check(Query(manager) == "", "Explicit manual clearing");
        int leafCloses = 0, leafDeletes = 0;
        nearMatch.Bind(new InputBinding { Id = "LeafClose", Key = Key.Escape, Action = e => { e.Prevent(); leafCloses++; } });
        nearMatch.Bind(new InputBinding { Id = "LeafDelete", Key = Key.Backspace, Action = e => { e.Prevent(); leafDeletes++; } });
        Focus(manager, nearMatch); Type(manager, "he"); Send(manager, Key.Backspace);
        Check(Query(manager) == "h" && leafDeletes == 0, "Search editing precedes a leaf Backspace action");
        Send(manager, Key.Escape); Check(Query(manager) == "" && leafCloses == 0, "Search clearing precedes a leaf close action");
        Send(manager, Key.Escape); Check(leafCloses == 1, "Next Escape reaches leaf close action");
        nearMatch.Unbind("LeafClose"); nearMatch.Unbind("LeafDelete");
        var editor = near.Add(new EditBox("search-editor") { Label = "Editable" }); editor.SetText("abc");
        Focus(manager, editor); Type(manager, "edit"); editor.BeginEdit(silent: true); Send(manager, Key.Backspace);
        Check(editor.GetValue().Contains("ab") && Query(manager) == "", "Active text editing keeps Backspace and clears search on text change");
        editor.Cancel(); Focus(manager, replacement);
        Type(manager, "😀"); Type(manager, "x"); Send(manager, Key.Backspace); Check(Query(manager) == "😀", "Supplementary character intact after editing");
        Send(manager, Key.Backspace); Check(Query(manager) == "", "Supplementary character deleted as one scalar");
        Type(manager, "1"); Check(Query(manager) == "", "ASCII digits do not start typeahead");
        Type(manager, "h"); for (int i = 0; i < 200; i++) { manager.BeginTick(); manager.EndTick(); }
        Check(Query(manager) == "h", "No timeout in fixed persistent mode");
        manager.Remove(root.Id, destroy: true, announce: false); Check(Query(manager) == "", "Unmount clears owner/query");
        var again = new Panel("session"); again.Add(new Tree("search-tree")); manager.Add(again, announce: false);
        Check(Query(manager) == "", "Replacement IDs cannot inherit stale session");
    }

    static void GridAndTable()
    {
        var manager = new UIManager(); var root = new Panel("custom"); var grid = root.Add(new Grid("grid"));
        grid.AddColumn("Header match"); grid.AddColumn("Other header");
        var first = new Button("grid-first") { Label = "Match A" }; var second = new Button("grid-second") { Label = "Match B" };
        grid.AddItem(0, 0, first); grid.AddItem(1, 0, second); manager.Add(root, announce: false); Focus(manager, first);
        Check(grid.GetTypeToFindCandidates(true).Count() == 2 && TypeaheadSearch.FindResults(grid, "Header").Count == 0, "Grid provider excludes structural headers/tiers");
        Type(manager, "match"); Send(manager, Key.DownArrow);
        Check(manager.FocusedWidget == second, "Grid result navigation crosses columns"); Send(manager, Key.Escape);
        var table = root.Add(new DataTable("table"));
        table.SetColumns(new[] {
            new DataTableColumn { Key = "name", Header = "Name header", GetCell = row => "Cell " + row, GetDescription = row => "Tooltip only" },
            new DataTableColumn { Key = "number", Header = "Number header", GetCell = row => "123", GetDescription = row => "Tooltip only" } });
        table.RowsProvider = () => new object[] { "Alpha row", "Beta row" }; table.RowKeyGetter = row => row; table.RowLabelGetter = row => (string)row; table.Rebuild();
        Focus(manager, table.GetCell(2, 1));
        Check(table.GetTypeToFindCandidates(true).Count() == 2, "One table candidate per data row");
        Check(TypeaheadSearch.FindResults(table, "header").Count == 0 && TypeaheadSearch.FindResults(table, "Tooltip only").Count == 0, "Table excludes headers and tooltips");
        Type(manager, "alp"); Check(manager.FocusedWidget == table.GetCell(1, 1), "Table search uses row label and preserves focused column");
        Send(manager, Key.Escape); Type(manager, "b"); Check(manager.FocusedWidget == table.GetCell(2, 1), "Table result navigation uses current column");
        Send(manager, Key.Escape);
        var child = table.GetCell(2, 1).AddChild(new Button("nested") { Label = "Nested" }); Focus(manager, child); Type(manager, "b"); Focus(manager, child);
        int wraps = 0; table.OnNavigationWrap.Subscribe(e => wraps++); Send(manager, Key.DownArrow);
        Check(manager.FocusedWidget == table.GetCell(2, 1) && wraps == 1, "Result navigation resolves focused descendant to candidate ancestor");
        Send(manager, Key.Escape);
        grid.TypeToFindCandidateProvider = include => new[] { new SearchCandidate(second, "Custom alias", 1, include ? "Custom tooltip" : "") };
        Focus(manager, first); Type(manager, "alias"); Check(manager.FocusedWidget == second, "Custom candidate provider is used by live session");
    }
}
