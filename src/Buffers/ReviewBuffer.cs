using System;
using System.Collections.Generic;

namespace InkboundAccess.Buffers
{
    /// <summary>A current, read-only view. Keys identify subjects across fresh collections.</summary>
    public sealed class ReviewBuffer
    {
        public string Key { get; }
        public string Label { get; }
        public Func<IReadOnlyList<string>> GetLines { get; }
        public int DefaultPosition { get; }
        public bool RememberPosition { get; }
        public Func<IReadOnlyList<string>> GetLineKeys { get; }

        // Positions are zero-based; negative positions count back from the end (-1 is last).
        // Optional line keys preserve identity through filtering/eviction. Blank keys are
        // placeholders and do not replace a remembered position.
        public ReviewBuffer(string key, string label, Func<IReadOnlyList<string>> getLines,
            int defaultPosition = 0, bool rememberPosition = false, Func<IReadOnlyList<string>> getLineKeys = null)
        {
            if (string.IsNullOrEmpty(key)) throw new ArgumentException(nameof(key));
            Key = key;
            Label = label;
            GetLines = getLines ?? throw new ArgumentNullException(nameof(getLines));
            DefaultPosition = defaultPosition;
            RememberPosition = rememberPosition;
            GetLineKeys = getLineKeys;
        }
    }

    public enum BufferCommand { Previous, Next, PreviousLine, NextLine, FirstLine, LastLine, CurrentLine }

    // This order also fixes the cycle's first three sources and final three sources.
    public enum BufferSlot { Player, Scanner, NavigationCursor, Other, Run, Chat, Events }

    public sealed class BufferReadout
    {
        public string Label;
        public string Text;
        public bool IncludeLabel;
    }
}
