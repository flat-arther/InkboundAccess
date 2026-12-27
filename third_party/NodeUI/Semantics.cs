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
