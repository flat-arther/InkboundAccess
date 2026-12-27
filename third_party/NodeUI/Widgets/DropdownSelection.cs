#nullable disable warnings
using System;
using System.Collections.Generic;
using System.Linq;

namespace NodeUI.Widgets;

public enum DropdownCloseReason { Confirmed, Cancelled, FocusLost, Programmatic, OwnerRemoved }
public enum SelectionCommitMode { OnConfirm, Immediate, OnClose, Explicit }
public enum MissingSelectionBehavior { Clear, FirstAvailable, NearestAvailable, PreserveValue }

public partial class Dropdown
{
    private string[] selectedIds = Array.Empty<string>();
    private bool applying;
    public IReadOnlyList<string> SelectedIds => Array.AsReadOnly(selectedIds);
    public IReadOnlyList<string> PendingIds => IsOpen ? List.Selection.Snapshot() : SelectedIds;
    public DropdownOption SelectedOption => _options.FirstOrDefault(o => o.Id == SelectedId);
    public DropdownOption ActiveOption { get; private set; }
    public DropdownCloseReason? LastCloseReason { get; private set; }
    public SelectionCommitMode CommitMode { get; set; }
    public MissingSelectionBehavior MissingSelection { get; set; }
    public string Placeholder { get; set; } = "";
    public Func<IReadOnlyList<DropdownOption>,string> SelectionSummary { get; set; }
    public SelectionMode SelectionMode
    {
        get => List.Selection.Mode;
        set
        {
            if (IsOpen || value == SelectionMode.None || value == SelectionMode.Single && selectedIds.Length > 1)
                throw new InvalidOperationException("Configure a compatible selection mode while closed.");
            List.SelectionMode = value;
        }
    }
    public int MinSelections { get => List.Selection.MinSelections; set => List.Selection.MinSelections = value; }
    public int MaxSelections { get => List.Selection.MaxSelections; set => List.Selection.MaxSelections = value; }
    public bool AllowEmptySelection { get => List.Selection.AllowEmptySelection; set => List.Selection.AllowEmptySelection = value; }
    public event EventHandler<OperationEvent> Opening, Opened, Closing, Closed, Committing, Committed, Cancelling, Cancelled,
        Clearing, Cleared, OptionFocusing, OptionFocused, OptionActivating, OptionActivated, OptionsChanging, OptionsChanged, PreviewChanged;
    public event EventHandler<SelectionChange<string>> SelectionChanging, SelectionChanged;
    public event EventHandler SelectionRejected, SelectionLimitReached;

    private bool Signal(string action, bool before, EventHandler<OperationEvent> handler, object detail = null)
    {
        if (handler == null) return !Destroyed;
        var e = new OperationEvent(this,action,detail,before,ActionOrigin.Programmatic);
        handler(this,e);
        return !e.Cancelled && !Destroyed;
    }

    private void ConfigureChoices()
    {
        List.SelectionKey = row => row.DataKey as string ?? row.EffectiveFocusKey;
        List.TypeToFindCandidateProvider = descriptions => List.GetVisibleChildren().Select((row,index) =>
            new SearchCandidate(row, row.GetLabel(),index+1, SearchDescription(byId[(string)row.DataKey],descriptions)));
        SelectionMode = SelectionMode.Single;
        // The option handles Space. Ctrl+Space and ranges use the list's selection model.
        List.Unbind("SelectRow");
        List.GetBinding("SelectRows").Action = e =>
        {
            e.Prevent();
            List.Selection.Replace(List,_options.Where(o => !o.Hidden.Get() && o.Enabled.Get(true)).Select(o => o.Id));
        };
        List.GetBinding("SelectToggle").When = _ => List.Selection.Multiple;
        List.GetBinding("SelectToggle").Available = () => List.Selection.Multiple;
        List.Selection.SelectionChanged += (_,change) =>
        {
            if (!IsOpen) return;
            if (CommitMode == SelectionCommitMode.Immediate && !CommitPending(false)) List.Selection.Reset(change.Previous);
            Signal("Preview",false,PreviewChanged,PendingIds);
            Manager?.Refocus();
        };
        List.Selection.SelectionRejected += (_,_) => RejectSelection();
        List.Selection.SelectionLimitReached += (_,_) => SelectionLimitReached?.Invoke(this,EventArgs.Empty);
        Bind(new InputBinding { Id = "OpenAlt", Key = Key.DownArrow, Alt = true, Description = "action.open",
            When = _ => !IsOpen && CanOpen, Action = e => { e.Prevent(); Open(); } });
        List.Bind(new InputBinding { Id = "CloseAlt", Key = Key.UpArrow, Alt = true, Description = "action.cancel",
            Action = e => { e.Prevent(); if (CommitMode == SelectionCommitMode.OnClose) Close(); else Cancel(); } });
        foreach (bool backwards in new[] { false,true })
            List.Bind(new InputBinding { Id = backwards ? "PreviousControl" : "NextControl", Key = Key.Tab, Shift = backwards,
                Description = backwards ? "action.previous_stop" : "action.next_stop",
                Action = e => { e.Prevent(); LeaveByTab(backwards ? -1 : 1); } });
        OnUnmounted.Subscribe(_ => {
            CancelLoading();
            if (IsOpen) CloseCore(DropdownCloseReason.OwnerRemoved,false,true);
        });
    }

    private void LeaveByTab(int direction)
    {
        if (!Close(false)) return;
        var manager = Manager;
        if (manager == null || !HasFocus) return;
        for (var p = Parent; p != null; p = p.Parent)
            if (p is Panel panel && panel.Navigate(direction)) return;
        manager.SetFocus(this);
    }

    private string Summary()
    {
        if (selectedIds.Length == 0) return Placeholder;
        var selected = _options.Where(o => selectedIds.Contains(o.Id)).ToArray();
        if (SelectionSummary != null) return SelectionSummary(selected);
        if (selected.Length == 0) return preservedLabel ?? Placeholder;
        if (selected.Length == 1) return selected[0].Label.Get() ?? "";
        return Host.T("dropdown.selected", ("count",selected.Length));
    }

    private void BeginSession()
    {
        List.ResetSelectionAnchor();
        List.Selection.Reset(selectedIds);
    }
    public bool Cancel()
    {
        if (!IsOpen || !Signal("Cancel",true,Cancelling) || !CloseCore(DropdownCloseReason.Cancelled)) return false;
        Signal("Cancel",false,Cancelled);
        return true;
    }

    private bool Pick(DropdownOption option, InputEvent input)
    {
        if (!IsOpen || !Signal("Option",true,OptionActivating,option)) return false;
        bool ok;
        if (List.Selection.Multiple && input?.Key == Key.Space)
        {
            ok = List.ToggleCurrentSelection();
        }
        else
        {
            if (!List.Selection.Multiple) List.Selection.Reset(new[] { option.Id });
            ok = CommitMode == SelectionCommitMode.Explicit || CommitPending(true);
            if (!Destroyed && !ok && !List.Selection.Multiple) List.Selection.Reset(selectedIds);
        }
        if (ok) Signal("Option",false,OptionActivated,option);
        return ok;
    }

    public bool Commit() => IsOpen && CommitPending(true);
    private bool CommitPending(bool close)
    {
        var ids = List.Selection.Snapshot();
        if (!Signal("Commit",true,Committing,ids)) return false;
        if (!Apply(ids,false,close && CloseOnSelect,true)) return false;
        Signal("Commit",false,Committed,ids);
        return true;
    }

    public bool SetSelectedIds(IEnumerable<string> ids, bool silent = false) =>
        Apply(ids.Distinct().ToArray(), silent, !silent && CloseOnSelect, false);

    private bool RejectSelection()
    {
        SelectionRejected?.Invoke(this, EventArgs.Empty);
        if (HasFocus) Deliver(Host.T("dropdown.rejected"));
        return false;
    }

    private void WithFocusKey(Action action)
    {
        var manager = Manager;
        var old = manager?.FocusRestoreKeyOverride;
        if (manager != null) manager.FocusRestoreKeyOverride = EffectiveFocusKey;
        try { action(); }
        finally { if (manager != null) manager.FocusRestoreKeyOverride = old; }
    }

    private bool Apply(string[] ids, bool silent, bool close, bool confirm)
    {
        if (applying && !silent || Destroyed || !silent && (!IsEnabled() || IsHidden())) return false;
        var choices = ids.Select(id => byId.TryGetValue(id,out var o) ? o : null).ToArray();
        if (choices.Any(o => o == null)) return false;
        if (!List.Selection.Multiple && ids.Length > 1) return false;
        if (!silent)
        {
            if (ids.Length > MaxSelections) SelectionLimitReached?.Invoke(this,EventArgs.Empty);
            if (ids.Length > MaxSelections || ids.Length < MinSelections || ids.Length == 0 && (!AllowEmptySelection || Required.Get())
                || choices.Any(o => !selectedIds.Contains(o.Id) && (!o.Enabled.Get(true) || o.Hidden.Get()))) return RejectSelection();
        }
        if (selectedIds.SequenceEqual(ids))
        {
            if (close && IsOpen && !CloseCore(DropdownCloseReason.Confirmed)) return false;
            return confirm;
        }
        var old = RawValue;
        var value = List.Selection.Multiple ? choices.Select(o => o.Value).ToArray() : choices.FirstOrDefault()?.Value;
        var change = new SelectionChange<string>(selectedIds,ids);
        var manager = Manager;
        bool previousApplying = applying;
        applying = true;
        try
        {
            if (!silent)
            {
                if (ids.Length == 0 && !Signal("Clear",true,Clearing)) return false;
                SelectionChanging?.Invoke(this,change);
                if (change.Cancel || Destroyed) return false;
                var e = new ValueChangeEvent { When = EventWhen.Before, OldValue = old, Value = value };
                WithFocusKey(() => Emit(OnValueChange,e));
                if (Destroyed) { if (!e.Prevented) manager?.Refocus(); return !e.Prevented; }
                if (e.Prevented || choices.Any(o => !byId.ContainsKey(o.Id))) return false;
            }
            selectedIds = ids.ToArray();
            SelectedId = ids.FirstOrDefault();
            RawValue = value;
            List.Selection.Reset(ids);
            if (silent) return true;
            WithFocusKey(() => ValueSetter?.Invoke(value));
        }
        finally { applying = previousApplying; }
        if (Destroyed) { manager?.Refocus(); return true; }
        Manager?.TypeToFind.ClearForAction();
        int revision = _openRevision;
        DeferCompletion(() =>
        {
            WithFocusKey(() => Emit(OnValueChange,new ValueChangeEvent { When = EventWhen.After, OldValue = old, Value = value }));
            if (Destroyed) return;
            SelectionChanged?.Invoke(this,change);
            if (ids.Length == 0) Signal("Clear",false,Cleared);
            if (close && IsOpen && revision == _openRevision) CloseCore(DropdownCloseReason.Confirmed);
        });
        return true;
    }
}
