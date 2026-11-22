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

        public ReviewBuffer(string key, string label, Func<IReadOnlyList<string>> getLines)
        {
            if (string.IsNullOrEmpty(key)) throw new ArgumentException(nameof(key));
            Key = key;
            Label = label;
            GetLines = getLines ?? throw new ArgumentNullException(nameof(getLines));
        }
    }

    public enum BufferCommand { Previous, Next, PreviousLine, NextLine, FirstLine, LastLine }

    // This order also fixes the cycle's first three sources and final three sources.
    public enum BufferSlot { Player, Scanner, NavigationCursor, Other, Run, Chat, Events }

    public sealed class BufferReadout
    {
        public string Label;
        public string Text;
        public bool IncludeLabel;
    }
}
