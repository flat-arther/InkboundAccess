#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace NodeUI.Widgets;

public enum SelectionMode { None, Single, Multiple, Extended }

public sealed class SelectionChange<TKey>(TKey[] previous, TKey[] proposed) : EventArgs
{
    public IReadOnlyList<TKey> Previous { get; } = Array.AsReadOnly(previous);
    public IReadOnlyList<TKey> Proposed { get; } = Array.AsReadOnly(proposed);
    public bool Cancel { get; set; }
}

public class SelectionModel<TKey> where TKey : notnull
{
    private HashSet<TKey> keys = new();
    private bool changing;
    private SelectionMode mode;
    public SelectionModel(SelectionMode mode = SelectionMode.Single) => Mode = mode;
    public SelectionMode Mode
    {
        get => mode;
        set
        {
            mode = value;
            if (mode == SelectionMode.None) keys.Clear();
            else if (!Multiple && keys.Count > 1) keys = new HashSet<TKey>(keys.Take(1));
        }
    }
    public bool Multiple => Mode is SelectionMode.Multiple or SelectionMode.Extended;
    public int MinSelections { get; set; }
    public int MaxSelections { get; set; } = int.MaxValue;
    public bool AllowEmptySelection { get; set; } = true;
    public event EventHandler<SelectionChange<TKey>>? SelectionChanging, SelectionChanged;
    public event EventHandler? SelectionRejected, SelectionLimitReached;
    public bool Contains(TKey key) => keys.Contains(key);
    public TKey[] Snapshot() => keys.ToArray();
    public bool Set(Widget owner, TKey key, bool selected)
    {
        if (selected == Contains(key)) return false;
        return Replace(owner, selected ? Multiple ? keys.Concat(new[] {key}) : new[] {key} : keys.Where(k => !EqualityComparer<TKey>.Default.Equals(k,key)));
    }
    public bool Clear(Widget owner) => Replace(owner, Array.Empty<TKey>());
    public bool Toggle(Widget owner, TKey key) => Set(owner, key, !Contains(key));
    internal void Reset(IEnumerable<TKey> values) => keys = new HashSet<TKey>(values);
    public bool Replace(Widget owner, IEnumerable<TKey> values)
    {
        var next = new HashSet<TKey>(values);
        if (changing || keys.SetEquals(next)) return false;
        if (Mode == SelectionMode.None || next.Count > MaxSelections || !Multiple && next.Count > 1 ||
            next.Count < MinSelections || !AllowEmptySelection && next.Count == 0)
        {
            if (next.Count > MaxSelections) SelectionLimitReached?.Invoke(this, EventArgs.Empty);
            SelectionRejected?.Invoke(this, EventArgs.Empty);
            return false;
        }
        var change = new SelectionChange<TKey>(Snapshot(),next.ToArray());
        changing = true;
        try
        {
            SelectionChanging?.Invoke(this, change);
            if (change.Cancel || !owner.Perform("Selection", () => { keys = next; owner.Refresh(); }, change)) return false;
        }
        finally { changing = false; }
        SelectionChanged?.Invoke(this,change);
        return true;
    }
}

public abstract partial class CollectionContainer
{
    private SelectionModel<string>? selection;
    private string? anchor;
    public SelectionModel<string> Selection => selection ??= new(SelectionMode.None);
    public SelectionMode SelectionMode
    {
        get => selection?.Mode ?? SelectionMode.None;
        set
        {
            Selection.Mode = value;
            if (GetBinding("SelectToggle") != null) return;
            void AddKey(string id, Key key, bool ctrl, bool shift, Func<bool> available, Action run) =>
                Bind(new InputBinding { Id = id, Key = key, Ctrl = ctrl, Shift = shift, Group = InputBindingGroups.Navigation,
                    Description = "action." + id, Available = available, When = _ => available(),
                    Action = e => { e.Prevent(); run(); } });
            AddKey("SelectToggle",Key.Space,true,false, () => SelectionMode != SelectionMode.None, () => ToggleCurrentSelection());
            AddKey("SelectRow",Key.Space,false,false, () => SelectionMode != SelectionMode.None, () => ToggleCurrentSelection());
            AddKey("SelectRows",Key.A,true,false, () => Selection.Multiple, () => SelectAllRows());
            AddKey("ExtendUp",Key.UpArrow,false,true, () => SelectionMode == SelectionMode.Extended, () => ExtendSelection(-1));
            AddKey("ExtendDown",Key.DownArrow,false,true, () => SelectionMode == SelectionMode.Extended, () => ExtendSelection(1));
        }
    }
    public Func<Widget,string>? SelectionKey { get; set; }
    private string KeyFor(Widget row) => SelectionKey?.Invoke(row) ??
        (this is DataTable && row is DataTableCell { RowIndex: > 0 } ? row.Parent.EffectiveFocusKey : row.EffectiveFocusKey);
    internal bool SelectedRow(Widget row) => selection != null && selection.Contains(KeyFor(row));
    private IEnumerable<Widget> SelectableRows()
    {
        if (this is RowCollection)
        {
            foreach (var row in AllNavigationRows()) if (row.IsEnabled()) yield return row;
            yield break;
        }
        int count = TotalItems;
        for (int i = 0; i < count; i++)
            if (PageTarget(i) is Widget row && row.IsEnabled() && !row.IsHidden()) yield return row;
    }
    internal void ResetSelectionAnchor() => anchor = null;
    public bool SelectAllRows()
    {
        if (!Selection.Multiple) return false;
        var rows = this is Grid grid ? grid.SelectionCells() : SelectableRows();
        return Selection.Replace(this,rows.Select(KeyFor));
    }
    public bool ToggleCurrentSelection()
    {
        var row = Manager?.FocusedWidget;
        if (row == null || !Contains(row) || !row.IsEnabled() || RowOf(row) < 0) return false;
        anchor = KeyFor(row);
        return Selection.Toggle(this,anchor);
    }
    public bool ExtendSelection(int direction)
    {
        if (SelectionMode != SelectionMode.Extended || !HasFocus || direction is not (-1 or 1)) return false;
        var rows = SelectableRows().ToList();
        int i = rows.IndexOf(Manager!.FocusedWidget);
        if (i < 0 || i+direction < 0 || i+direction >= rows.Count) return false;
        int first = rows.FindIndex(r => KeyFor(r) == anchor);
        if (first < 0) { first = i; anchor = KeyFor(rows[i]); }
        int last = i+direction;
        if (!Manager.SetFocus(rows[last],direction: direction)) return false;
        return Selection.Replace(this,rows.Skip(Math.Min(first,last)).Take(Math.Abs(last-first)+1).Select(KeyFor));
    }
}
