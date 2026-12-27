#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace NodeUI.Widgets;

public enum PaginationMode { None, Automatic, Manual }

public sealed class PaginationOptions
{
    public PaginationMode Mode { get; }
    public int PageSize { get; }
    public bool AnnouncePage { get; }
    public PaginationOptions(PaginationMode mode = PaginationMode.Automatic, int pageSize = 20, bool announcePage = true)
    {
        if (pageSize < 1) throw new ArgumentOutOfRangeException(nameof(pageSize));
        Mode = mode;
        PageSize = pageSize;
        AnnouncePage = announcePage;
    }
}

public sealed class PageChange
{
    public CollectionContainer Owner { get; }
    public int PreviousPage { get; }
    public int Page { get; }
    internal bool Cancelled;
    internal ActionOrigin Origin;
    internal PageChange(CollectionContainer owner, int previousPage, int page)
        => (Owner, PreviousPage, Page) = (owner, previousPage, page);
}

/// <summary>Logical pages over a collection's navigation order. Page numbers start at one.</summary>
public abstract partial class CollectionContainer : Container
{
    private int remembered = 1;
    private bool previewing;
    private static readonly PaginationOptions Disabled = new(PaginationMode.None);
    private PaginationOptions pagination = Disabled;

    protected CollectionContainer(string? id, bool navigation = false) : base(id, navigation) { }

    public PaginationOptions Pagination
    {
        get => pagination;
        set
        {
            if (this is RowCollection rows && rows.HasPageSource)
                throw new InvalidOperationException("Clear the page source before reconfiguring pagination.");
            pagination = value ?? throw new ArgumentNullException(nameof(value));
            remembered = 1;
        }
    }
    internal bool PagingEnabled => Pagination.Mode != PaginationMode.None;
    protected bool ManualPaging => Pagination.Mode == PaginationMode.Manual;
    public abstract int TotalItems { get; }
    protected internal abstract int RowOf(Widget? target);
    protected abstract Widget? PageTarget(int row);
    public int PageCount
    {
        get
        {
            int count = PagingEnabled ? TotalItems : 0;
            return count == 0 ? 0 : 1 + (count - 1) / Pagination.PageSize;
        }
    }
    private int PageFor(int index) => index / Pagination.PageSize + 1;
    public int CurrentPage
    {
        get
        {
            if (!PagingEnabled) return 0;
            int index = HasFocus ? RowOf(Manager?.FocusedWidget) : -1;
            return index >= 0 ? PageFor(index) : Math.Min(remembered, PageCount);
        }
    }
    protected int FirstNavigationIndex => ManualPaging ? Math.Max(0, CurrentPage - 1) * Pagination.PageSize : 0;
    protected int LastNavigationIndex => ManualPaging
        ? FirstNavigationIndex + Math.Min(Pagination.PageSize, TotalItems - FirstNavigationIndex) - 1
        : TotalItems - 1;

    public bool NextPage() => CurrentPage < PageCount && GoToPage(CurrentPage + 1);
    public bool PreviousPage() => GoToPage(CurrentPage - 1);
    public bool FirstPage() => GoToPage(1);
    public bool LastPage() => GoToPage(PageCount);
    public bool GoToPage(int page)
    {
        if (page < 1 || page > PageCount || page == CurrentPage) return false;
        int start = (page - 1) * Pagination.PageSize;
        int length = Math.Min(Pagination.PageSize, TotalItems - start);
        for (int offset = 0; offset < length; offset++)
            if (this is RowCollection rows && rows.HasPageSource || PageTarget(start + offset) != null)
                return GoToIndex(start + offset);
        return false;
    }

    public virtual bool GoToIndex(int index)
    {
        if (Manager == null || Manager.ActiveRoot != Root || index < 0 || index >= TotalItems) return false;
        var target = PageTarget(index);
        if (target == null) return false;
        if (target.Expanded) target.ClearDescent();
        return Manager != null && Manager.SetFocus(target);
    }

    internal void RememberPage(int page) => remembered = page;

    internal PageChange? PreparePage(Widget target, int direction, ActionOrigin origin, bool canCancel)
    {
        int index = RowOf(target);
        if (index < 0) return null;
        int page = PageFor(index);
        if (!canCancel || !HasFocus)
        {
            RememberPage(page);
            return null;
        }
        if (page == CurrentPage) return null;
        return PreviewPage(page, origin, ManualPaging && direction != 0);
    }

    protected PageChange PreviewPage(int page, ActionOrigin origin, bool blocked = false)
    {
        var change = new PageChange(this, CurrentPage, page) { Origin = origin };
        if (blocked || previewing) change.Cancelled = true;
        else
        {
            previewing = true;
            try { change.Cancelled = !Route("Page", true, change, origin); }
            finally { previewing = false; }
        }
        return change;
    }

    internal int LastSpokenPage;
    internal bool ShouldSpeakPage(Widget? target, bool entering) =>
        PagingEnabled && Pagination.AnnouncePage && (entering || CurrentPage != LastSpokenPage)
        && PageCount > 1 && RowOf(target) >= 0;
}

/// <summary>Lists, trees and individual branches can optionally materialize a single page.</summary>
public abstract partial class RowCollection : CollectionContainer
{
    protected RowCollection(string? id, bool navigation = false) : base(id, navigation) { }
    public override int TotalItems => HasPageSource ? sourceCount : AllNavigationRows().Count;
    protected internal override int RowOf(Widget? target)
    {
        var rows = HasPageSource ? null : AllNavigationRows();
        for (var w = target; w != null && w != this; w = w.Parent)
        {
            if (HasPageSource)
            {
                if (w.Parent == this) return start + w.IndexInParent;
                continue;
            }
            int index = rows!.IndexOf(w);
            if (index >= 0) return index;
        }
        return -1;
    }

    protected override Widget? PageTarget(int row) =>
        HasPageSource ? Children.ElementAtOrDefault(row - start) : AllNavigationRows().ElementAtOrDefault(row);

    internal List<Widget> NavigationWindow(List<Widget> rows)
    {
        if (!ManualPaging || HasPageSource) return rows;
        int skip = Math.Max(0, CurrentPage - 1) * Pagination.PageSize;
        return rows.Skip(skip).Take(Pagination.PageSize).ToList();
    }

    protected virtual bool NavigateRows(int direction) => base.Navigate(direction);
    protected virtual bool JumpRows(int direction) => base.NavigatePage(direction);
    public override bool Navigate(int direction) => Move(direction, false);
    public override bool NavigatePage(int direction) => Move(direction, true);
    public override bool NavigateToFirst() => HasPageSource && !ManualPaging ? GoToIndex(0) : base.NavigateToFirst();
    public override bool NavigateToLast() => HasPageSource && !ManualPaging ? GoToIndex(TotalItems - 1) : base.NavigateToLast();

    private bool Move(int direction, bool jump)
    {
        if (direction != 1 && direction != -1) throw new ArgumentOutOfRangeException(nameof(direction));
        if (!HasPageSource || ManualPaging || !HasFocus || sourceCount == 0)
            return jump ? JumpRows(direction) : NavigateRows(direction);
        // Inline descendants share the source page with their parent.
        if (!jump)
        {
            var visible = NavigationRows();
            int local = visible.IndexOf(Manager!.FocusedWidget!);
            if (local >= 0 && local + direction >= 0 && local + direction < visible.Count)
                return NavigateRows(direction);
        }
        int current = RowOf(Manager?.FocusedWidget);
        long next = current + (long)direction * (jump ? PageSize : 1);
        if (jump) next = Math.Max(0, Math.Min(sourceCount - 1, next));
        bool wrap = next < 0 || next >= sourceCount;
        if (wrap && !WrapAround) return false;
        int index = (int)((next + sourceCount) % sourceCount);
        if (index == current || !GoToIndex(index)) return false;
        if (wrap) EmitNavigationWrap(direction);
        return true;
    }
}
