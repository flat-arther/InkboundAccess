#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace NodeUI.Widgets;

public sealed class TriStateCheckbox : ValueWidget<CheckState>
{
    public TriStateCheckbox(string id) : base(id)
    {
        Role = "checkbox";
        Bind(new InputBinding { Id = "Toggle", Key = Key.Space, Description = "action.toggle", AllowRepeat = false,
            Action = e => { e.Prevent(); SetValue(GetRawValue() == CheckState.Checked ? CheckState.Unchecked : CheckState.Checked); } });
    }
    public override CheckState? CheckedState => GetRawValue();
    public override string GetValue() => Value.Get() ?? "";
}

/// <summary>Selection lives independently of focus and survives row virtualization.</summary>
public sealed class Selection<TKey>(bool multiple = false)
    : SelectionModel<TKey>(multiple ? SelectionMode.Multiple : SelectionMode.Single) where TKey : notnull { }

public sealed class RadioButton : Button
{
    private readonly Selection<string> group;
    public RadioButton(string id, Selection<string> group) : base(id)
    {
        if (group.Multiple) throw new ArgumentException("Radio groups require single selection.", nameof(group));
        this.group = group;
        Role = "radio";
    }
    public override CheckState? CheckedState => group.Contains(Id) ? CheckState.Checked : CheckState.Unchecked;
    public override bool Activate(InputEvent? input = null)
    {
        if (!group.Set(this, Id, true)) return false;
        if (HasFocus) Announce(SpeechElement.State);
        return true;
    }
}
