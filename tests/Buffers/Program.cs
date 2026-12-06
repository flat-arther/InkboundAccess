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
        Check(buffers.Run(BufferCommand.NextLine).Text == "Volume", "First gesture after silent selection reads first line");
        Check(buffers.Run(BufferCommand.NextLine).Text == "50", "Next gesture advances normally");
        Check(buffers.Run(BufferCommand.CurrentLine).Text == "50", "Sharing reads current entry without advancing");
        lines = new[] { "Volume", "60", "Master volume" };
        Check(buffers.Run(BufferCommand.CurrentLine).Text == "60", "Current entry reads refreshed text at the same position");
        lines = new[] { "Volume", "50", "Master volume" };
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
        Check(buffers.Run(BufferCommand.Next).Text == "First", "Reentry resets each subject to its first line");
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
        {
            buffers.AutoSelect();
            Check(buffers.Run(BufferCommand.FirstLine).Text == "Apply", "Broken collector leaves others available");
        }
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
            Check(buffers.Run(BufferCommand.NextLine).Text == "Target", "Cursor context can select its buffer silently");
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
        Check(shortcuts.SelectShortcut(1).Text == "Scanner first", "Direct selection resets its line");
        scanner.Clear(); player.Clear(); cursor.Clear();
        Check(shortcuts.SelectShortcut(0) == null && shortcuts.SelectShortcut(1) == null && shortcuts.SelectShortcut(2) == null,
            "All absent fixed sources remain absent while other buffers are active");
        CheckPositions();
        CheckHistoryPositions();
        CheckSelectionEvents();
        CheckSelectiveReading();
        CheckSourceDiscovery();
        Console.WriteLine($"{_checks} buffer checks passed");
    }

    private static void CheckSelectionEvents()
    {
        var review = new BufferCollection();
        string enemy = "enemy1";
        bool aura = false;
        string hp = "450 HP";
        review.Register(() => new[] { new ReviewBuffer(enemy, enemy, () => new[] { hp, "Attack" }) },
            2, BufferSlot.Scanner);
        review.Register(() => aura ? new[] { new ReviewBuffer("aura", "Aura", () => new[] { "Circle", "3 damage" }) }
            : Array.Empty<ReviewBuffer>(), 3, BufferSlot.NavigationCursor);
        review.AutoSelect(enemy); // The scanner selection event.
        aura = true; // Authoritative background content becomes available after selection.
        Check(review.HasAny() && review.HasShortcut(2), "New cursor content becomes available independently of selection");
        var read = review.Run(BufferCommand.NextLine);
        Check(read.Label == "enemy1" && read.Text == "450 HP" && !read.IncludeLabel,
            "First line gesture stays on the scanner when a stationary cursor's aura appears");
        hp = "400 HP";
        Check(review.Run(BufferCommand.CurrentLine).Text == "400 HP", "Selected contents remain live without a selection event");
        review.AutoSelect("aura"); // The player intentionally uses the cursor.
        Check(review.Run(BufferCommand.NextLine).Text == "Circle", "Intentional navigation reads first cursor entry");
        review.AutoSelect(enemy);
        Check(review.Run(BufferCommand.CurrentLine).Text == "400 HP", "Returning to the same enemy resets to health");
        enemy = "enemy2";
        review.AutoSelect(enemy);
        Check(review.Run(BufferCommand.CurrentLine).Text == "400 HP", "A new scanner subject starts at its first line");
        review.SelectShortcut(2);
        Check(review.Run(BufferCommand.CurrentLine).Text == "Circle", "Manual cursor selection starts on its first entry");
        aura = false;
        read = review.Run(BufferCommand.NextLine);
        Check(read.IncludeLabel && read.Label == "enemy2" && read.Text == "400 HP",
            "A disappeared selection announces fallback without skipping its starting entry");
    }

    private static void CheckSourceDiscovery()
    {
        var collected = new int[4];
        var read = new int[4];
        var review = new BufferCollection();
        void Source(int index, int priority, BufferSlot slot)
        {
            string key = "source:" + index;
            review.Register(() => {
                collected[index]++;
                return new[] { new ReviewBuffer(key, key, () => { read[index]++; return new[] { key, "Detail" }; }) };
            }, priority, slot, candidate => candidate == key);
        }
        Source(0, 6, BufferSlot.Player); Source(1, 2, BufferSlot.Scanner);
        Source(2, 4, BufferSlot.Other); Source(3, 15, BufferSlot.Chat);
        review.AutoSelect();
        Check(collected.SequenceEqual(new[] { 0, 1, 0, 0 }) && read.SequenceEqual(collected),
            "Automatic selection discovers only the source needed by priority");
        Array.Clear(collected, 0, 4); Array.Clear(read, 0, 4);
        review.SelectShortcut(0);
        Check(collected.SequenceEqual(new[] { 1, 0, 0, 0 }) && read.SequenceEqual(collected),
            "Fixed shortcuts skip unrelated source discovery as well as rendering");
        Array.Clear(collected, 0, 4); Array.Clear(read, 0, 4);
        review.Run(BufferCommand.NextLine);
        Check(collected.SequenceEqual(new[] { 1, 0, 0, 0 }) && read.SequenceEqual(collected),
            "Reviewing a line resolves only the selected source");
        Array.Clear(collected, 0, 4); Array.Clear(read, 0, 4);
        Check(review.Run(BufferCommand.Previous).Label == "source:3"
            && collected.SequenceEqual(new[] { 1, 0, 0, 1 }) && read.SequenceEqual(collected),
            "Reverse wrap discovers the current and adjacent source without traversing the middle");
        Array.Clear(collected, 0, 4); Array.Clear(read, 0, 4);
        Check(review.Run(BufferCommand.Next).Label == "source:0"
            && collected.SequenceEqual(new[] { 1, 0, 0, 1 }) && read.SequenceEqual(collected),
            "Forward wrap preserves fixed-slot order with lazy source discovery");

        var fallback = new BufferCollection();
        bool available = true;
        fallback.Register(() => available ? new[] { new ReviewBuffer("shared", "Original", () => new[] { "Original" }) }
            : Array.Empty<ReviewBuffer>(), 10, BufferSlot.Chat); // Unknown keys remain eligible for duplicate ownership.
        fallback.Register(() => new[] { new ReviewBuffer("shared", "Replacement", () => new[] { "Replacement" }) },
            1, BufferSlot.Player, key => key == "shared");
        Check(fallback.SelectShortcut(0) == null && fallback.SelectShortcut(10).Text == "Original",
            "An earlier arbitrary-key provider retains ownership over a declared provider");
        available = false;
        Check(fallback.SelectShortcut(0).Text == "Replacement", "Source discovery checks fresh availability on the next gesture");

        int errors = 0;
        var brokenFilter = new BufferCollection(_ => errors++);
        brokenFilter.Register(() => new[] { new ReviewBuffer("key", "Valid", () => new[] { "Current" }) },
            1, BufferSlot.Player, key => throw new Exception("Fixture"));
        Check(brokenFilter.SelectShortcut(0).Text == "Current" && errors == 1,
            "A failed key filter falls back to ordinary source discovery");
    }

    private static void CheckSelectiveReading()
    {
        var reads = new int[4];
        var live = new[] { "Player", "Scanner", "Hazard", "Chat" };
        ReviewBuffer Buffer(int index) => new ReviewBuffer("selective:" + index, live[index], () =>
        {
            reads[index]++;
            return new[] { live[index], "Detail" };
        });
        var review = new BufferCollection();
        review.Register(() => new[] { Buffer(0) }, 6, BufferSlot.Player);
        review.Register(() => new[] { Buffer(1) }, 2, BufferSlot.Scanner);
        review.Register(() => new[] { Buffer(2) }, 4);
        review.Register(() => new[] { Buffer(3) }, 15, BufferSlot.Chat);
        review.AutoSelect();
        Check(reads.SequenceEqual(new[] { 0, 1, 0, 0 }),
            "Automatic selection renders only its highest-priority available buffer");
        Array.Clear(reads, 0, reads.Length);
        review.SelectShortcut(0);
        Check(reads.SequenceEqual(new[] { 1, 0, 0, 0 }),
            "A direct shortcut does not render unrelated world, hazard or history text");
        Array.Clear(reads, 0, reads.Length);
        live[0] = "Updated player";
        Check(review.Run(BufferCommand.FirstLine).Text == "Updated player"
            && reads.SequenceEqual(new[] { 1, 0, 0, 0 }), "Line review reads current selected content only");
        Array.Clear(reads, 0, reads.Length);
        Check(review.Run(BufferCommand.Next).Label == "Scanner"
            && reads.SequenceEqual(new[] { 1, 1, 0, 0 }), "Cycling renders the current buffer and next candidate only");
        Array.Clear(reads, 0, reads.Length);
        Check(review.SelectShortcut(11) == null && reads.All(count => count == 0),
            "An unavailable fixed shortcut does not render other slots");

        int emptyReads = 0, validReads = 0;
        var duplicates = new BufferCollection(filterLine: text => text == "markup" ? "" : text);
        duplicates.Register(() => new[] { new ReviewBuffer("same", "Empty", () =>
            { emptyReads++; return new[] { "markup" }; }) }, 0, BufferSlot.Chat);
        duplicates.Register(() => new[] { new ReviewBuffer("same", "Fallback", () =>
            { validReads++; return new[] { "Live", "Detail" }; }) }, 1, BufferSlot.Player);
        Check(duplicates.SelectShortcut(0).Label == "Fallback" && emptyReads == 1 && validReads == 1,
            "A filtered duplicate permits its later provider in another slot");
        emptyReads = validReads = 0;
        Check(duplicates.Run(BufferCommand.Next).Text == "Live" && emptyReads == 1 && validReads == 1,
            "Duplicate resolution and cycle wrapping share one content snapshot per gesture");
        Check(duplicates.SelectShortcut(10) == null, "A failed earlier duplicate cannot borrow its replacement's slot");
        var winner = new BufferCollection();
        winner.Register(() => new[] { new ReviewBuffer("same", "First", () => new[] { "First" }) }, 10, BufferSlot.Chat);
        winner.Register(() => new[] { new ReviewBuffer("same", "Later", () => throw new Exception("Unused duplicate")) }, 0, BufferSlot.Player);
        Check(winner.SelectShortcut(0) == null && winner.SelectShortcut(10).Text == "First",
            "The first nonempty duplicate retains ownership across slots and priorities");

        int failingReads = 0;
        var failing = new BufferCollection();
        failing.Register(() => new[] {
            new ReviewBuffer("broken", "Broken", () => { failingReads++; throw new Exception("Fixture"); }),
            new ReviewBuffer("ok", "OK", () => new[] { "Current" }) }, 0);
        failing.AutoSelect("broken");
        Check(failingReads == 1 && failing.Run(BufferCommand.FirstLine).Text == "Current",
            "A failed preference is attempted once before falling back in that operation");
    }

    private static void CheckPositions()
    {
        var review = new BufferCollection();
        var lines = new List<string> { "Health", "Attack", "Effect" };
        review.Register(() => new[] { new ReviewBuffer("enemy", "Enemy", () => lines.ToArray()) }, 1, BufferSlot.Scanner);
        review.Register(() => new[] { new ReviewBuffer("chat", "Chat", () => new[] { "Oldest", "Newest" }, defaultPosition: -1, rememberPosition: true) }, 2, BufferSlot.Chat);
        foreach (var first in new[] { BufferCommand.NextLine, BufferCommand.PreviousLine })
        {
            review.AutoSelect("enemy");
            var read = review.Run(first);
            Check(read.Text == "Health" && !read.IncludeLabel, "Either first vertical gesture reads first entry after auto focus");
            Check(review.Run(BufferCommand.NextLine).Text == "Attack", "Second vertical gesture advances");
            review.AutoSelect("enemy");
            Check(review.Run(first).Text == "Health", "Auto reselecting the same subject resets pending first entry");
        }
        review.AutoSelect("enemy");
        Check(review.Run(BufferCommand.LastLine).Text == "Effect", "End works immediately after auto focus");
        Check(review.Run(BufferCommand.PreviousLine).Text == "Attack", "End consumes automatic entry state");
        review.AutoSelect("enemy");
        Check(review.SelectShortcut(1).Text == "Health", "Manual shortcut replaces automatic entry state");
        Check(review.Run(BufferCommand.NextLine).Text == "Attack", "Manual focus already selects first entry");
        Check(review.SelectShortcut(1).Text == "Health", "Repeated manual selection resets first entry");
        review.Run(BufferCommand.LastLine);
        Check(review.Run(BufferCommand.Next).Text == "Newest", "Chat retains newest-entry default");
        review.Run(BufferCommand.LastLine);
        Check(review.Run(BufferCommand.Previous).Text == "Health", "Cycling back resets first entry");
        Check(review.Run(BufferCommand.NextLine).Text == "Attack", "Cycle selection already selects first entry");
        lines.RemoveAt(2); lines.RemoveAt(1);
        Check(review.Run(BufferCommand.CurrentLine).Text == "Health", "Live shrink clamps current index");
        review.AutoSelect("enemy");
        Check(review.SelectShortcut(11) == null, "Unavailable manual selection preserves automatic state");
        Check(review.Run(BufferCommand.NextLine).Text == "Health", "Failed shortcut leaves first entry pending");
        review.Reset();
        Check(review.Run(BufferCommand.NextLine).Text == "Health", "No selection enters first item without skipping");
    }
    private static void CheckHistoryPositions()
    {
        var review = new BufferCollection();
        var chat = new List<(string Key, string Text)> { ("a", "A"), ("b", "B"), ("c", "C") };
        var events = new List<string> { "X", "Y" };
        bool available = true;
        review.Register(() => available ? new[] { new ReviewBuffer("chat", "Chat",
            () => chat.Count == 0 ? new[] { "No messages" } : chat.Select(row => row.Text).ToArray(),
            defaultPosition: -1, rememberPosition: true, getLineKeys: () => chat.Select(row => row.Key).ToArray()) }
            : Array.Empty<ReviewBuffer>(), 1, BufferSlot.Chat);
        review.Register(() => available ? new[] { new ReviewBuffer("events", "Events", () => events.ToArray(),
            defaultPosition: -1, rememberPosition: true) } : Array.Empty<ReviewBuffer>(), 2, BufferSlot.Events);
        Check(review.SelectShortcut(10).Text == "C", "Chat starts at its configured last entry");
        Check(review.Run(BufferCommand.PreviousLine).Text == "B", "Chat reviews older entries from the bottom");
        Check(review.SelectShortcut(11).Text == "Y", "Events independently starts at its last entry");
        Check(review.Run(BufferCommand.PreviousLine).Text == "X", "Events can remember an older entry");
        Check(review.SelectShortcut(10).Text == "B", "Direct Chat shortcut restores its position");
        Check(review.Run(BufferCommand.Next).Text == "X", "Cycling restores Events independently");
        Check(review.Run(BufferCommand.Previous).Text == "B", "Reverse cycling restores Chat");
        chat.Add(("d", "D"));
        Check(review.SelectShortcut(10).Text == "B", "New messages do not move a remembered position");
        chat.RemoveAt(0);
        Check(review.SelectShortcut(10).Text == "B", "Earlier eviction/filtering preserves the selected entry by ID");
        chat[0] = ("b", "B updated");
        Check(review.SelectShortcut(10).Text == "B updated", "Remembering uses entry identity rather than mutable text");
        review.AutoSelect("events"); review.AutoSelect("chat");
        Check(review.Run(BufferCommand.NextLine).Text == "C", "Silent focus/context selection retains the saved review position");
        Check(review.Run(BufferCommand.LastLine).Text == "D", "End still jumps to the newest entry");
        Check(review.Run(BufferCommand.FirstLine).Text == "B updated", "Home still jumps to the oldest retained entry");
        chat.Clear();
        Check(review.SelectShortcut(10).Text == "No messages", "Empty-history placeholders remain reviewable");
        chat.AddRange(new[] { ("b", "B restored"), ("c", "C"), ("d", "D") });
        Check(review.SelectShortcut(10).Text == "B restored", "An empty/filter placeholder does not overwrite the saved real entry");
        available = false;
        Check(review.Run(BufferCommand.Next) == null, "All buffers can temporarily disappear");
        available = true;
        Check(review.SelectShortcut(10).Text == "B restored", "Temporary unavailability retains remembered positions");
        review.Reset();
        Check(review.SelectShortcut(10).Text == "D", "Explicit reset clears remembered positions");
        review.Run(BufferCommand.PreviousLine);
        chat.RemoveAll(row => row.Key == "c");
        Check(review.SelectShortcut(10).Text == "D", "Removed selected entry falls back to the clamped saved index");
        chat.RemoveAt(1);
        Check(review.SelectShortcut(10).Text == "B restored", "Shrinking history clamps remembered positions");

        var initial = new BufferCollection();
        var lines = new List<string>();
        initial.Register(() => new[] { new ReviewBuffer("initial", "Initial",
            () => lines.Count == 0 ? new[] { "Empty" } : lines.ToArray(), defaultPosition: -1, rememberPosition: true,
            getLineKeys: () => lines.ToArray()) }, 1, BufferSlot.Chat);
        Check(initial.SelectShortcut(10).Text == "Empty", "First access can happen before history exists");
        lines.AddRange(new[] { "One", "Two", "Three" });
        Check(initial.SelectShortcut(10).Text == "Three", "First real history access still defaults to the bottom");

        var defaults = new BufferCollection();
        defaults.Register(() => new[] { new ReviewBuffer("custom", "Custom", () => new[] { "First", "Middle", "Last" },
            defaultPosition: 1, rememberPosition: false) }, 1, BufferSlot.Chat);
        Check(defaults.SelectShortcut(10).Text == "Middle", "Shared default position supports an arbitrary line");
        defaults.Run(BufferCommand.NextLine);
        Check(defaults.SelectShortcut(10).Text == "Middle", "Unremembered buffers return to their configured default");

        var filtered = new BufferCollection(filterLine: text => text == "markup" ? "" : text);
        var keyed = new List<(string Key, string Text)> { ("blank", "markup"), ("one", "One"), ("two", "Two") };
        filtered.Register(() => new[] { new ReviewBuffer("keyed", "Keyed", () => keyed.Select(row => row.Text).ToArray(),
            defaultPosition: -1, rememberPosition: true, getLineKeys: () => keyed.Select(row => row.Key).ToArray()) }, 1, BufferSlot.Chat);
        filtered.SelectShortcut(10); filtered.Run(BufferCommand.PreviousLine);
        keyed.RemoveAt(0);
        Check(filtered.SelectShortcut(10).Text == "One", "Text filtering keeps entry IDs aligned with visible lines");
    }
}
