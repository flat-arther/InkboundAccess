#nullable enable
using System;
using System.Collections.Generic;
namespace NodeUI;

public enum ActionOrigin { Programmatic, Input, Search, Restore, External }
public enum RoutePhase { Capture, Target, Bubble }

public sealed class OperationEvent : EventArgs
{
    public Widget Source { get; }
    public string Name { get; }
    public object? Detail { get; }
    public ActionOrigin Origin { get; }
    public RoutePhase Phase { get; internal set; }
    public bool CanCancel { get; }
    public bool Cancelled { get; private set; }
    public bool Stopped { get; private set; }
    public void Cancel() { if (CanCancel) Cancelled = true; }
    public void StopPropagation() => Stopped = true;
    internal OperationEvent(Widget source, string name, object? detail, bool before, ActionOrigin origin)
        => (Source, Name, Detail, CanCancel, Origin) = (source, name, detail, before, origin);
}

public partial class Widget
{
    public event EventHandler<OperationEvent>? PreviewAction, BeforeAction, AfterAction;
    public event EventHandler<OperationEvent>? Activating, Activated, ValueChanging, ValueChanged,
        Expanding, ExpandedChanged, Collapsing, Collapsed, FocusChanging, FocusChanged, Searching, Searched, PageChanging, PageChanged;

    private bool HasHandlers => PreviewAction != null || BeforeAction != null || AfterAction != null ||
        Activating != null || Activated != null || ValueChanging != null || ValueChanged != null ||
        Expanding != null || ExpandedChanged != null || Collapsing != null || Collapsed != null ||
        FocusChanging != null || FocusChanged != null || Searching != null || Searched != null || PageChanging != null || PageChanged != null;

    private void ReleaseHandlers()
    {
        PreviewAction = BeforeAction = AfterAction = Activating = Activated = ValueChanging = ValueChanged =
            Expanding = ExpandedChanged = Collapsing = Collapsed = FocusChanging = FocusChanged = Searching = Searched = PageChanging = PageChanged = null;
    }

    internal bool Route(string name, bool before, object? detail = null, ActionOrigin origin = ActionOrigin.Programmatic)
    {
        var manager = Manager;
        if (origin == ActionOrigin.Programmatic && manager != null) origin = manager.CurrentOrigin;
        var observer = this;
        while (observer != null && !observer.HasHandlers) observer = observer.Parent;
        if (observer == null) return !Destroyed;
        var route = new List<Widget>();
        for (var w = this; w != null; w = w.Parent) route.Add(w);
        var e = new OperationEvent(this, name, detail, before, origin);
        if (before)
            for (int i = route.Count - 1; i > 0 && !e.Stopped; --i)
                route[i].PreviewAction?.Invoke(route[i], e);
        foreach (var node in route)
        {
            if (e.Stopped) break;
            e.Phase = node == this ? RoutePhase.Target : RoutePhase.Bubble;
            (before ? node.BeforeAction : node.AfterAction)?.Invoke(node, e);
            var handler = name switch
            {
                "Activation" => before ? node.Activating : node.Activated,
                "ValueChange" => before ? node.ValueChanging : node.ValueChanged,
                "Expand" => before ? node.Expanding : node.ExpandedChanged,
                "Collapse" => before ? node.Collapsing : node.Collapsed,
                "Focus" => before ? node.FocusChanging : node.FocusChanged,
                "Page" => before ? node.PageChanging : node.PageChanged,
                "Search" => before ? node.Searching : node.Searched,
                _ => null
            };
            handler?.Invoke(node, e);
        }
        return !e.Cancelled && !Destroyed && Manager == manager;
    }

    public bool Perform(string action, Action commit, object? detail = null)
    {
        if (!IsEnabled() || IsHidden() || !Route(action, true, detail) || IsHidden() || !IsEnabled()) return false;
        commit();
        Route(action, false, detail);
        return true;
    }
}
