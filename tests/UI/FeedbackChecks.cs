using System;
using System.Reflection;
using InkboundAccess.Input;
using NodeUI;
using NodeUI.Widgets;
using UnityEngine.InputSystem;

public static class FeedbackChecks
{
    private static readonly Type Adapter = typeof(NodeUI.KeyboardInput).Assembly.GetType("InkboundAccess.Screens.FeedbackScreen", true);
    private const BindingFlags Flags = BindingFlags.Static | BindingFlags.NonPublic;
    private static int checks;
    private static void Check(bool value, string message)
    { if (!value) throw new InvalidOperationException(message); checks++; }
    private static void Call(string name, params object[] args) => Adapter.GetMethod(name, Flags).Invoke(null, args);
    private static void Field(string name, object value) => Adapter.GetField(name, Flags).SetValue(null, value);
    private static bool HasText => (bool)Adapter.GetProperty("HasText", Flags).GetValue(null, null);

    public static string Run()
    {
        var field = typeof(NodeUI.KeyboardInput).Assembly.GetType("InkboundAccess.Plugin").GetField("Log", Flags);
        var previous = field.GetValue(null);
        using (var log = new BepInEx.Logging.ManualLogSource("FeedbackChecks"))
        {
            field.SetValue(null, log);
            try { return CheckEditor(); }
            finally { field.SetValue(null, previous); }
        }
    }

    private static string CheckEditor()
    {
        var manager = new UIManager();
        var input = new EditBox("feedback:text") { AlwaysEdit = true, Multiline = true, CommitOnActivation = false };
        Call("BindNewline", input);
        int submissions = 0;
        var submit = new Button("feedback:submit", () => submissions++);
        var cancel = new Button("feedback:cancel");
        var root = Dialog.Make("feedback", "", new Widget[] { input }, new[] { submit, cancel });
        Field("_input", input);
        Field("_root", root);
        manager.Add(root, announce: false, focusTarget: input);
        void Send(Key key, InputPhase phase = InputPhase.Press, bool repeat = false, bool ctrl = false)
        {
            var e = new KeyboardInput();
            foreach (var pair in new[] { ("Key", (object)key), ("Phase", (object)phase),
                ("IsRepeat", (object)repeat), ("Ctrl", (object)ctrl) })
                typeof(KeyboardInput).GetProperty(pair.Item1).GetSetMethod(true).Invoke(e, new[] { pair.Item2 });
            manager.Dispatch(e);
        }
        void Flush() { manager.EndTick(); manager.BeginTick(); manager.EndTick(); manager.BeginTick(); }
        try
        {
            Check(manager.FocusedWidget == input, "Initial focus missed editor");
            Check(!HasText, "Empty feedback accepted");
            input.SetText(" \t\n\v");
            Check(!HasText, "Whitespace feedback accepted");
            input.SetText("First");
            Check(HasText, "Nonempty feedback rejected");
            int notifications = 0;
            input.OnTextChange.Subscribe(e => notifications++);
            Send(Key.Enter);
            Flush();
            Check(input.Buffer == "First\n" && submissions == 0, "Enter submitted instead of inserting newline");
            Check(notifications == 1, "Enter must notify native text synchronization exactly once");
            Send(Key.Enter, repeat: true);
            Send(Key.Enter, InputPhase.Release);
            Flush();
            Check(input.Buffer == "First\n" && submissions == 0, "Repeat/release inserted or submitted");
            input.InsertText("Second");
            Check(input.Buffer == "First\nSecond", "Multiline typing lost content");
            input.MaxCharacters = input.Buffer.Length;
            Send(Key.Enter);
            Check(input.Buffer == "First\nSecond", "Newline bypassed character limit");
            Check(notifications == 2, "Rejected newline must not send a change notification");
            manager.SetFocus(submit, announce: false);
            manager.SetFocus(input, announce: false);
            Send(Key.Z, ctrl: true);
            Check(input.Buffer == "First\n", "Undo must retain the draft's edit history across focus changes");
            Call("Sync");
            Check(manager.FocusedWidget == input && !root.Destroyed, "Refresh disturbed editor");
            var modal = new Panel("cover") { Layer = 200 };
            var button = modal.Add(new Button("cover:button"));
            manager.Add(modal, announce: false);
            input.Description = "Changed";
            Call("Sync");
            Check(manager.FocusedWidget == button, "Feedback refresh stole modal focus");
            Call("Shutdown");
            Check(root.Destroyed && manager.FocusedWidget == button, "Shutdown disturbed covering modal");
        }
        finally { Call("Shutdown"); manager.Destroy(); }
        return "PASS: " + checks + " installed feedback editing/focus/lifecycle checks; no native submission.";
    }
}
