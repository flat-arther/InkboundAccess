#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace NodeUI;

public sealed partial class UIManager
{
    private UIDiagnostics? diagnostics;
    public UIDiagnostics Diagnostics => diagnostics ??= new UIDiagnostics(this);
}

/// <summary>Explicit snapshots for the UI thread. No background polling or edit buffers.</summary>
public sealed class UIDiagnostics
{
    private readonly UIManager manager;
    internal UIDiagnostics(UIManager manager) => this.manager = manager;

    public IReadOnlyList<(string Id, string Key, string? Role, bool Focused, bool Visible)> GetTree() =>
        manager.Inspect().ToArray();
    public IReadOnlyList<string> GetFocusPath() => manager.CurrentPath.Select(w => w.EffectiveFocusKey).ToArray();
    public IReadOnlyList<string> GetAvailableActions(ActionPhase phase = ActionPhase.Started) =>
        manager.GetAvailableActions(phase).Select(a => a.Id).ToArray();

    public IReadOnlyList<string> Validate()
    {
        var issues = new List<string>();
        var seen = new HashSet<Widget>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var stack = new Stack<(Widget Node, Widget? Parent)>();
        foreach (var root in manager.GetQueue()) stack.Push((root, null));
        while (stack.Count > 0)
        {
            var (node, parent) = stack.Pop();
            if (!seen.Add(node)) { issues.Add($"Repeated node {node.Id}"); continue; }
            if (!ids.Add(node.Id)) issues.Add($"Duplicate ID {node.Id}");
            if (node.Manager != manager || node.Parent != parent || node.Destroyed || manager.Get(node.Id) != node)
                issues.Add($"Invalid attachment {node.Id}");
            foreach (var child in node.Children) stack.Push((child, node));
        }
        Widget? previous = null;
        foreach (var node in manager.CurrentPath)
        {
            if (!seen.Contains(node) || node.Parent != previous || node.IsHidden())
                issues.Add($"Invalid focus path at {node.Id}");
            previous = node;
        }
        if (manager.ActiveRoot != manager.GetTop()) issues.Add("Active root differs from top eligible root");
        if (manager.FocusedWidget is { Focusable: false }) issues.Add("Focus ends at a non-focusable node");
        return issues;
    }
}
