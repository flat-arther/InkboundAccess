using System;
using System.Collections.Generic;
using System.Linq;
using InkboundAccess.Buffers;

internal static class Program
{
    private static int _checks;
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
        _checks++;
    }

    private static void Main()
    {
        int errors = 0;
        var buffers = new BufferCollection(_ => errors++);
        Check(buffers.Run(BufferCommand.Next) == null, "No buffers");
        IReadOnlyList<string> lines = new[] { "Volume", "50", "Master volume" };
        var ui = new ReviewBuffer("ui:volume", "Interface", () => lines);
        var live = new List<ReviewBuffer> { ui };
        using var source = buffers.Register(() => live, 1);
        buffers.AutoSelect();
        Check(buffers.Run(BufferCommand.NextLine).Text == "50", "Silent selection starts on first line");
        Check(buffers.Run(BufferCommand.NextLine).Text == "Master volume", "Next line");
        Check(buffers.Run(BufferCommand.NextLine).Text == "Master volume", "Last line clamps");
        Check(buffers.Run(BufferCommand.FirstLine).Text == "Volume", "Home");
        Check(buffers.Run(BufferCommand.PreviousLine).Text == "Volume", "First line clamps");
        Check(buffers.Run(BufferCommand.LastLine).Text == "Master volume", "End");
        Check(buffers.Run(BufferCommand.PreviousLine).Text == "50", "Previous line");
        lines = new[] { "Volume", "75" };
        Check(buffers.Run(BufferCommand.LastLine).Text == "75", "Refresh reads live data");
        lines = new[] { "Volume" };
        Check(buffers.Run(BufferCommand.PreviousLine).Text == "Volume", "Shrinking lines clamps");
        lines = new[] { "", null, " ", "Volume" };
        Check(buffers.Run(BufferCommand.FirstLine).Text == "Volume", "Blank fields skipped");
        var extra = new List<ReviewBuffer>
        {
            new ReviewBuffer("one", "One", () => new[] { "First", "Second" }),
            new ReviewBuffer("empty", "Nothing", () => Array.Empty<string>()),
        };
        using var other = buffers.Register(() => extra, 10);
        var read = buffers.Run(BufferCommand.Next);
        Check(read.Label == "One" && read.Text == "First" && read.IncludeLabel, "Registration cycle order");
        Check(buffers.Run(BufferCommand.NextLine).Text == "Second", "Second source lines");
        read = buffers.Run(BufferCommand.Next);
        Check(read.Label == "Interface" && read.Text == "Volume", "Forward wrap");
        Check(buffers.Run(BufferCommand.Previous).Label == "One", "Reverse wrap skips empty buffers");
        buffers.Run(BufferCommand.NextLine);
        buffers.Run(BufferCommand.Next);
        Check(buffers.Run(BufferCommand.Next).Text == "First", "Reentry resets line");
        extra.Clear();
        read = buffers.Run(BufferCommand.NextLine);
        Check(read.Label == "Interface" && read.IncludeLabel && read.Text == "Volume", "Vanished source falls back");
        live.Clear();
        Check(buffers.Run(BufferCommand.Next) == null, "No stale read after all sources vanish");
        extra.Add(new ReviewBuffer("player", "Player", () => new[] { "HP", "Will" }));
        buffers.Reset();
        read = buffers.Run(BufferCommand.LastLine);
        Check(read.Text == "HP" && read.IncludeLabel, "Absent selection enters preferred first line");
        live.Add(ui);
        buffers.AutoSelect();
        Check(buffers.Run(BufferCommand.FirstLine).Label == "Interface", "Priority outranks registration order");
        live[0] = new ReviewBuffer("ui:apply", "Interface", () => new[] { "Apply" });
        buffers.AutoSelect();
        Check(buffers.Run(BufferCommand.NextLine).Text == "Apply", "Focus identity change selects new buffer");
        using (buffers.Register(() => throw new InvalidOperationException("fixture"), 0))
            Check(buffers.Run(BufferCommand.FirstLine).Text == "Apply", "Broken collector leaves others available");
        Check(errors == 1, "Collector failure reported");
        live.Clear();
        other.Dispose();
        Check(buffers.Run(BufferCommand.Next) == null, "Disposing source unregisters it");
        live.Add(new ReviewBuffer("broken", "Broken", () => throw new InvalidOperationException("fixture")));
        Check(buffers.Run(BufferCommand.Next) == null && errors == 2, "Line failure contained and reported");
        live[0] = new ReviewBuffer("broken", "Recovered", () => new[] { "Current" });
        Check(buffers.Run(BufferCommand.NextLine).IncludeLabel, "Line failure permits retry");
        Check(BufferValues.MovementRemaining(8, 3) == 5, "Movement reports remaining, not spent");
        Check(BufferValues.MovementRemaining(8, 0) == 8, "Full movement at origin");
        Check(BufferValues.MovementRemaining(8, 9) == 0, "Movement does not become negative");
        Check(BufferValues.MovementRemaining(6, 1) == 5, "Committed spending reduces current radius");
        Check(BufferValues.MovementRemaining(8, 2) > BufferValues.MovementRemaining(8, 3), "Returning toward origin restores uncommitted movement");
        Check(BufferValues.Number(5) == "5" && BufferValues.Number(8) == "8", "Whole meter wording");
        Check(BufferValues.Bearing(0, 1) == 0, "North bearing");
        Check(BufferValues.Bearing(1, 0) == 90, "East bearing");
        Check(BufferValues.Bearing(0, -1) == 180, "South bearing");
        Check(BufferValues.Bearing(-1, 0) == 270, "West bearing");
        Check(BufferValues.Bearing(1, 1) == 45, "Northeast bearing");
        var preferred = new ReviewBuffer("preferred", "Navigation", () => new[] { "Target", "Detail" });
        using (buffers.Register(() => new[] { preferred }, 50))
        {
            buffers.AutoSelect("preferred");
            Check(buffers.Run(BufferCommand.NextLine).Text == "Detail", "Cursor context can select its buffer silently");
            buffers.AutoSelect("missing");
            Check(buffers.Run(BufferCommand.FirstLine).Label == "Recovered", "Missing preferred key falls back to priority");
        }
        var blank = new BufferCollection();
        IReadOnlyList<string> blankLines = new[] { "", " ", null, "\n\t" };
        using (blank.Register(() => new[] { new ReviewBuffer("blank", "Blank", () => blankLines) }, 0))
        {
            Check(blank.Run(BufferCommand.Next) == null, "All blank buffers disappear");
            blankLines = new[] { "Live" };
            Check(blank.Run(BufferCommand.Next).Text == "Live", "A populated buffer appears immediately");
            blankLines = Array.Empty<string>();
            Check(blank.Run(BufferCommand.NextLine) == null, "Selected buffer becoming empty disappears");
        }
        var filtered = new BufferCollection(filterLine: text => text == "markup-only" ? "" : text);
        using (filtered.Register(() => new[]
        {
            new ReviewBuffer("empty", "Empty", () => new[] { "markup-only" }),
            new ReviewBuffer("broken", "Broken", () => throw new Exception("fixture")),
            new ReviewBuffer("valid", "Valid", () => new[] { "Current" }),
        }, 0))
        {
            filtered.AutoSelect("empty");
            Check(filtered.Run(BufferCommand.FirstLine).Label == "Valid", "Automatic preference skips filtered empty and failing buffers");
            Check(filtered.Run(BufferCommand.Next).Label == "Valid", "Cycling skips filtered empty and failing buffers");
        }
        var shortcuts = new BufferCollection();
        ReviewBuffer Named(string name) => new ReviewBuffer(name, name, () => new[] { name + " first", name + " second" });
        var player = new List<ReviewBuffer> { Named("Player") };
        var scanner = new List<ReviewBuffer>();
        var cursor = new List<ReviewBuffer> { Named("Cursor") };
        var middle = Enumerable.Range(1, 7).Select(i => Named("Other " + i)).ToList();
        // Deliberately register out of order; slots must keep the named sources fixed.
        shortcuts.Register(() => new[] { Named("Events") }, 20, BufferSlot.Events);
        shortcuts.Register(() => new[] { Named("Run") }, 10, BufferSlot.Run);
        shortcuts.Register(() => middle, 1);
        shortcuts.Register(() => new[] { Named("Chat") }, 15, BufferSlot.Chat);
        shortcuts.Register(() => cursor, 3, BufferSlot.NavigationCursor);
        shortcuts.Register(() => scanner, 2, BufferSlot.Scanner);
        shortcuts.Register(() => player, 6, BufferSlot.Player);
        Check(shortcuts.SelectShortcut(0).Label == "Player", "Alt+1 selects Player");
        Check(shortcuts.SelectShortcut(1) == null, "Missing Scanner does not select Cursor");
        Check(shortcuts.Run(BufferCommand.NextLine).Text == "Player second", "Unavailable shortcut preserves selected buffer and line");
        Check(shortcuts.SelectShortcut(2).Label == "Cursor", "Alt+3 selects Cursor despite missing Scanner");
        for (int i = 3; i <= 8; i++)
            Check(shortcuts.SelectShortcut(i).Label == "Other " + (i - 2), "Middle shortcut " + (i + 1));
        Check(shortcuts.SelectShortcut(9).Label == "Run", "Alt+0 selects Run regardless of middle count");
        Check(shortcuts.SelectShortcut(10).Label == "Chat", "Alt+minus selects Chat");
        Check(shortcuts.SelectShortcut(11).Label == "Events", "Alt+equals selects Events");
        Check(shortcuts.Run(BufferCommand.Next).Label == "Player", "Events wraps to first fixed slot");
        shortcuts.SelectShortcut(2);
        for (int i = 1; i <= 7; i++) Check(shortcuts.Run(BufferCommand.Next).Label == "Other " + i, "Cycle includes every middle buffer");
        Check(shortcuts.Run(BufferCommand.Next).Label == "Run", "Run follows all middle sources");
        Check(shortcuts.Run(BufferCommand.Next).Label == "Chat", "Chat follows Run");
        Check(shortcuts.Run(BufferCommand.Next).Label == "Events", "Events is last");
        shortcuts.Register(() => new[] { Named("Added later") }, 1);
        shortcuts.SelectShortcut(9);
        Check(shortcuts.Run(BufferCommand.Previous).Label == "Added later", "Later registrations cannot displace final sources");
        middle.Clear();
        Check(shortcuts.SelectShortcut(3).Label == "Added later", "Middle shortcuts follow currently available sources");
        Check(shortcuts.SelectShortcut(4) == null, "Unavailable middle shortcut does not select Run");
        scanner.Add(Named("Scanner"));
        Check(shortcuts.SelectShortcut(1).Text == "Scanner first", "Appearing Scanner occupies its fixed shortcut");
        shortcuts.Run(BufferCommand.NextLine);
        Check(shortcuts.SelectShortcut(1).Text == "Scanner first", "Direct selection restarts first line");
        scanner.Clear(); player.Clear(); cursor.Clear();
        Check(shortcuts.SelectShortcut(0) == null && shortcuts.SelectShortcut(1) == null && shortcuts.SelectShortcut(2) == null,
            "All absent fixed sources remain absent while other buffers are active");
        Console.WriteLine($"{_checks} buffer checks passed");
    }
}
