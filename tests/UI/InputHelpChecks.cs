using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx.Logging;
using InkboundAccess;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using UnityEngine.InputSystem;
using InputBinding = InkboundAccess.Input.InputBinding;

// Runs against the installed input binding help and widgets without Unity, desktop input or speech.
public static class InputHelpChecks
{
    const BindingFlags Any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    static readonly Assembly Mod = typeof(Plugin).Assembly;
    static readonly Type List = Mod.GetType("InkboundAccess.Screens.InputHelpScreen");
    static readonly Type Overlay = Mod.GetType("InkboundAccess.Screens.HelpOverlay");
    static readonly Type Help = Mod.GetType("InkboundAccess.UI.InputHelp");
    static readonly Type Lifecycle = Mod.GetType("InkboundAccess.Screens.ScreenLifecycle");
    static int checks;

    static void Check(bool value, string message) { if (!value) throw new Exception(message); checks++; }
    static object Call(Type type, string name, params object[] args) => type.GetMethod(name, Any).Invoke(null, args);
    static object Get(object target, string name) =>
        target.GetType().GetField(name, Any)?.GetValue(target) ?? target.GetType().GetProperty(name, Any)?.GetValue(target, null);
    static List<object> Collect(UIManager manager) => ((IEnumerable)Call(Help, "Collect", manager)).Cast<object>().ToList();
    static object Find(UIManager manager, InputScope owner, string id) =>
        Collect(manager).Find(s => Get(s, "Owner") == owner && (string)Get(s, "ActionId") == id);
    static void Focus(UIManager manager, Widget widget) => manager.SetFocus(widget, announce: false, exact: true);

    static void Press(UIManager manager, Key key, bool ctrl = false, bool shift = false)
    {
        foreach (var phase in new[] { InputPhase.Press, InputPhase.Release })
        {
            var input = new InputEvent();
            void Set(string name, object value) => typeof(InputEvent).GetProperty(name).GetSetMethod(true).Invoke(input, new[] { value });
            Set("Key", key); Set("Ctrl", ctrl); Set("Shift", shift); Set("Phase", phase);
            manager.Dispatch(input);
        }
        Frames(manager);
    }

    static void Frames(UIManager manager)
    {
        for (int i = 0; i < 3; i++) { Call(Lifecycle, "Tick"); manager.EndTick(); manager.BeginTick(); }
    }

    static void Type(UIManager manager, string text)
    {
        var input = new CharInputEvent();
        typeof(CharInputEvent).GetProperty("Text").GetSetMethod(true).Invoke(input, new object[] { text });
        manager.DispatchChar(input);
    }

    static string Query(UIManager manager)
    {
        var session = typeof(UIManager).GetProperty("TypeToFind", Any).GetValue(manager, null);
        return (string)session.GetType().GetProperty("Query", Any).GetValue(session, null);
    }

    static InputBinding Binding(string id, Key key, Action action = null) =>
        new InputBinding { Id = id, Key = key, Description = id, Action = e => { e.Prevent(); action?.Invoke(); } };

    static void Set(InputBinding binding, string name, object value) => typeof(InputBinding).GetField(name).SetValue(binding, value);

    public static string Run(string repository)
    {
        typeof(Plugin).GetField("Log", Any).SetValue(null, new ManualLogSource("InputHelpChecks"));
        var tables = (Dictionary<string, Dictionary<string, string>>)typeof(LocalizationManager).GetField("_fallbackTables", Any).GetValue(null);
        tables["ui"] = Directory.GetFiles(Path.Combine(repository, "assets/locale/en-US"), "*.json")
            .SelectMany(path => (Dictionary<string, object>)Json.Parse(File.ReadAllText(path)))
            .ToDictionary(p => p.Key, p => (string)p.Value);
        Message.LocalizationResolver = LocalizationManager.Get;
        Check(Loc.T("assist.move", new { position = "1.1, -0.8" }) == "Move 1.1, -0.8",
            "Movement offer reads coordinates without movement totals");
        var assist = Mod.GetType("InkboundAccess.Combat.AssistedCast", true);
        string Predicted(bool hasTargets) => ((Message)Call(assist, "TargetReadout", hasTargets)).Resolve();
        Check(Predicted(false) == "No targets after moving", "Empty assisted cast is explicit");
        Check(string.IsNullOrEmpty(Predicted(true)), "Movement offer omits the predicted target list");
        string Here(bool valid, bool targets) =>
            ((Message)Call(assist, "CastHereHint", valid, targets)).Resolve();
        string Move() => ((Message)Call(assist, "MoveHint")).Resolve();
        ModInput.RegisterGameAction(Binding("WorldConfirm", Key.Enter));
        ModInput.RegisterGameAction(new InputBinding { Id = "CastFromHere", Key = Key.Enter, Shift = true,
            Description = "test", Action = e => e.Prevent() });
        Check(Move() == "Enter to move", "Movement prompt uses the confirm action");
        Check(Here(true, true) == "Shift+Enter to cast from here", "Valid current cast has a target");
        Check(string.IsNullOrEmpty(Here(true, false)), "No cast hint for an empty line");
        Check(string.IsNullOrEmpty(Here(false, true)), "No cast hint for invalid range");
        Check(string.IsNullOrEmpty(Here(false, false)), "No cast hint for invalid empty aim");
        ModInput.RegisterGameAction(Binding("WorldConfirm", Key.Home));
        ModInput.RegisterGameAction(Binding("CastFromHere", Key.End));
        Check(Move() == "Home to move" && Here(true, true) == "End to cast from here",
            "Both assisted movement hints read the current bindings");
        ModInput.UnregisterGameAction("WorldConfirm");
        ModInput.UnregisterGameAction("CastFromHere");
        GlobalSilence();
        Collection();
        FocusHelp();
        var manager = new UIManager();
        Call(List, "Initialize");
        Running(manager);
        Returning(manager);
        Owners(manager);
        TopicReader();
        LinkFeedback();
        Text(repository);
        return "PASS: " + checks + " input help, topic reader, activation and focus return checks; no Unity or speech.";
    }

    static void GlobalSilence()
    {
        bool Silenced(Key key, InputPhase phase, bool repeat = false)
        {
            var input = new InputEvent();
            typeof(InputEvent).GetProperty("Key").SetValue(input, key);
            typeof(InputEvent).GetProperty("Phase").SetValue(input, phase);
            typeof(InputEvent).GetProperty("IsRepeat").SetValue(input, repeat);
            Call(typeof(ModInput), "Dispatch", input);
            return (bool)Get(input, "_speechSilenced");
        }
        foreach (var key in new[] { Key.LeftCtrl, Key.RightCtrl })
        {
            Check(Silenced(key, InputPhase.Press), key + " stops speech without a focused widget");
            Check(!Silenced(key, InputPhase.Press, true), key + " repeat leaves speech alone");
            Check(!Silenced(key, InputPhase.Release), key + " release leaves speech alone");
        }
        Check(!Silenced(Key.LeftShift, InputPhase.Press), "Shift leaves speech alone");
    }

    // Inspect the installed game's actual link branches without opening an external window.
    static void LinkFeedback()
    {
        var links = Mod.GetType("InkboundAccess.Screens.ExternalLinks");
        var targets = ((IEnumerable<MethodBase>)Call(links, "TargetMethods")).ToArray();
        Check(targets.Length == 3, "Discord, DLC and verification callbacks");
        var read = System.Type.GetType("HarmonyLib.PatchProcessor, 0Harmony", true).GetMethod("GetOriginalInstructions",
            new[] { typeof(MethodBase), typeof(System.Reflection.Emit.ILGenerator) });
        foreach (var target in targets)
        {
            var original = (IList)read.Invoke(null, new object[] { target, null });
            var code = ((IEnumerable)Call(links, "AfterOpen", original)).Cast<object>().ToArray();
            var calls = code.Select(i => Get(i, "operand") as MethodInfo).ToArray();
            bool dlc = target.DeclaringType.DeclaringType == typeof(ShinyShoe.MainMenuScreen);
            Check(code.Length == original.Count + (dlc ? 2 : 1), "One announcement per link branch in " + target);
            void Verify(string open, string feedback)
            {
                int index = Array.FindIndex(calls, m => m?.Name == open);
                Check(index >= 0 && calls[index + 1]?.DeclaringType == links && calls[index + 1].Name == feedback,
                    open + " immediately followed by " + feedback);
            }
            Verify("OpenURL", "AnnounceBrowser");
            if (dlc) Verify("OpenWebOverlay", "AnnounceOverlay");
        }
    }

    static void Collection()
    {
        var manager = new UIManager();
        var outer = new Panel("outer") { Label = "Outer" };
        var root = outer.Add(new Panel("inner") { Label = "Inner" });
        var button = root.Add(new Button("button") { Label = "Button" });
        manager.Add(outer, announce: false);
        Focus(manager, button);

        var activate = Find(manager, button, "Activate");
        Check(((IList)Get(activate, "Bindings")).Count == 2, "Enter and Space share one row");
        Check((string)Call(List, "Describe", activate) == "Enter or Space: Activate", "Combined keys read as one action");

        root.Bind(Binding("Parent", Key.F5));
        Check(Find(manager, root, "Parent") != null, "A parent's shortcut is listed");
        var gesture = manager.BindGesture(Binding("Gesture", Key.F5));
        Check(Find(manager, null, "Gesture") != null && Find(manager, root, "Parent") == null, "A gesture overrides the focus path");
        gesture.When = e => false;
        Check(Find(manager, null, "Gesture") == null && Find(manager, root, "Parent") != null, "An inactive gesture leaves its key");
        manager.UnbindGesture("Gesture");

        var near = button.Bind(Binding("Near", Key.F5));
        Check(Find(manager, button, "Near") != null && Find(manager, root, "Parent") == null, "The nearest control wins");
        Widget target = null, current = null;
        near.When = e => { target = e.Target; current = e.CurrentTarget; return false; };
        Check(Find(manager, root, "Parent") != null && target == button && current == button, "When sees the same targets as real input");
        near.When = null;
        Set(near, "Available", (Func<bool>)(() => false));
        Check(Find(manager, button, "Near") == null && Find(manager, root, "Parent") == null, "An unavailable action keeps its key");
        Set(near, "PassThrough", true);
        Check(Find(manager, button, "Near") == null && Find(manager, root, "Parent") != null, "A passed key reaches the parent");
        Set(near, "Available", (Func<bool>)(() => throw new Exception("expected")));
        Check(Find(manager, button, "Near") == null && Find(manager, button, "Activate") != null, "A failing check hides only its own shortcut");
        button.Unbind("Near");

        button.Bind(Binding("Near", Key.F5));
        button.Enabled = false;
        Check(Find(manager, button, "Near") == null && Find(manager, root, "Parent") == null, "A disabled control keeps its keys");
        button.GetBinding("Near").AllowDisabled = true;
        Check(Find(manager, button, "Near") != null, "AllowDisabled shortcuts stay listed");
        button.Enabled = true;

        outer.Bind(Binding("Outside", Key.F6));
        manager.Bind(Binding("Manager", Key.F7));
        Check(Find(manager, outer, "Outside") != null && Find(manager, manager, "Manager") != null, "Outer shortcuts are listed");
        root.TrapInput = true;
        Check(Find(manager, root, "Parent") == null && Find(manager, outer, "Outside") == null && Find(manager, manager, "Manager") == null,
            "Collection stops at an input trap");
        button.Unbind("Near");
        Check(Find(manager, root, "Parent") != null, "The trapping control's own shortcuts are included");
        root.TrapInput = false;

        var dialog = new Dialog("dialog") { Label = "Dialog" };
        var answer = dialog.Add(new Button("answer") { Label = "Answer" });
        manager.Add(dialog, announce: false);
        Focus(manager, answer);
        Check(Find(manager, dialog, "Cancel") != null, "Escape is listed where it cancels");
        dialog.BlockCancel();
        int cancelled = 0;
        dialog.OnCancel.Subscribe(e => { if (e.When == EventWhen.After) cancelled++; });
        Check(Find(manager, dialog, "Cancel") == null && !dialog.Cancel() && cancelled == 0, "A blocked Escape does nothing and is not listed");
        manager.Remove(dialog.Id, destroy: true, announce: false);

        var edit = root.Add(new EditBox("edit") { Label = "Edit" });
        root.Bind(Binding("Letter", Key.J));
        Focus(manager, edit);
        Check(Find(manager, root, "Letter") != null, "Letters reach the parent before editing");
        edit.BeginEdit(silent: true);
        Check(Find(manager, root, "Letter") == null && Find(manager, root, "Parent") != null, "Typing hides letter shortcuts only");
        edit.Cancel();

        ModInput.RegisterGameAction(Binding("ShortcutCheck", Key.F9));
        button.BindGameAction("ShortcutCheck");
        Focus(manager, button);
        Check(Find(manager, button, "ShortcutCheck") != null, "Game action slots use the action ID");
        ModInput.UnregisterGameAction("ShortcutCheck");
        Check(Find(manager, button, "ShortcutCheck") == null, "Removed game actions are not listed");

        var item = new TreeItem("plain") { Label = "Plain" };
        var tree = root.Add(new Tree("tree"));
        tree.Add(item);
        Focus(manager, item);
        Check(Find(manager, item, "Activate") == null && Find(manager, tree, "ToggleExpand") == null, "A plain row has no Enter action");
        item.Add(new TreeItem("child") { Label = "Child" });
        Check(Find(manager, tree, "ToggleExpand") != null, "A row with children can expand");
        var tabs = root.Add(new TabControl("tabs"));
        var page = tabs.AddPage("One");
        page.Add(new Button("one") { Label = "One" });
        Check(!(bool)typeof(TabControl).GetMethod("CanChangePage", Any).Invoke(tabs, null), "One tab cannot change page");
        tabs.AddPage("Two");
        Check((bool)typeof(TabControl).GetMethod("CanChangePage", Any).Invoke(tabs, null), "Two tabs can change page");
    }

    static void FocusHelp()
    {
        var manager = new UIManager();
        var root = new Panel("special") { Label = "Panel" };
        var button = root.Add(new Button("special:button") { Label = "Button" });
        manager.Add(root, announce: false);
        Focus(manager, button);
        string Read() => (string)Call(List, "FocusHelp", manager);
        Check(Read() == "Enter or Space: Activate", "The control's own keys are always read, without navigation: " + Read());
        button.Bind(new InputBinding { Id = "Favorite", Key = Key.Enter, Ctrl = true, Description = "trinkets.toggle_favorite", Action = e => { } });
        root.Bind(new InputBinding { Id = "Remove", Key = Key.Delete, Description = "trinkets.remove_favorite", Action = e => { } });
        root.Bind(new InputBinding { Id = "Close", Key = Key.Escape, Description = "help.close", Action = e => { } });
        Check(Read() == "Enter or Space: Activate\nControl+Enter: " + Loc.T("trinkets.toggle_favorite") + "\nDelete: " + Loc.T("trinkets.remove_favorite"),
            "The control comes first, then its parents, without a plain Escape: " + Read());
        root.GetBinding("Close").Unusual = true;
        Check(Read().Contains(Loc.T("help.close")), "An unusual Escape is included");
        button.DescribeActivation("logbook.toggle_tracking");
        Check(Read().StartsWith("Enter or Space: " + Loc.T("logbook.toggle_tracking")), "Enter says what it does");
        manager.BindGesture(Binding("Everywhere", Key.F6));
        Check(!Read().Contains("F6"), "Gestures are left to the full list");

        root.Unbind("Remove");
        root.Unbind("Close");
        var plain = root.Add(new Panel("plain:panel") { Label = "Plain" });
        var tree = plain.Add(new Tree("plain:tree"));
        var row = new TreeItem("plain:row") { Label = "Row" };
        tree.Add(row);
        Focus(manager, row);
        Check(Read().Contains(Loc.T("action.expand")) && !Read().Contains(Loc.T("action.next_stop")),
            "A plain row reads the keys of its tree: " + Read());
        row.Add(new TreeItem("plain:child") { Label = "Child" });
        Check(Read() == "Enter: " + Loc.T("action.toggle_expand"), "A row that expands says so: " + Read());

        var view = new GameView("special:view");
        root.Add(view);
        ModInput.RegisterGameAction(Binding("ReadCheck", Key.F8));
        ModInput.RegisterGameAction(Binding("MoveCheck", Key.F9));
        Focus(manager, view);
        Check(Read() == "F9: MoveCheck\nF8: ReadCheck", "Gameplay is read in group order: " + Read());
        var scanned = view.AddChild(new Widget("special:scanner") { Label = "Scanned object" });
        Focus(manager, scanned);
        Check(manager.FocusedWidget == scanned && Read() == "F9: MoveCheck\nF8: ReadCheck", "The scanner and cursor are gameplay too");
        ModInput.UnregisterGameAction("ReadCheck");
        ModInput.UnregisterGameAction("MoveCheck");
        Check(Read() == Loc.T("no_bindings"), "Having no input bindings says so: " + Read());
    }

    static Widget ListRoot(UIManager manager) => manager.Get("inputhelp");

    static Widget Row(UIManager manager, string text)
    {
        var row = ListRoot(manager).Walk().First(w => w.GetLabel().EndsWith(text, StringComparison.Ordinal));
        ((TreeItem)row.Parent).Expand(silent: true);
        Focus(manager, row);
        return row;
    }

    static void Running(UIManager manager)
    {
        int runs = 0, others = 0;
        bool allowed = true;
        var root = new Panel("run") { Label = "Run panel" };
        var button = root.Add(new Button("run:button") { Label = "Button" });
        var other = root.Add(new Button("run:other") { Label = "Other" });
        var special = button.Bind(Binding("Special", Key.F5, () => runs++));
        special.When = e => allowed;
        manager.BindGesture(Binding("Everywhere", Key.F6, () => others++));
        manager.Add(root, announce: false);
        Focus(manager, button);

        Press(manager, Key.H, ctrl: true);
        Check(manager.ActiveRoot == ListRoot(manager) && manager.ActiveRoot is Tree
            && manager.ActiveRoot.GetLabel() == Loc.T("inputhelp.title") && manager.ActiveRoot.TrapInput,
            "Ctrl+H opens the named tree as an overlay");
        Check(manager.FocusedWidget is TreeItem first && first.Expanded && first.GetLabel() == "Button", "The focused control comes first, expanded");
        var titles = manager.FocusedWidget.Parent.Children.Select(c => c.GetLabel()).ToArray();
        Check(titles.Last() == Loc.T("inputhelp.navigation") && Array.IndexOf(titles, Loc.T("inputhelp.everywhere")) == titles.Length - 2,
            "Global shortcuts then navigation come last: " + string.Join(", ", titles));
        Press(manager, Key.H, ctrl: true);
        Check(ListRoot(manager) == null && manager.FocusedWidget == button, "Ctrl+H again returns");
        Press(manager, Key.H, ctrl: true);
        Press(manager, Key.Escape);
        Check(ListRoot(manager) == null && manager.FocusedWidget == button, "Escape returns");

        Press(manager, Key.H, ctrl: true);
        Row(manager, ": Special");
        Press(manager, Key.Enter);
        Check(runs == 1 && ListRoot(manager) == null && manager.FocusedWidget == button, "Enter runs the shortcut once and returns");

        Press(manager, Key.H, ctrl: true);
        Row(manager, ": Special");
        allowed = false;
        Press(manager, Key.Enter);
        Check(runs == 1 && manager.FocusedWidget == button, "A shortcut that stopped working is not run");
        allowed = true;
        Press(manager, Key.H, ctrl: true);
        Row(manager, ": Special");
        button.Label = "Changed";
        Press(manager, Key.Enter);
        Check(runs == 1, "A changed control is refused");
        Press(manager, Key.H, ctrl: true);
        Row(manager, ": Everywhere");
        root.Remove(button, destroy: true);
        Press(manager, Key.Enter);
        Check(others == 1 && manager.FocusedWidget == other, "Global shortcuts still run after the control is removed");

        var view = root.Add(new GameView("run:view"));
        int moved = 0;
        var phases = new List<string>();
        ModInput.RegisterGameAction(Binding("MoveCheck", Key.F8, () => moved++));
        var held = Binding("MoveHeld", Key.F9);
        held.Phase = InputPhase.Change;
        held.Action = e => phases.Add(e.Phase + ":" + e.IsTap);
        ModInput.RegisterGameAction(held);
        Focus(manager, view);
        Press(manager, Key.H, ctrl: true);
        Check(manager.FocusedWidget.GetLabel() == Loc.T("inputhelp.group.movement"), "Gameplay shortcuts are grouped");
        var all = ListRoot(manager).Walk().Select(w => w.GetLabel()).ToArray();
        Check(all.Length > 0 && all.GroupBy(text => text).All(g => g.Count() == 1 || !g.Key.Contains(": ")), "Gameplay lists each shortcut once");
        Row(manager, ": MoveCheck");
        Press(manager, Key.Enter);
        Check(moved == 1 && ListRoot(manager) == null && manager.FocusedWidget == view, "Enter runs a gameplay binding once and returns");
        Press(manager, Key.H, ctrl: true);
        Row(manager, ": MoveHeld");
        Press(manager, Key.Enter);
        Check(string.Join(",", phases) == "Press:True,Release:True", "A held key gets one whole tap: " + string.Join(",", phases));
        var scanned = view.AddChild(new Widget("run:scanner") { Label = "Scanned object" });
        Focus(manager, scanned);
        Press(manager, Key.H, ctrl: true);
        Check(manager.FocusedWidget.GetLabel() == Loc.T("inputhelp.group.movement"), "Shortcuts are grouped after scanning");
        Row(manager, ": MoveCheck");
        Press(manager, Key.Enter);
        Check(moved == 2 && ListRoot(manager) == null, "They also run after scanning");
        Focus(manager, scanned);
        Press(manager, Key.H, ctrl: true);
        Row(manager, ": MoveCheck");
        view.RemoveChild(scanned, destroy: true);
        Focus(manager, view);
        Focus(manager, ListRoot(manager).Walk().First(w => w.GetLabel().EndsWith(": MoveCheck", StringComparison.Ordinal)));
        Press(manager, Key.Enter);
        Check(moved == 3 && manager.FocusedWidget == view, "They run when focus returns to the game view instead");
        ModInput.UnregisterGameAction("MoveCheck");
        ModInput.UnregisterGameAction("MoveHeld");
        manager.Remove(root.Id, destroy: true, announce: false);
    }

    static void Returning(UIManager manager)
    {
        var root = new Panel("return") { Label = "Return" };
        var edit = root.Add(new EditBox("return:edit") { Label = "Edit" });
        var always = root.Add(new EditBox("return:always") { Label = "Always", AlwaysEdit = true });
        var drop = root.Add(new Dropdown("return:drop", new[] { new DropdownOption { Id = "a", Label = "A" }, new DropdownOption { Id = "b", Label = "B" } }) { Label = "Drop" });
        var list = root.Add(new ListWidget("return:list") { Label = "List" });
        var apple = list.Add(new Button("apple") { Label = "Apple" });
        var pear = list.Add(new Button("pear") { Label = "Pear" });
        manager.Add(root, announce: false);

        Focus(manager, edit);
        edit.BeginEdit(silent: true);
        Type(manager, "abc");
        Press(manager, Key.LeftArrow);
        Press(manager, Key.H, ctrl: true);
        Press(manager, Key.Escape);
        Check(edit.IsEditing && edit.Buffer == "abc" && edit.Cursor == 2 && manager.FocusedWidget == edit, "Help keeps an edit and its cursor");
        Focus(manager, apple);
        Check(!edit.IsEditing && edit.Buffer == "", "Ordinary focus changes still cancel an edit");

        Focus(manager, always);
        Type(manager, "xy");
        Press(manager, Key.LeftArrow);
        Press(manager, Key.H, ctrl: true);
        Check(always.Text == "", "Help does not commit text");
        Press(manager, Key.Escape);
        Check(always.Buffer == "xy" && always.Cursor == 1, "An always-editing box keeps its cursor");

        Focus(manager, drop);
        Press(manager, Key.Enter);
        Check(drop.IsOpen, "The dropdown opens");
        var option = manager.FocusedWidget;
        Press(manager, Key.H, ctrl: true);
        Check(drop.IsOpen, "Help leaves the dropdown open");
        Press(manager, Key.Escape);
        Check(drop.IsOpen && manager.FocusedWidget == option, "Help returns to the same option");
        Press(manager, Key.Escape);

        Focus(manager, apple);
        Type(manager, "pe");
        Check(manager.FocusedWidget == pear && Query(manager) == "pe", "Search starts: " + manager.FocusedWidget?.Id + ", " + Query(manager));
        Press(manager, Key.H, ctrl: true);
        Type(manager, "b");
        Press(manager, Key.H, ctrl: true);
        Check(ListRoot(manager) == null && manager.FocusedWidget == pear && Query(manager) == "pe", "Searching in help keeps the search beneath it");
        Press(manager, Key.Escape);
        Check(Query(manager) == "", "Escape still clears the returned search");
        manager.Remove(root.Id, destroy: true, announce: false);
    }

    static void Owners(UIManager manager)
    {
        var root = new Panel("owner") { Label = "Owner" };
        root.Add(new Button("owner:button") { Label = "Button" });
        root.Layer = float.NegativeInfinity;
        manager.Add(root, announce: false);
        var help = new Panel("help-check");
        Call(Overlay, "Configure", manager, help, "help.title");
        help.Add(new Button("help-check:button") { Label = "Help button" });
        manager.Add(help, announce: false);
        Check(help.GetLayer() == 0 && help.TrapInput && manager.ActiveRoot == help, "Help opens above the game view and traps input");
        Check(Call(Overlay, "Owner", manager) == root, "Help is never its own owner");
        var popup = new Panel("popup") { Label = "Popup", Layer = 5 };
        popup.Add(new Button("popup:button") { Label = "Popup button" });
        manager.Add(popup, announce: false);
        Call(Overlay, "BringToFront", manager, help);
        Check(help.GetLayer() == 6 && manager.ActiveRoot == help, "Covered help comes to the front");
        Check(Call(Overlay, "Owner", manager) == popup, "The owner is the highest ordinary screen");
        manager.Remove(popup.Id, destroy: true, announce: false);

        Press(manager, Key.H, ctrl: true);
        Check(manager.ActiveRoot == ListRoot(manager), "The list opens over Help");
        var old = ListRoot(manager);
        Call(Overlay, "BringToFront", manager, help);
        Press(manager, Key.H, ctrl: true);
        Check(old.Destroyed && manager.ActiveRoot == ListRoot(manager), "A covered list is replaced");
        manager.Remove(help.Id, destroy: true, announce: false);
        Frames(manager);
        Check(ListRoot(manager) == null && manager.ActiveRoot == root, "The list closes with its owner");
        manager.Remove(root.Id, destroy: true, announce: false);
    }

    static void TopicReader()
    {
        var manager = new UIManager();
        var screen = Mod.GetType("InkboundAccess.Screens.HelpScreen");
        Call(screen, "Initialize");
        Call(Mod.GetType("InkboundAccess.Screens.ModMenuScreen"), "Initialize");
        var owner = new Panel("reader-owner");
        var underlying = owner.Add(new Button("reader-owner:button"));
        manager.Add(owner, announce: false);
        Press(manager, Key.F11);
        Press(manager, Key.F12);
        Check(manager.FocusedWidget == underlying, "Former shortcuts leave focus alone");
        Press(manager, Key.M, ctrl: true);
        var menu = manager.Get("modmenu");
        Check(menu is ListWidget && menu.GetLabel() == Plugin.Name + " " + Plugin.Version
            && menu.Children.All(w => w is Button && w.GetLabel().Length > 0)
            && menu.Children.Select(w => w.Id).SequenceEqual(new[] { "modmenu:settings", "modmenu:help",
                "modmenu:glossary", "modmenu:bindings", "modmenu:thanks", "modmenu:discord", "modmenu:patreon" }),
            "Versioned menu with credits, Discord and Patreon after key bindings");
        Check(manager.FocusedWidget == menu.Children[0], "Settings first");
        Check(manager.Get("modmenu:bindings").GetLabel() == "Key bindings" && Loc.T("inputhelp.title") == "Key bindings",
            "Menu and Ctrl+H share the Key bindings title");
        Press(manager, Key.M, ctrl: true);
        Check(manager.ActiveRoot == menu, "No duplicate menu");
        Press(manager, Key.DownArrow);
        var helpButton = menu.Children[1];
        Check(manager.FocusedWidget == helpButton, "Down reaches Help");
        Press(manager, Key.Enter);
        var welcome = manager.Get("help:tutorial:welcome");
        var topics = (Tree)manager.Get("help:tree");
        var body = (EditBox)manager.Get("help:body");
        var sounds = manager.Get("help:previews");
        Check(manager.FocusedWidget == topics.Children[0] && topics.Children.Cast<TreeItem>().All(branch => !branch.Expanded),
            "Help enters the first category through normal focus and starts with every category collapsed");
        Check(topics.Children.Count == 8 && topics.Children.Contains(manager.Get("help:shapes"))
            && topics.Children.Contains(manager.Get("help:tutorials")) && body.IsHidden(),
            "Reference categories, binding shape hints and Tutorials share the top level, with no text stop before selecting a topic");
        Type(manager, "typeahead");
        Check(manager.FocusedWidget == manager.Get("help:guide:typeahead") && Query(manager) == "typeahead",
            "Typing finds an article in a collapsed category and loading it preserves the query (focus: "
            + manager.FocusedWidget?.Id + ", query: " + Query(manager) + ")");
        Press(manager, Key.Escape);
        Check(Query(manager) == "" && manager.ActiveRoot == topics.Root, "Escape clears the topic query before closing Help");
        Focus(manager, manager.Get("help:guide:interface"));
        Press(manager, Key.Enter);
        string firstLine = body.GetValue();
        Check(manager.FocusedWidget == body && firstLine == "Tab and Shift+Tab move between stops on a screen.",
            "The actual Help article must wrap at the first complete sentence");
        var speech = new List<string>();
        var log = (ManualLogSource)typeof(Plugin).GetField("Log", Any).GetValue(null);
        void RecordSpeech(object sender, LogEventArgs e)
        {
            string message = e.Data.ToString();
            if (message.StartsWith("Say: ")) speech.Add(message.Substring(5));
        }
        log.LogEvent += RecordSpeech;
        try { Press(manager, Key.End); }
        finally { log.LogEvent -= RecordSpeech; }
        Check(body.Cursor == firstLine.Length + 1 && body.Buffer[body.Cursor] == 'D',
            "End must place the caret at the first character past the soft wrap");
        Check(speech.SequenceEqual(new[] { "D" }), "End must speak only the character after the soft wrap");

        Focus(manager, welcome);
        Check(welcome.Children.Count == 0 && welcome.GetDescription() == "", "Topics have no child rows or repeated reading hint");
        Check(sounds.IsHidden(), "A topic without sounds has no preview stop");
        Press(manager, Key.Enter);
        Check(manager.FocusedWidget == body && body.ReadOnly && body.IsEditing && body.Text.Contains("\n"),
            "Enter goes straight to the multiline read-only text");
        var content = body.Text;
        Press(manager, Key.DownArrow);
        int cursor = body.Cursor;
        Type(manager, "test");
        Check(cursor > 0 && body.Cursor == cursor && body.Text == content && body.Buffer == content,
            "The reader moves by line and rejects typed text");
        Press(manager, Key.Tab, shift: true);
        Check(manager.FocusedWidget == welcome, "Shift+Tab restores the same topic");
        Press(manager, Key.Tab);
        Check(manager.FocusedWidget == body && body.Cursor == cursor, "Tab opens the same text at the retained position");

        var moving = manager.Get("help:tutorial:Walk");
        Focus(manager, moving);
        Check(moving.Children.Count == 0 && !sounds.IsHidden() && body.Cursor == 0 && body.Text != content,
            "A different topic updates the viewer in place and enables its previews");
        var wall = manager.Get(moving.Id + ":sound:WallTones");
        Check(wall is Button && wall.Parent == sounds && !body.Text.Contains(wall.GetLabel()),
            "Sound buttons are separate from the text");
        int activated = 0;
        wall.OnActivation.Subscribe(e => { if (e.When == EventWhen.Before) { activated++; e.Prevent(); } });
        Press(manager, Key.Tab);
        Press(manager, Key.Tab);
        Check(manager.FocusedWidget == wall && activated == 0, "Tab reaches a preview without playing it");
        Press(manager, Key.Space);
        Check(activated == 1, "Space activates the preview button");
        Press(manager, Key.Tab, shift: true);
        Check(manager.FocusedWidget == body, "Shift+Tab returns from previews to the text");

        ModInput.RegisterGameAction(new InputBinding { Id = "ScannerReviewNextTravel", Key = Key.F9, Description = "test", Action = e => { } });
        ModInput.RegisterGameAction(new InputBinding { Id = "ScannerReviewPreviousTravel", Key = Key.F10, Description = "test", Action = e => { } });
        Focus(manager, manager.Get("help:guide:scanner"));
        ModInput.UnregisterGameAction("ScannerReviewNextTravel");
        ModInput.UnregisterGameAction("ScannerReviewPreviousTravel");
        Check(body.Text.Contains("F9 and F10") && !body.Text.Contains("{travelNext}"), "Scanner guide uses both current review bindings");
        Focus(manager, manager.Get("help:guide:review"));
        Check(sounds.IsHidden() && wall.Destroyed && manager.Get("help:body") == body,
            "Changing to a text-only topic retires old previews and retains the reader");
        var audio = manager.Get("help:category:audio");
        Check(audio.Children.Select(item => item.Id).SequenceEqual(new[] { "help:guide:walltones", "help:guide:sonar", "help:guide:hazard" }),
            "Audio has separate articles for wall tones, sonar and hazard audio");
        Focus(manager, audio.Children[0]);
        Check(!sounds.IsHidden() && body.Text.Contains("\n\n") && manager.Get("help:guide:walltones:sound:WallTones") is Button,
            "The wall tones article retains its paragraphs and its own preview button");
        Focus(manager, audio.Children[1]);
        var expectedSonar = new[] { "Mechanism", "Transition", "Passage", "LootEnvironment", "LootSingle",
            "LootVault", "LootVestige", "LootBinding", "LootGlyphs", "LootKwillings",
            "LootPotionStand", "LootPotion", "LootFishingSpot", "LootFish", "LootCombat", "LootLoose", "UnitsAlly", "UnitsEnemy", "UnitsNeutral", "ObjectTracking" };
        Check(sounds.Children.Count == expectedSonar.Length && expectedSonar.All(cue =>
            manager.Get("help:guide:sonar:sound:" + cue) is Button preview && preview.GetDescription().Length > 0),
            "The sonar article has a labelled preview for every default sound and the tracking cue");
        var hints = manager.Get("help:shapes");
        Check(hints.Children.Count == 13, "Help includes every binding shape hint");
        foreach (var hint in hints.Children)
        {
            Focus(manager, hint);
            Check(!string.IsNullOrWhiteSpace(body.Text) && !body.Text.Contains("\n")
                && !body.Text.Contains("tutorial.text.") && !body.Text.Contains("{"),
                "Hint has one resolved line: " + hint.Id);
        }
        foreach (var article in topics.Children.Where(branch => branch.Id != "help:tutorials" && branch != hints).SelectMany(branch => branch.Children))
        {
            Focus(manager, article);
            Check(body.Text.Contains("\n\n") && !body.Text.Contains("help.guide.text.") && !body.Text.Contains("{"),
                "Article has paragraphs and resolved text: " + article.Id);
        }
        var lastArticleId = manager.FocusedWidget.Id;
        Press(manager, Key.Tab);
        Press(manager, Key.Escape);
        Check(manager.Get("help") == null && manager.FocusedWidget == helpButton, "Escape closes Help from the reader and restores focus");
        Press(manager, Key.Enter);
        Check(manager.FocusedWidget.Id == lastArticleId && ((TreeItem)manager.FocusedWidget.Parent).Expanded,
            "Reopening Help goes directly to the last article after closing it from the reader");
        Focus(manager, manager.Get("help:tutorial:Walk"));
        Focus(manager, manager.Get("help:tutorials"));
        Press(manager, Key.Escape);
        Press(manager, Key.Enter);
        Check(manager.FocusedWidget.Id == "help:tutorial:Walk" && ((TreeItem)manager.Get("help:tutorials")).Expanded
            && ((TreeItem)manager.FocusedWidget.Parent).Expanded,
            "The last topic survives visiting a category and reopening expands both tutorial ancestors");
        Press(manager, Key.Escape);
        Check(manager.Get("help") == null && manager.FocusedWidget == helpButton, "Help returns to its button");
        Press(manager, Key.DownArrow);
        Press(manager, Key.Enter);
        var panel = (Panel)manager.ActiveRoot;
        var glossary = (Tree)panel.Children[0];
        var recentSounds = (ListWidget)panel.Children[1];
        Check(panel.GetLabel() == Loc.T("modsettings.glossary") && panel.TrapInput
            && manager.FocusedWidget == glossary.Children[0] && glossary.Children.Count == 4
            && glossary.Children.Cast<TreeItem>().All(group => !group.Expanded), "Glossary opens on four collapsed categories");
        Press(manager, Key.Tab);
        Check(recentSounds.GetLabel() == "History" && manager.FocusedWidget == recentSounds.Children.Single()
            && manager.FocusedWidget.GetLabel() == "No sounds yet.", "Empty history remains readable");
        Press(manager, Key.Tab, shift: true);
        Check(manager.FocusedWidget == glossary.Children[0], "Shift Tab returns to the tree");
        var previews = glossary.Walk().OfType<Button>().ToArray();
        Check(previews.Length == 48 && previews.All(row => row.GetLabel().Length > 0), "Glossary labels");
        Check(manager.Get("modsettings:glossary:CursorStep").GetLabel() == "Cursor step"
            && manager.Get("modsettings:glossary:CursorBlight").GetLabel() == "Blight at cursor"
            && manager.Get("modsettings:glossary:CursorHazard").GetLabel() == "Danger at cursor",
            "Navigation glossary includes all three cursor sounds");
        var branches = glossary.Walk().OfType<TreeItem>().ToArray();
        Check(branches.Length == 9 && branches.All(row => row.GetDescription().Length > 0),
            "Each glossary category and subcategory has shared guidance");
        Check(manager.Get("modsettings:glossary:UnitsEnemy").GetDescription() == ""
            && manager.Get("modsettings:glossary:LootFish").GetDescription() == ""
            && manager.Get("modsettings:glossary:HazardExitCommitWarning").GetDescription().Contains("movement"),
            "Only sounds with additional information have tooltips");
        var tonesMethod = Mod.GetType("InkboundAccess.Screens.ModSettingsScreen").GetMethod("GlossaryTones", Any);
        object[] Tones(string id) => (object[])tonesMethod.Invoke(null, new object[] { id });
        string Cue(object tone) => (string)tone.GetType().GetField("Cue", Any).GetValue(tone);
        float Number(object tone, string field) => (float)tone.GetType().GetField(field, Any).GetValue(tone);
        var cues = previews.SelectMany(row => Tones(row.Id.Split(':').Last())).Select(Cue).Distinct().OrderBy(id => id);
        Check(cues.SequenceEqual(InkboundAccess.Audio.AudioSounds.All.Select(sound => sound.Id).OrderBy(id => id)),
            "All catalog sounds have previews");
        foreach (string prefix in new[] { "Wall", "Hazard" })
        {
            var group = manager.Get("modsettings:glossary:" + (prefix == "Wall" ? "walls" : "glossary.sizzles"));
            Check(group.GetDescription().Contains("louder") && group.Children.All(row => row.GetDescription() == ""),
                "Only the subgroup explains proximity for " + prefix);
            var directions = group.Children.Select(row => row.Id.Split(':').Last()).ToArray();
            Check(group.Parent == glossary.Children[prefix == "Wall" ? 0 : 1]
                && directions.SequenceEqual(new[] { "North", "East", "South", "West" }.Select(d => prefix + d)),
                "Clockwise directional subgroup for " + prefix);
            var singles = directions.Select(id => Tones(id).Single()).ToArray();
            Check(singles.Select(Cue).SequenceEqual(directions)
                && singles.Select(t => Number(t, "Pan")).SequenceEqual(new[] { 0f, 1f, 0f, -1f }),
                "Each direction previews only its own tone for " + prefix);
        }
        foreach (string id in new[] { "HazardExitPointer", "HazardExitCommitWarning" })
        {
            var sweep = Tones(id);
            Check(sweep.Select(t => Number(t, "Pan")).SequenceEqual(new[] { 0f, 1f, 0f, -1f })
                && sweep.Select(t => Number(t, "Start")).SequenceEqual(new[] { 0f, .5f, 1f, 1.5f })
                && sweep.Select(t => Number(t, "Pitch")).SequenceEqual(new[] { 2f, 1f, .5f, 1f }),
                "Clockwise preview for " + id);
        }
        var bed = Tones("HazardBedLeft");
        Check(bed.All(t => Number(t, "Start") == 0) && bed.Select(t => Number(t, "Pan")).SequenceEqual(new[] { -.5f, .5f }),
            "Inside danger plays both channels together");
        Press(manager, Key.RightArrow);
        if (manager.FocusedWidget == glossary.Children[0]) Press(manager, Key.RightArrow);
        var wallGroup = manager.FocusedWidget;
        Check(wallGroup.GetLabel() == "Wall tones", "Wall tones start Navigation");
        Press(manager, Key.RightArrow);
        if (manager.FocusedWidget == wallGroup) Press(manager, Key.RightArrow);
        Check(manager.FocusedWidget.Id == "modsettings:glossary:WallNorth", "Front wall comes first");
        Press(manager, Key.Enter);
        Check(manager.FocusedWidget == previews[0], "Replay preserves focus");
        Press(manager, Key.Escape);
        Check(manager.FocusedWidget == menu.Children[2], "Glossary returns to its button");
        var recent = new List<string> { "WallWest", "HazardEast", "WallSouth" };
        var populated = new Panel("fixture:glossary") { Layer = menu.GetLayer() + 1 };
        Call(Mod.GetType("InkboundAccess.Screens.ModSettingsScreen"), "BuildGlossary", populated, recent);
        var rows = populated.Children[1].Children;
        Check(rows.Count == 3 && rows[0].GetLabel() == "Wall, left" && rows[1].GetLabel() == "Danger, right"
            && rows.All(row => row is Button && row.GetDescription() == ""), "History omits shared direction tooltips");
        recent.Insert(0, "ChatLocal");
        Check(rows[0].GetLabel() == "Wall, left", "Open history keeps its order");
        manager.Add(populated, focusTarget: rows[0], announce: false);
        Press(manager, Key.UpArrow);
        Check(manager.FocusedWidget == rows[2], "Up wraps from newest to oldest in History");
        Press(manager, Key.DownArrow);
        Check(manager.FocusedWidget == rows[0], "Down wraps from oldest to newest in History");
        manager.Remove(populated.Id, destroy: true, announce: false);
        Press(manager, Key.Escape);
        Check(manager.FocusedWidget == underlying, "Menu restores previous focus");
        int runs = 0;
        underlying.Bind(new InputBinding { Id = "ContextCheck", Key = Key.F9, Description = "Context command",
            Action = e => { e.Prevent(); runs++; } });
        Press(manager, Key.M, ctrl: true);
        Focus(manager, manager.Get("modmenu:bindings"));
        Press(manager, Key.Enter);
        Check(manager.ActiveRoot == ListRoot(manager) && manager.Get("modmenu") == null
            && manager.Get("modsettings") == null, "Key bindings opens input help for the original screen");
        Row(manager, "Context command");
        Press(manager, Key.Enter);
        Check(runs == 1 && manager.FocusedWidget == underlying, "Menu input help runs the original control's command");
        manager.Remove(owner.Id, destroy: true, announce: false);
    }

    static void Text(string repository)
    {
        Check((string)Call(List, "GameplayGroup", "CursorMove") == "movement" && (string)Call(List, "GameplayGroup", "CursorNorth") == "cursor"
            && (string)Call(List, "GameplayGroup", "ReadMovementAnchor") == "movement" && (string)Call(List, "GameplayGroup", "ReadHealth") == "readouts"
            && (string)Call(List, "GameplayGroup", "Unknown") == "other", "Gameplay actions have sensible groups");
        foreach (string group in (string[])List.GetField("GameplayGroups", Any).GetValue(null))
            Check(Loc.Has("inputhelp.group." + group), "Gameplay group has a name: " + group);
        foreach (string file in new[] { "Container", "TabControl", "Tree", "SubMenu", "Dialog", "Grid", "DataTable", "Dropdown", "EditBox", "Values", "Basic" })
        {
            string path = Path.Combine(repository, "src/UI/Widgets/" + file + ".cs");
            Check(File.Exists(path), "Widget source exists: " + file);
            foreach (System.Text.RegularExpressions.Match match in System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(path), "\"(action\\.[a-z_]+)\""))
                Check(Loc.Has(match.Groups[1].Value), "Action has a name: " + match.Groups[1].Value);
        }
        foreach (string id in new[] { "Up", "Down", "Left", "Right", "First", "Last", "RowFirst", "RowLast", "TableFirst", "TableLast", "PreviousColumn", "NextColumn" })
            Check(Loc.Has("action.table." + id), "Table action has a name: " + id);

        var manager = new UIManager();
        Call(Mod.GetType("InkboundAccess.Screens.ModMenuScreen"), "Initialize");
        var screen = Mod.GetType("InkboundAccess.Screens.HelpScreen");
        ModInput.RegisterGameAction(new InputBinding { Id = "ConflictCheck", Key = Key.M, Ctrl = true, Description = "stats.open", Action = e => { } });
        string conflict = (string)Call(screen, "Conflicts", manager);
        Check(conflict.Contains("Control+M") && conflict.Contains(Loc.T("modmenu.open")) && conflict.Contains(Loc.T("stats.open")),
            "A conflict in either slot names the key, its new use and the action: " + conflict);
        ModInput.UnregisterGameAction("ConflictCheck");
        Check(string.IsNullOrEmpty((string)Call(screen, "Conflicts", manager)), "Nothing is reported without a conflict");
    }
}
