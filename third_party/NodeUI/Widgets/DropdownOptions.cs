#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace NodeUI.Widgets;

public partial class Dropdown
{
    private Dictionary<string,DropdownOption> byId = new();
    private string? preservedLabel;
    private bool CanOpen => _options.Any(o => !o.Hidden.Get()) || OptionsProvider != null;
    private string OptionKey(string id) => EffectiveFocusKey + ":option:" + id;
    public bool Virtualize { get; set; }
    public PaginationOptions Pagination { get => List.Pagination; set => List.Pagination = value; }

    public void AddOption(DropdownOption option) => SetOptions(_options.Concat(new[] {option}));
    public void RemoveOption(string id) => SetOptions(_options.Where(o => o.Id != id));
    public void UpdateOption(string id, DropdownOption option) => SetOptions(_options.Select(o => o.Id == id ? option : o));
    public void MoveOption(string id,int index)
    {
        var rows = _options.ToList();
        var option = byId[id];
        rows.Remove(option);
        rows.Insert(index,option);
        SetOptions(rows);
    }
    public void SyncOptions(IEnumerable<DropdownOption> options) => SetOptions(options);

    private Widget CreateRow(DropdownOption option)
    {
        string id = option.Id;
        var row = new Button(RowId(id)) { DataKey = id, FocusKey = OptionKey(id), Role = "option", ExpansionMode = ExpansionMode.None };
        row.Speech.Role = false;
        row.RegisterAction(new UIAction { Id = "ToggleOption", Description = "action.toggle",
            Available = () => List.Selection.Multiple, When = _ => List.Selection.Multiple,
            AllowRepeat = false, Action = e => { e.Prevent(); row.Activate(e); } });
        row.Selected = new Dynamic<bool>(() => List.Selection.Contains(id));
        row.Listen(row.OnActivation,e =>
        {
            if (e.When == EventWhen.Before && (!byId.TryGetValue(id,out var current) || !Pick(current,e.Input))) e.Prevent();
        });
        row.FocusChanging += (_,e) => {
            if (e.Source == row && byId.TryGetValue(id,out var current) && !Signal("OptionFocus",true,OptionFocusing,current)) e.Cancel();
        };
        row.Listen(row.OnFocus,e =>
        {
            if (!byId.TryGetValue(id,out var current)) return;
            if (e.Direction == FocusDirection.Enter && e.When == EventWhen.Before)
            {
                ActiveOption = current;
                Signal("OptionFocus",false,OptionFocused,current);
                Signal("Preview",false,PreviewChanged,current);
            }
            Emit(_optionFocus,new OptionFocusEvent { When = e.When, Direction = e.Direction, OptionId = id, Value = current.Value });
        });
        UpdateRow(row,option);
        return row;
    }

    private static void UpdateRow(Widget row, DropdownOption option)
    {
        row.Label = option.Label;
        row.Enabled = option.Enabled;
        row.Hidden = option.Hidden;
        row.Description = new Dynamic<string>(() => !option.Enabled.Get(true) && option.DisabledReason.IsSet
            ? option.DisabledReason.Get() : option.Description.Get());
    }

    private void ReconcileOptions(IEnumerable<DropdownOption> options)
    {
        var next = options.Select((o,i) => new DropdownOption {
            Id = o.Id ?? (i+1).ToString(), Label = o.Label, Value = o.Value ?? o.Id ?? (i+1).ToString(),
            Enabled = o.Enabled, Hidden = o.Hidden, Description = o.Description, Keywords = o.Keywords,
            DisabledReason = o.DisabledReason
        }).ToList();
        var lookup = next.ToDictionary(o => o.Id);
        if (Virtualize && !List.PagingEnabled) throw new InvalidOperationException("Configure pagination before virtualizing options.");
        if (!Signal("Options",true,OptionsChanging,next)) return;
        CancelLoading();
        int oldIndex = SelectedIndex;
        var pending = List.Selection.Snapshot();
        if (SelectedOption != null) preservedLabel = SelectedOption.Label.Get();
        byId = lookup;
        _options.Clear();
        _options.AddRange(next);
        if (MissingSelection != MissingSelectionBehavior.PreserveValue || selectedIds.All(lookup.ContainsKey))
        {
            selectedIds = selectedIds.Where(lookup.ContainsKey).ToArray();
            if (oldIndex >= 0 && selectedIds.Length == 0 && MissingSelection != MissingSelectionBehavior.Clear)
            {
                var fallback = next.Where(o => !o.Hidden.Get() && o.Enabled.Get(true));
                if (MissingSelection == MissingSelectionBehavior.NearestAvailable)
                    fallback = fallback.OrderBy(o => Math.Abs(next.IndexOf(o)-oldIndex));
                selectedIds = fallback.Take(1).Select(o => o.Id).ToArray();
            }
            SelectedId = selectedIds.FirstOrDefault();
            RawValue = List.Selection.Multiple ? selectedIds.Select(i => lookup[i].Value).ToArray() : SelectedOption?.Value;
        }
        List.Selection.Reset(IsOpen ? pending.Where(lookup.ContainsKey) : selectedIds);
        ActiveOption = ActiveOption != null && lookup.TryGetValue(ActiveOption.Id,out var active) ? active : null;
        if (Virtualize)
        {
            List.SearchIndices = query => next.Select((o,i) => (o,i)).Where(x => !x.o.Hidden.Get() &&
                (TypeaheadSearch.MatchSearchText(x.o.Label.Get(),query) != null ||
                TypeaheadSearch.MatchSearchText(SearchDescription(x.o,List.SearchDescriptions),query) != null)).Select(x => x.i);
            List.SetPageSource(next.Count,i => CreateRow(next[i]));
        }
        else
        {
            if (List.HasPageSource) List.ClearPageSource();
            List.SyncChildren(next,o => OptionKey(o.Id),CreateRow,UpdateRow);
        }
        if (IsOpen && !next.Any(o => !o.Hidden.Get())) CloseCore(DropdownCloseReason.Programmatic,true,true);
        Signal("Options",false,OptionsChanged,Options);
    }

    private static string SearchDescription(DropdownOption option, bool descriptions) =>
        string.Join(" ", (option.Keywords ?? Array.Empty<string>()).Concat(new[] { descriptions ? option.Description.Get() : "" }));

    private bool FocusChoice()
    {
        var option = SelectedOption;
        if (option == null || option.Hidden.Get()) option = _options.FirstOrDefault(o => !o.Hidden.Get());
        if (option == null || Manager == null) return false;
        if (List.HasPageSource) return List.GoToIndex(_options.IndexOf(option));
        return Manager != null && Manager.SetFocus(List.GetChildById(RowId(option.Id)));
    }

    public Func<CancellationToken,Task<IEnumerable<DropdownOption>>>? OptionsProvider { get; set; }
    private CancellationTokenSource? request;
    public bool IsLoading => request != null;
    public bool LoadFailed { get; private set; }
    public event EventHandler<OperationEvent>? Loading, Loaded, LoadingFailed;
    public void CancelLoading()
    {
        var previous = request;
        request = null;
        previous?.Cancel();
        previous?.Dispose();
    }
    public void ReloadOptions()
    {
        if (OptionsProvider == null || Manager == null || !Signal("Load",true,Loading)) return;
        CancelLoading();
        request = new CancellationTokenSource();
        LoadFailed = false;
        if (HasFocus) Deliver(Services.T("dropdown.loading"));
        _ = LoadOptions(Manager,request.Token);
    }
    private async Task LoadOptions(UIManager manager,CancellationToken token)
    {
        DropdownOption[]? options;
        try { options = (await OptionsProvider!(token).ConfigureAwait(false)).ToArray(); }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
        catch { options = null; }
        if (token.IsCancellationRequested) return;
        manager.PostEdit(() =>
        {
            if (token.IsCancellationRequested || Destroyed || Manager != manager) return;
            request?.Dispose();
            request = null;
            LoadFailed = options == null;
            if (options == null)
            {
                if (HasFocus) Deliver(Services.T("dropdown.failed"));
                Signal("LoadFailed",false,LoadingFailed);
                return;
            }
            SetOptions(options);
            Signal("Load",false,Loaded);
            if (!options.Any(o => !o.Hidden.Get()))
            {
                if (HasFocus) Deliver(Services.T("dropdown.empty"));
            }
            else if (IsFocused && !IsOpen) Open();
        });
    }
}

public sealed class DropdownOption<T> : DropdownOption where T : notnull
{
    public new T Value
    {
        get => (T)base.Value!;
        set => base.Value = value;
    }
    public DropdownOption(string id, Dynamic<string> label, T value)
    {
        Id = id;
        Label = label;
        Value = value;
    }
}

public class Dropdown<T> : Dropdown where T : notnull
{
    public Dropdown(string? id = null, IEnumerable<DropdownOption<T>>? options = null) : base(id,options)
    {
        SelectionChanged += (_,_) => TypedSelectionChanged?.Invoke(SelectedValues);
    }
    public event Action<IReadOnlyList<T>>? TypedSelectionChanged;
    public IReadOnlyList<T> SelectedValues => SelectionMode == SelectionMode.Single
        ? SelectedId == null ? Array.Empty<T>() : new[] { (T)RawValue! }
        : (RawValue as object[] ?? Array.Empty<object>()).Cast<T>().ToArray();
    public T? SelectedValue
    {
        get => SelectedValues.FirstOrDefault();
        set => SetValue(value);
    }
    public void AddOption(string id,string label,T value) => AddOption(new DropdownOption<T>(id,label,value));
    public bool SetSelectedValues(IEnumerable<T> values, bool silent = false)
    {
        var ids = new List<string>();
        foreach (var value in values)
        {
            var choice = Options.FirstOrDefault(o => Equals(o.Value,value));
            if (choice == null) return false;
            ids.Add(choice.Id);
        }
        return SetSelectedIds(ids,silent);
    }
}
