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

    public string SearchQuery => TypeToFind.Query;

    public IEnumerable<(string Id, string Key, string? Role, bool Focused, bool Visible)> Inspect()
    {
        foreach (var root in GetQueue())
            foreach (var node in root.Walk())
                yield return (node.Id, node.EffectiveFocusKey, node.Role, node.IsFocused, !node.IsHidden());
    }
}

public sealed class LiveRegion
{
    private readonly Widget owner;
    private string? last;
    private int mount;
    public LiveRegion(Widget widget) => owner = widget;

    public bool Publish(string text)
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
