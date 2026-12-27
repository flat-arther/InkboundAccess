#nullable enable
namespace NodeUI;

public enum CheckState { Unchecked, Checked, Mixed }

/// <summary>Semantic facts for output adapters. Null indicates an inapplicable state.</summary>
public readonly struct AccessibilityState
{
    public bool Enabled { get; }
    public bool Visible { get; }
    public bool Focused { get; }
    public CheckState? Checked { get; }
    public bool? Expanded { get; }
    public bool? Selected { get; }
    public bool Busy { get; }
    public bool Required { get; }
    public string? ValidationError { get; }
    public bool Sensitive { get; }
    public bool ReadOnly { get; }

    internal AccessibilityState(Widget widget)
    {
        Enabled = widget.IsEnabled();
        Visible = !widget.IsHidden();
        Focused = widget.IsFocused;
        Checked = widget.CheckedState;
        Expanded = widget.ExpandedState;
        Selected = widget.IsCollectionSelected() ? true : widget.Selected.IsSet ? widget.Selected.Get() : null;
        Busy = widget.Busy.Get();
        Required = widget.Required.Get();
        ValidationError = widget.ValidationError.Get();
        Sensitive = widget is Widgets.EditBox { Sensitive: true };
        ReadOnly = widget is Widgets.EditBox editor && editor.ReadOnly;
    }
}

public partial class Widget
{
    public AccessibilityState GetAccessibilityState() => new(this);
    public virtual CheckState? CheckedState => null;
    public virtual bool? ExpandedState => IsLeaf() ? null : Expanded;

    public Dynamic<bool> Busy { get; set; }
    public Dynamic<bool> Selected { get; set; }
    public Dynamic<bool> Required { get; set; }
    public Dynamic<string> ValidationError { get; set; }
    public object? DataKey { get; set; }
}

/// <summary>Snapshot for assistive output. Never exposes a sensitive edit buffer.</summary>
public sealed class AccessibleNode
{
    public string Id { get; }
    public string FocusKey { get; }
    public string? Role { get; }
    public int Depth { get; }
    public AccessibilityState State { get; }
    public SpeechInfo Info { get; }
    public string[] Actions { get; }

    public AccessibleNode(Widget widget)
    {
        Id = widget.Id;
        FocusKey = widget.EffectiveFocusKey;
        Role = widget.Role;
        for (var parent = widget.Parent; parent != null; parent = parent.Parent) Depth++;
        State = widget.GetAccessibilityState();
        Info = widget.GetInfo();
        if (State.Sensitive) Info.Value = "";
        var actions = new System.Collections.Generic.List<string>();
        foreach (var action in widget.Actions)
            if (widget.CanRun(action, new InputEvent { Target = widget, CurrentTarget = widget,
                ActionId = action.Id, ActionPhase = action.Phase })) actions.Add(action.Id);
        Actions = actions.ToArray();
    }
}

public enum Verbosity { Minimal, Standard, Detailed }
