using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace NodeUI;

public static class KeyboardExtensions
{
    private static readonly ConditionalWeakTable<InputScope, KeyboardScope> States = new();
    internal static KeyboardScope Keyboard(this InputScope owner) => States.GetValue(owner, scope => new KeyboardScope(scope));

    public static IReadOnlyList<InputBinding> GetGestures(this UIManager ui) => ui.Keyboard().Gestures;
    public static InputBinding Bind(this InputScope s, InputBinding binding) => s.Keyboard().Bind(binding);
    public static void Unbind(this InputScope s, string id) => s.Keyboard().Unbind(id);
    public static InputBinding GetBinding(this InputScope s, string id) => s.Keyboard().GetBinding(id);
    public static IReadOnlyList<InputBinding> GetBindings(this InputScope s) => s.Keyboard().GetBindings();
    public static void DescribeActivation(this InputScope s, string description, Func<bool> available = null) =>
        s.Keyboard().DescribeActivation(description, available);
    public static void BindGameAction(this InputScope s, string id, Action<KeyboardInput> action = null,
        string description = null, Func<KeyboardInput, bool> when = null, Func<bool> available = null) =>
        s.Keyboard().BindGameAction(id, action, description, when, available);
    public static void UnbindGameAction(this InputScope s, string id) => s.Keyboard().UnbindGameAction(id);
    public static void HandleInput(this InputScope s, KeyboardInput input) => s.Keyboard().HandleInput(input);
    internal static bool ClaimsInput(this InputScope s, KeyboardInput input) => s.Keyboard().ClaimsInput(input);
    public static void QuickNav(this Widget w, Key key, Widget scope = null, bool exact = false, Func<string> label = null) =>
        w.Keyboard().QuickNav(key, scope, exact, label);
    public static void ClearQuickNav(this Widget w) => w.Keyboard().ClearQuickNav();
    public static InputBinding BindGesture(this UIManager ui, InputBinding binding) => ui.Keyboard().BindGesture(binding);
    public static void UnbindGesture(this UIManager ui, string id) => ui.Keyboard().UnbindGesture(id);
    public static void Dispatch(this UIManager ui, KeyboardInput input) => ui.Keyboard().Dispatch(input);
    public static bool ProcessKey(this UIManager ui, Key key, InputPhase phase = InputPhase.Press,
        bool shift = false, bool ctrl = false, bool alt = false, bool gui = false, bool repeat = false) =>
        ui.Keyboard().ProcessKey(key, phase, shift, ctrl, alt, gui, repeat);
}
