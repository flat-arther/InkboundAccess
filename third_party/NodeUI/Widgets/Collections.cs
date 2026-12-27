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
public sealed class Selection<TKey> where TKey : notnull
{
    private readonly HashSet<TKey> keys = new();
    public bool Multiple { get; }
    public Selection(bool multiple = false) => Multiple = multiple;
    public bool Contains(TKey key) => keys.Contains(key);
    public TKey[] Snapshot() => keys.ToArray();
    public bool Set(Widget owner, TKey key, bool selected)
    {
        if (selected == Contains(key)) return false;
        return owner.Perform("Selection", () =>
        {
            if (!Multiple && selected) keys.Clear();
            if (selected) keys.Add(key);
            else keys.Remove(key);
            owner.Refresh();
        }, (key, selected));
    }
}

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

/// <summary>Materializes one page. Supply a search provider for queries beyond that page.</summary>
public sealed class VirtualList : ListWidget, ICellPositionProvider
{
    readonly Func<int, Widget> create;
    private int start;
    public int Count { get; }
    public VirtualList(string id, int count, Func<int, Widget> create, int pageSize = 20) : base(id)
    {
        if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
        Count = count;
        PageSize = pageSize;
        this.create = create;
        if (count > 0) Load(0);
    }
    private void Load(int index)
    {
        int page = index / PageSize * PageSize;
        var rows = Enumerable.Range(page, Math.Min(PageSize, Count - page)).Select(create).ToArray();
        start = page;
        ReplaceChildren(rows, announce: false);
    }
    public string GetCellPositionString(Widget widget) => widget.Parent == this
        ? Host.T("position", ("index", start + widget.IndexInParent + 1), ("total", Count)) : "";
    private int Current => start + (GetFocusedChild()?.IndexInParent ?? 0);
    public bool GoTo(int index)
    {
        var manager = Manager;
        if (manager == null || index < 0 || index >= Count || manager.ActiveRoot != Root) return false;
        if (index < start || index >= start + Children.Count) Load(index);
        return manager.Focus(Children[index - start], new FocusOptions(AnnouncementMode.Always));
    }
    public override bool Navigate(int direction)
    {
        int index = Current + direction;
        if (WrapAround && Count > 0) index = (index + Count) % Count;
        return GoTo(index);
    }
    public override bool NavigatePage(int direction) => GoTo(Math.Max(0, Math.Min(Count - 1, Current + direction * PageSize)));
    public override bool NavigateToFirst() => GoTo(0);
    public override bool NavigateToLast() => GoTo(Count - 1);
}
