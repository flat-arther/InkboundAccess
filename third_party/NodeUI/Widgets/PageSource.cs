#nullable disable warnings
using System;
using System.Collections.Generic;
using System.Linq;

namespace NodeUI.Widgets;

/// <summary>Complete on the host UI thread. A superseded request returns false.</summary>
public sealed class PageRequest
{
    private readonly RowCollection owner;
    public int Start { get; }
    public int Count { get; }
    internal int Index { get; }
    internal PageChange Change { get; }
    internal Widget Anchor { get; }
    internal PageRequest(RowCollection owner, int index, int start, int count, PageChange change)
    {
        this.owner = owner;
        (Index, Start, Count, Change) = (index, start, count, change);
        Anchor = owner.Manager?.FocusedWidget;
    }
    public void Cancel() => owner.CancelPageRequest(this);
    public bool Complete(IEnumerable<Widget> rows) => owner.CompletePage(this, rows);
}

public abstract partial class RowCollection
{
    private Action<PageRequest> load;
    private PageRequest pending;
    private int sourceCount;
    private int start;
    public bool HasPageSource => load != null;
    public Func<string, IEnumerable<int>> SearchIndices { get; set; }
    internal void CancelPendingSearch()
    {
        if (pending?.Change?.Origin == ActionOrigin.Search) CancelPageRequest();
    }
    public bool IsPageLoading => pending != null;
    internal void CancelPageRequest(PageRequest request = null)
    {
        if (request == null || pending == request) pending = null;
    }

    public void SetPageSource(int count, Func<int, Widget> create)
    {
        if (create == null) throw new ArgumentNullException(nameof(create));
        SetPageSource(count, request => request.Complete(Enumerable.Range(request.Start, request.Count).Select(create)));
    }

    public void SetPageSource(int count, Action<PageRequest> requestPage)
    {
        if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
        if (!PagingEnabled) throw new InvalidOperationException("Enable pagination before setting a page source.");
        load = requestPage ?? throw new ArgumentNullException(nameof(requestPage));
        sourceCount = count;
        start = 0;
        RememberPage(1);
        pending = null;
        if (count == 0) ClearChildren();
        else Request(0, null);
    }

    public void ClearPageSource()
    {
        pending = null;
        load = null;
        start = sourceCount = 0;
        RememberPage(1);
        ClearChildren();
    }

    public override bool GoToIndex(int index) => MoveToIndex(index, ActionOrigin.Programmatic);
    internal bool FocusSearchIndex(int index) => MoveToIndex(index, ActionOrigin.Search);

    private bool MoveToIndex(int index, ActionOrigin origin)
    {
        if (!HasPageSource) return base.GoToIndex(index);
        if (Manager == null || Manager.ActiveRoot != Root || index < 0 || index >= sourceCount) return false;
        if (index >= start && index - start < Children.Count)
        {
            pending = null;
            return origin == ActionOrigin.Search ? Manager.Focus(Children[index - start], FocusOptions.Search) : base.GoToIndex(index);
        }
        var change = PreviewPage(1 + index / Pagination.PageSize, origin);
        return !change.Cancelled && Request(index, change);
    }

    private bool Request(int index, PageChange change)
    {
        int first = index / Pagination.PageSize * Pagination.PageSize;
        var request = new PageRequest(this, index, first, Math.Min(sourceCount - first, Pagination.PageSize), change);
        pending = request;
        try { load(request); }
        catch
        {
            if (pending == request) pending = null;
            throw;
        }
        return true;
    }

    internal bool CompletePage(PageRequest request, IEnumerable<Widget> items)
    {
        if (pending != request || Destroyed) return false;
        pending = null;
        var manager = Manager;
        if (request.Change != null && (manager == null || manager.ActiveRoot != Root || manager.FocusedWidget != request.Anchor || IsHidden()))
            return false;
        var rows = items.ToList();
        if (rows.Count != request.Count) throw new ArgumentException("Expected one widget per requested row.", nameof(items));
        int previous = start;
        start = request.Start;
        try
        {
            ReplacePage(rows, request.Change == null ? null : rows[request.Index - start]);
        }
        catch
        {
            start = previous;
            throw;
        }
        RememberPage(start / Pagination.PageSize + 1);
        if (request.Change != null) Route("Page", false, request.Change, request.Change.Origin);
        return true;
    }

    internal string SourcePosition(Widget child) =>
        Services.T("position", ("index", start + child.IndexInParent + 1), ("total", sourceCount));
}
