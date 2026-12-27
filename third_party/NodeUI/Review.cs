#nullable enable
using System;
using System.Collections.Generic;

namespace NodeUI;

public sealed partial class UIManager
{
    readonly List<(int Mount, string Root, string Key)> _history = new();
    bool returning;

    /// <summary>Opt-in, bounded history. Never opens a root or keeps a widget alive.</summary>
    public int HistoryLimit { get; set; }
    private void Remember(Widget previous, Widget current)
    {
        if (returning || HistoryLimit <= 0 || previous.EffectiveFocusKey == current.EffectiveFocusKey) return;
        if (_history.Count >= HistoryLimit) _history.RemoveRange(0, _history.Count - HistoryLimit + 1);
        _history.Add((previous.Root.MountRevision, previous.Root.Id, previous.EffectiveFocusKey));
    }

    public bool Back()
    {
        if (ActiveRoot == null || returning) return false;
        returning = true;
        try
        {
            for (int i = _history.Count - 1; i >= 0; --i)
            {
                var entry = _history[i];
                if (entry.Root != ActiveRoot.Id) continue;
                _history.RemoveAt(i);
                if (entry.Mount != ActiveRoot.MountRevision) continue;
                var target = FindByFocusKey(ActiveRoot, entry.Key);
                if (target != null && target != FocusedWidget && !target.IsLocallyHidden())
                    return Focus(target, new FocusOptions(AnnouncementMode.Auto, exact: true));
            }
            return false;
        }
        finally { returning = false; }
    }

    private readonly List<LiveRegion> regions = new();
    internal void ScheduleRegion(LiveRegion region)
    {
        if (!regions.Contains(region)) regions.Add(region);
    }

    private void FlushRegions()
    {
        if (regions.Count == 0) return;
        var pending = regions.ToArray();
        regions.Clear();
        foreach (var region in pending) region.Flush(this);
    }

    public string SearchQuery => TypeToFind.Query;

    public IEnumerable<(string Id, string Key, string? Role, bool Focused, bool Visible)> Inspect()
    {
        foreach (var root in GetQueue())
            foreach (var node in root.Walk())
                yield return (node.Id, node.EffectiveFocusKey, node.Role, node.IsFocused, !node.IsHidden());
    }
}

public enum LivePriority { Off, Polite, Immediate }

public sealed class LiveRegion
{
    private readonly Widget owner;
    private string? last;
    private int mount;
    public LiveRegion(Widget widget) => owner = widget;

    private string? pending;
    private int pendingMount;
    public LivePriority Priority { get; set; } = LivePriority.Immediate;

    internal void Flush(UIManager manager)
    {
        if (owner.Manager != manager || owner.MountRevision != pendingMount || pending == null) return;
        var text = pending;
        pending = null;
        if (Priority != LivePriority.Off) Deliver(text);
    }

    public bool Publish(string text)
    {
        if (Priority == LivePriority.Off) return false;
        if (Priority == LivePriority.Immediate) { pending = null; return Deliver(text); }
        var manager = owner.Manager;
        if (manager == null || owner.Root != manager.ActiveRoot || owner.IsHidden() || string.IsNullOrEmpty(text)) return false;
        pending = text;
        pendingMount = owner.MountRevision;
        manager.ScheduleRegion(this);
        return true;
    }

    private bool Deliver(string text)
    {
        var manager = owner.Manager;
        if (manager == null || owner.Root != manager.ActiveRoot || owner.IsHidden() ||
            string.IsNullOrEmpty(text) || (last == text && mount == owner.MountRevision)) return false;
        last = text;
        mount = owner.MountRevision;
        manager.Announce(text);
        return true;
    }
}
