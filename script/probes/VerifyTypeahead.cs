using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using InkboundAccess;
using InkboundAccess.Input;
using NodeUI;
using NodeUI.Widgets;
using UnityEngine.InputSystem;
using InputBinding = NodeUI.InputBinding;
using Tree = NodeUI.Widgets.Tree;
using Grid = NodeUI.Widgets.Grid;

// Game-thread UI only: no world handlers or desktop input; preserves preferences and prior focus.
public static class InkboundQuery
{
    const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static int Checks;
    static UIManager M => UIManager.Instance;
    static Type Settings => typeof(Plugin).Assembly.GetType("InkboundAccess.Screens.ModSettingsScreen");
    static void Check(bool value, string message) { if (!value) throw new Exception(message); Checks++; }
    static void Frame() { M.BeginTick(); M.EndTick(); M.BeginTick(); M.EndTick(); }
    static void Send(Key key)
    {
        foreach (bool down in new[] { true, false }) typeof(ModInput).GetMethod("InjectTransition", Static).Invoke(null, new object[] { key, down });
        Frame();
    }
    static void Type(string text)
    {
        var input = new CharInputEvent(); typeof(CharInputEvent).GetProperty("Text").GetSetMethod(true).Invoke(input, new object[] { text });
        M.DispatchChar(input); Frame();
    }
    static string Query()
    {
        var session = typeof(UIManager).GetProperty("TypeToFind", Instance).GetValue(M, null);
        return (string)session.GetType().GetProperty("Query", Instance).GetValue(session, null);
    }
    static void Focus(Widget widget) => M.SetFocus(widget, announce: false, exact: true);

    public static object Run()
    {
        Check((bool)typeof(Plugin).Assembly.GetType("InkboundAccess.Diagnostics.DebugTestMute").GetField("Muted", Static).GetValue(null), "Run a muted session");
        var previous = M.ActiveRoot; var focus = M.CaptureFocus(previous);
        Panel fixture = null; Slider master = null; double originalMaster = 0;
        try
        {
            Settings.GetMethod("Open", Static).Invoke(null, null); Frame(); var root = M.Get("modsettings"); var tree = (Tree)M.Get("modsettings:tree");
            Check(root != null && tree != null, "Real mod settings mounted");
            int unmounts = 0; root.OnUnmounted.Subscribe(e => unmounts++);
            Focus(tree.Children.First()); Type("obj son");
            Check(M.FocusedWidget.Id == "modsettings:tree:audio:sonar", "Abbreviated multi-word search selects real Object sonar category");
            Check(Query() == "obj son", "Search-driven ancestor expansion preserves query");
            Send(Key.DownArrow); Check(Query() == "obj son" && M.Get("modsettings") == root, "Persistent arrows preserve real settings root");
            Send(Key.Escape); Check(Query() == "" && M.Get("modsettings") == root, "Escape clears before closing settings");
            Type("master vol");
            master = (Slider)M.Get("modsettings:value:Mod audio:MasterVolume"); originalMaster = master.GetRawValue();
            Check(M.FocusedWidget == master, "Real slider found through word-prefix abbreviation");
            Send(originalMaster > 0 ? Key.LeftArrow : Key.RightArrow);
            Check(Query() == "", "Real value change clears typeahead");
            master.SetValue(originalMaster); master = null;
            Check(unmounts == 0, "Search never remounts settings");
            Send(Key.Escape); Check(M.Get("modsettings") == null, "Normal close after query cleared");

            fixture = new Panel("typeahead-fixture") { Layer = M.GetQueue().Select(w => w.GetLayer()).DefaultIfEmpty(0).Max() + 1, TrapInput = true };
            var list = fixture.Add(new ListWidget("typeahead-list"));
            var chateau = list.Add(new Button("typeahead-chateau") { Label = "Château" });
            var chinese = list.Add(new Button("typeahead-chinese") { Label = "中文" });
            var emoji = list.Add(new Button("typeahead-emoji") { Label = "😀" });
            var grid = fixture.Add(new Grid("typeahead-grid")); grid.AddColumn("Structural header"); grid.AddColumn("Other header");
            var a = new Button("typeahead-a") { Label = "Result A" }; var b = new Button("typeahead-b") { Label = "Result B" };
            grid.AddItem(0, 0, a); grid.AddItem(1, 0, b);
            var table = fixture.Add(new DataTable("typeahead-table"));
            table.SetColumns(new[] { new DataTableColumn { Key = "name", Header = "Name", GetCell = row => "value" },
                new DataTableColumn { Key = "number", Header = "Number", GetCell = row => "123" } });
            table.RowsProvider = () => new object[] { "First result", "Second result" }; table.RowKeyGetter = row => row; table.RowLabelGetter = row => (string)row; table.Rebuild();
            M.Add(fixture, announce: false, focusTarget: chateau);
            var readouts = new List<string>();
            M.Announced += readouts.Add;
            try
            {
                Type("chateau");
                Check(M.FocusedWidget == chateau, "Reference accent folding on Mono");
                Check(chateau.SearchPosition == (1, 1), "Only matching result is one of one");
                Check(readouts.Count == 1 && readouts[0].Contains(chateau.GetLabel()), "Search rereads the focused match exactly once");
                readouts.Clear();
                Send(Key.DownArrow);
                Check(readouts.Count == 1 && M.FocusedWidget == chateau, "Wrap rereads the only result once");
                Send(Key.Escape);
                Check(chateau.SearchPosition == null && chateau.GetVisiblePosition() == (1, 3), "Clearing restores ordinary position");
            }
            finally { M.Announced -= readouts.Add; }
            Type("中"); Check(M.FocusedWidget == chinese, "CJK matching on Mono"); Type("文"); Send(Key.Backspace);
            Check(Query() == "中", "CJK deletion preserves complete character"); Send(Key.Escape);
            Type("😀"); Check(M.FocusedWidget == emoji, "Supplementary Unicode match on Mono"); Send(Key.Backspace);
            Check(Query() == "", "Supplementary deletion clears complete scalar");
            Focus(a); Type("result"); Send(Key.DownArrow);
            Check(M.FocusedWidget == b, "Grid typeahead crosses columns");
            Check(grid.GetTypeToFindCandidates(true).Count() == 2, "Grid structural widgets omitted"); Send(Key.Escape);
            Focus(table.GetCell(2, 1)); Type("fir res");
            Check(M.FocusedWidget == table.GetCell(1, 1), "Table row provider preserves focused column");
            Check(table.GetTypeToFindCandidates(true).Count() == 2, "Table searches data rows only"); Send(Key.Escape);
            Focus(chateau); Type("c"); Focus(a); Check(Query() == "", "Leaving search owner clears query");
            return new Dictionary<string, object> { ["result"] = "PASS", ["checks"] = Checks };
        }
        finally
        {
            if (master != null) master.SetValue(originalMaster);
            if (M.Get("modsettings") != null) Settings.GetMethod("Close", Static).Invoke(null, null);
            if (fixture?.Manager == M) M.Remove(fixture.Id, destroy: true, announce: false);
            if (previous?.Manager == M && M.GetTop() == previous) M.RestoreFocus(previous, focus, announce: false);
        }
    }
}
