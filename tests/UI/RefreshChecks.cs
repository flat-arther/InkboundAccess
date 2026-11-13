using System;
using System.Reflection;
using InkboundAccess.Input;
using InkboundAccess.Events;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using UnityEngine.InputSystem;
using InputBinding = InkboundAccess.Input.InputBinding;

// Runs against the installed widget implementation without Unity, desktop input or speech.
public static class RefreshChecks
{
    private static int checks;
    private static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
        checks++;
    }

    public static string Run()
    {
        var manager = new UIManager();
        var root = new Panel("refresh");
        var list = root.Add(new ListWidget("refresh:list"));
        var first = list.Add(new Button("first") { FocusKey = "item:first" });
        var second = list.Add(new Button("second") { FocusKey = "item:second" });
        var cancel = root.Add(new Button("cancel"));
        int unmounts = 0;
        root.OnUnmounted.Subscribe(e => unmounts++);
        manager.Add(root, announce: false, focusTarget: second);
        second.Label = "Changed";
        second.Refresh();
        Check(manager.FocusedWidget == second && unmounts == 0, "Text refresh changed focus or unmounted root");

        var newSecond = new Button("second-new") { FocusKey = "item:second" };
        var newFirst = new Button("first-new") { FocusKey = "item:first" };
        list.ReplaceChildren(new Widget[] { newSecond, newFirst });
        Check(manager.FocusedWidget == newSecond, "Stable key did not survive row replacement/reorder");
        Check(first.Destroyed && second.Destroyed, "Old callbacks survived replacement");
        Check(root.Children[0] == list && root.Children[1] == cancel && unmounts == 0,
            "Subtree refresh replaced unaffected widgets or unmounted root");
        Check(typeof(UIManager).GetField("_focusAnnouncement", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(manager) == null,
            "Equivalent focus restoration queued speech");

        list.ReplaceChildren(new[] { new Button("remaining") });
        Check(manager.FocusedWidget.Id == "remaining", "Deleted row did not fall back by position");
        var coveredFocus = manager.CaptureFocus(root);
        var modal = new Panel("modal") { Layer = 100 };
        var modalButton = modal.Add(new Button("modal:button"));
        manager.Add(modal, announce: false);
        list.ReplaceChildren(new[] { new Button("background") });
        manager.RestoreFocus(root, coveredFocus, announce: false);
        Check(manager.FocusedWidget == modalButton, "Background refresh stole modal focus");
        Check(manager.CaptureFocus(list) == null && !manager.RestoreFocus(list, null), "Out-of-scope capture moved focus");
        manager.Remove(modal.Id, destroy: true, announce: false);
        manager.SetFocus(cancel, announce: false);
        list.ReplaceChildren(new[] { new Button("background-2") });
        Check(manager.FocusedWidget == cancel, "Sibling refresh stole focus");

        var tree = new Tree("tree");
        var parent = tree.Add(new TreeItem("parent"));
        var leaf = parent.Add(new TreeItem("leaf") { FocusKey = "stable:leaf" });
        root.Add(tree);
        manager.SetFocus(leaf, announce: false, exact: true);
        var nextParent = new TreeItem("parent");
        var nextLeaf = nextParent.Add(new TreeItem("leaf-new") { FocusKey = "stable:leaf" });
        tree.ReplaceChildren(new[] { nextParent });
        Check(manager.FocusedWidget == nextLeaf && nextParent.Expanded, "Nested key restoration did not reopen ancestors");

        var dialog = Dialog.Make("dialog", "Title", new[] { new StaticText("body") }, new[] { new Button("ok") });
        manager.Add(dialog, announce: false);
        var row = dialog.ButtonRow;
        var updated = new Button("ok");
        manager.SetFocus(row.Children[0], announce: false);
        dialog.SetButtons(new[] { updated });
        Check(dialog.ButtonRow == row && manager.FocusedWidget == updated && dialog.DefaultAction == updated,
            "Dialog action refresh replaced its row or lost focus/default action");
        dialog.SetButtons(new[] { new Button("extra"), updated }, 1);
        Check(!updated.Destroyed && dialog.ButtonRow == row && manager.FocusedWidget == updated && updated.IndexInParent == 1,
            "Dialog reorder destroyed a surviving button or lost focus");
        Check(unmounts == 0, "Refresh unmounted the screen root");
        CheckPartyInviteIds(manager);
        CheckKeyDown(manager);
        CheckContinuousRefreshSpeech();
        CheckTutorialRows();
        return "PASS: " + checks + " installed UI refresh/focus checks; no game launch, input or speech.";
    }

    private static void CheckTutorialRows()
    {
        var content = typeof(UIManager).Assembly.GetType("InkboundAccess.Screens.TutorialDialogContent", true);
        var create = content.GetMethod("Create", BindingFlags.Static | BindingFlags.NonPublic);
        var refresh = content.GetMethod("Refresh", BindingFlags.Static | BindingFlags.NonPublic);
        var rows = (StaticText[])create.Invoke(null, new object[] { "tutorial-rows", "Purpose\n\nFirst control\nSecond control" });
        Check(rows.Length == 3 && rows[1].Label.Get() == "First control", "Tutorial explanations are separate readable rows");
        var continueButton = new Button("tutorial-rows:continue");
        var dialog = Dialog.Make("tutorial-rows", "Screen name", rows, new[] { continueButton });
        var manager = new UIManager();
        manager.Add(dialog, announce: false, focusTarget: rows[1]);
        var buttons = dialog.ButtonRow;
        refresh.Invoke(null, new object[] { dialog, "Purpose\nUpdated control\nSecond control" });
        Check(dialog.GetContent()[1] == rows[1] && rows[1].Label.Get() == "Updated control",
            "Tutorial refresh updates existing text rows in place");
        Check(manager.FocusedWidget == rows[1] && dialog.ButtonRow == buttons && dialog.DefaultAction == continueButton,
            "Tutorial text refresh retains focus and Continue");
        refresh.Invoke(null, new object[] { dialog, "Purpose\nUpdated control\nSecond control\nAnother control" });
        Check(dialog.GetContent().Count == 4 && dialog.Children[4] == buttons && dialog.GetContent()[0] == rows[0],
            "Additional explanation rows precede the unchanged button row");
        var cover = new Panel("tutorial-cover") { Layer = 1000 };
        var close = cover.Add(new Button("tutorial-cover:close"));
        manager.Add(cover, announce: false, focusTarget: close);
        refresh.Invoke(null, new object[] { dialog, "Purpose\nUpdated control" });
        Check(manager.FocusedWidget == close && dialog.GetContent().Count == 2,
            "Refreshing covered tutorial content does not steal focus");
        manager.Remove(cover.Id, destroy: true, announce: false);
        manager.Remove(dialog.Id, destroy: true, announce: false);
    }

    private static void CheckContinuousRefreshSpeech()
    {
        var manager = new UIManager();
        manager.Speech.Role = manager.Speech.State = manager.Speech.Value =
            manager.Speech.Description = manager.Speech.Position = false;
        var speech = new System.Collections.Generic.List<string>();
        var log = new BepInEx.Logging.ManualLogSource("RefreshChecks");
        var logField = typeof(InkboundAccess.Plugin).GetField("Log", BindingFlags.Static | BindingFlags.NonPublic);
        var previousLog = logField.GetValue(null);
        logField.SetValue(null, log);
        log.LogEvent += (sender, e) =>
        {
            var text = e.Data.ToString();
            if (text.StartsWith("Say: ")) speech.Add(text.Substring(5));
        };
        try
        {
            var root = new ListWidget("mode-test");
            var mode = root.Add(new Dropdown("mode-test:mode", new[]
            {
                new DropdownOption { Id = "online", Value = false, Label = "Online" },
                new DropdownOption { Id = "offline", Value = true, Label = "Offline" },
            }) { Label = "Mode" });
            mode.SetValue(false, silent: true);
            var region = root.Add(new Dropdown("mode-test:region", new[]
            {
                new DropdownOption { Id = "default", Label = "Default" },
                new DropdownOption { Id = "other", Label = "Other region" },
            }) { Label = "Region" });
            region.SetSelected("default", silent: true);
            int closed = 0;
            root.Bind(new InputBinding { Id = "Cancel", Key = Key.Escape, AllowRepeat = false,
                Action = e => { e.Prevent(); closed++; } });
            manager.Add(root, focusTarget: mode);
            void Frame(bool restoreEquivalent = false)
            {
                var focus = restoreEquivalent ? manager.CaptureFocus(root) : null;
                manager.Batch(() =>
                {
                    foreach (var widget in root.Walk()) widget.Refresh();
                    if (restoreEquivalent) manager.RestoreFocus(root, focus, announce: false);
                });
                manager.EndTick();
                manager.BeginTick();
            }
            for (int i = 0; i < 4; i++) Frame(restoreEquivalent: true);
            Check(speech.Count == 1 && speech[0].Contains("Mode"),
                "Continuous modal refresh starved or repeated the opening announcement");
            manager.SetFocus(region);
            for (int i = 0; i < 4; i++) Frame(restoreEquivalent: true);
            Check(speech.Count == 2 && speech[1].Contains("Region"),
                "Continuous modal refresh starved or repeated navigation speech");
            Check(manager.FocusedWidget == region && !root.Destroyed,
                "Continuous refresh changed the modal root or focus");
            void Send(Key key)
            {
                foreach (var phase in new[] { InputPhase.Press, InputPhase.Release })
                {
                    var input = new InputEvent();
                    typeof(InputEvent).GetProperty("Key").GetSetMethod(true).Invoke(input, new object[] { key });
                    typeof(InputEvent).GetProperty("Phase").GetSetMethod(true).Invoke(input, new object[] { phase });
                    manager.Dispatch(input);
                }
            }
            foreach (var dropdown in new[] { mode, region })
            {
                manager.SetFocus(dropdown);
                for (int i = 0; i < 4; i++) Frame();
                int beforeOpen = speech.Count;
                Send(Key.Enter);
                for (int i = 0; i < 4; i++) Frame();
                Check(dropdown.IsOpen && manager.FocusedWidget.Parent == dropdown.List,
                    "Enter did not enter " + dropdown.Id + " options");
                Check(speech.Count > beforeOpen && speech[speech.Count - 1].Contains(dropdown.Options[0].Label.Get()),
                    "Enter did not announce selected option for " + dropdown.Id);
                Send(Key.DownArrow);
                for (int i = 0; i < 4; i++) Frame();
                Check(manager.FocusedWidget == dropdown.List.Children[1], "Option navigation failed");
                Send(Key.Escape);
                for (int i = 0; i < 4; i++) Frame();
                Check(!dropdown.IsOpen && manager.FocusedWidget == dropdown && closed == 0,
                    "Escape reopened dropdown or closed the modal");
                Check(dropdown.SelectedIndex == 0, "Escape committed the browsed option");
                int selections = 0;
                dropdown.ValueSetter = value => selections++;
                Send(Key.Enter);
                for (int i = 0; i < 4; i++) Frame();
                Send(Key.DownArrow);
                for (int i = 0; i < 4; i++) Frame();
                Send(Key.Enter);
                for (int i = 0; i < 5; i++) Frame();
                Check(dropdown.SelectedIndex == 1 && selections == 1,
                    "Enter did not commit exactly one selection for " + dropdown.Id);
                Check(!dropdown.IsOpen && manager.FocusedWidget == dropdown && closed == 0,
                    "Selection did not close dropdown and return focus");
            }
            Send(Key.Escape);
            Check(closed == 1, "Escape on collapsed dropdown did not close modal");
        }
        finally { logField.SetValue(null, previousLog); log.Dispose(); }
    }

    private static void CheckKeyDown(UIManager manager)
    {
        int opened = 0, submitted = 0, closed = 0, rootClosed = 0, navigation = 0;
        var root = new Panel("keydown") { Layer = 300 };
        var modal = new Panel("keydown:modal") { Layer = 400 };
        var submit = modal.Add(new Button("keydown:submit", () => submitted++));
        var open = root.Add(new Button("keydown:open", () =>
        {
            opened++;
            manager.Add(modal, announce: false, focusTarget: submit);
        }));
        int immediate = 0;
        open.OnActivation.Subscribe(e => { if (e.When == EventWhen.Before) immediate++; });
        modal.Bind(new InputBinding { Id = "close", Key = Key.Escape, AllowRepeat = false,
            Action = e => { e.Prevent(); closed++; manager.Remove(modal.Id, announce: false); } });
        root.Bind(new InputBinding { Id = "close", Key = Key.Escape, AllowRepeat = false,
            Action = e => { e.Prevent(); rootClosed++; } });
        root.Bind(new InputBinding { Id = "navigate", Key = Key.RightArrow,
            Action = e => { e.Prevent(); navigation++; } });
        manager.Add(root, announce: false, focusTarget: open);
        void Send(Key key, InputPhase phase, bool repeat = false)
        {
            var input = new InputEvent();
            foreach (var pair in new[] { ("Key", (object)key), ("Phase", (object)phase), ("IsRepeat", (object)repeat) })
                typeof(InputEvent).GetProperty(pair.Item1).GetSetMethod(true).Invoke(input, new[] { pair.Item2 });
            manager.Dispatch(input);
        }
        void Flush() { manager.EndTick(); manager.BeginTick(); manager.EndTick(); manager.BeginTick(); }
        Send(Key.Enter, InputPhase.Press);
        Check(immediate == 1, "Button waited for key-up");
        Flush();
        Check(opened == 1 && manager.FocusedWidget == submit, "Key-down did not open/focus modal");
        Send(Key.Enter, InputPhase.Press, true);
        Send(Key.Enter, InputPhase.Release);
        Flush();
        Check(opened == 1 && submitted == 0, "Held/released opening Enter activated the new modal");
        Send(Key.Enter, InputPhase.Press);
        Flush();
        Check(submitted == 1, "Fresh Enter press did not activate modal");
        Send(Key.Enter, InputPhase.Release);
        Send(Key.Escape, InputPhase.Press);
        Check(closed == 1, "Escape close waited for key-up");
        Send(Key.Escape, InputPhase.Press, true);
        Send(Key.Escape, InputPhase.Release);
        Check(rootClosed == 0, "Held Escape closed the newly uncovered screen");
        Send(Key.RightArrow, InputPhase.Press);
        Send(Key.RightArrow, InputPhase.Press, true);
        Check(navigation == 2, "Navigation lost held-key repeat");
        var rebound = open.GetBinding("Activate:" + Key.Enter).WithChord(Key.F1, false, false, false, false);
        Check(rebound.Phase == InputPhase.Press && !rebound.AllowRepeat, "Remapping lost press/repeat policy");
        manager.Remove(root.Id, destroy: true, announce: false);
        modal.Destroy();
    }

    private static void CheckPartyInviteIds(UIManager manager)
    {
        var assembly = typeof(UIManager).Assembly;
        var hud = assembly.GetType("InkboundAccess.Screens.PartyHud", true);
        var key = (string)hud.GetField("InviteActionKey", BindingFlags.Static | BindingFlags.NonPublic).GetRawConstantValue();
        var rowFactory = assembly.GetType("InkboundAccess.Screens.LivePartyBuild", true)
            .GetMethod("Row", BindingFlags.Static | BindingFlags.NonPublic);
        foreach (bool panelFirst in new[] { true, false })
        {
            var tree = new Tree("party");
            var panel = new Panel("party:invite") { Layer = 200 };
            var close = panel.Add(new Button("party:invite:close"));
            manager.Add(tree, focus: false, announce: false);
            TreeItem RefreshRow() => (TreeItem)rowFactory.Invoke(null,
                new object[] { tree, key, (Func<string>)(() => "Invite"), null });
            if (panelFirst) manager.Add(panel, announce: false, focusTarget: close);
            var row = RefreshRow();
            if (!panelFirst) manager.Add(panel, announce: false, focusTarget: close);
            Check(row.Id != panel.Id && manager.Get(row.Id) == row && manager.Get(panel.Id) == panel,
                "Party invite action collides with invitation panel");
            for (int i = 0; i < 3; i++)
            {
                var focus = manager.CaptureFocus(tree);
                var refreshed = RefreshRow();
                manager.RestoreFocus(tree, focus, announce: false);
                Check(refreshed == row && tree.Children.Count == 1, "Party refresh duplicated/replaced invite action");
                Check(manager.FocusedWidget == close, "Party refresh stole invitation panel focus");
            }
            manager.Remove(panel.Id, destroy: true, announce: false);
            manager.Remove(tree.Id, destroy: true, announce: false);
        }
    }
}
