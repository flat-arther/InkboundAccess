#nullable enable
using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading;

namespace NodeUI;

public partial class Widget
{
    /// <summary>Cancel outstanding work on detach. Post results back to the UI thread and recheck the token.</summary>
    public CancellationToken MountLifetime()
    {
        var lifetime = new CancellationTokenSource();
        Own(() => { lifetime.Cancel(); lifetime.Dispose(); }, mounted: true);
        return lifetime.Token;
    }

    public void SyncChildren<T>(IEnumerable<T> items, Func<T,string> key, Func<T,Widget> create,
        Action<Widget,T> update, bool announce = true)
    {
        var remaining = Children.ToDictionary(w => w.EffectiveFocusKey);
        var unique = new HashSet<string>();
        var rows = items.Select(item =>
        {
            var k = key(item);
            if (string.IsNullOrEmpty(k) || !unique.Add(k)) throw new ArgumentException("Invalid or duplicate focus key", nameof(items));
            if (!remaining.TryGetValue(k, out var row)) { row = create(item); row.FocusKey = k; }
            remaining.Remove(k);
            return (row, item);
        }).ToArray();
        var focus = Manager?.CaptureFocus(this);
        Mutate(() =>
        {
            foreach (var obsolete in remaining.Values) RemoveChild(obsolete, true);
            for (int i = 0; i < rows.Length; ++i)
            {
                var (row, item) = rows[i];
                if (row.Parent == null) AddChild(row, i);
                else if (row.IndexInParent != i) ReorderChild(row, i);
                update(row, item);
            }
            if (focus != null && !HasFocus) Manager?.RestoreFocus(this, focus, announce);
        }, announce);
    }
}
