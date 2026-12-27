#nullable enable annotations
using System;
using System.Collections.Generic;

namespace NodeUI.Widgets;

public readonly struct TextSelection(int anchor, int caret)
{
    public int Anchor { get; } = anchor;
    public int Caret { get; } = caret;
    public int Start => Math.Min(Anchor, Caret);
    public int End => Math.Max(Anchor, Caret);
    public int Length => End - Start;
}

internal sealed class TextDocument
{
    internal string Value = "", Buffer = "", Original = "";
    internal int Cursor;
    internal int? Anchor;
    internal readonly TextHistory History = new();
    private EditTextLayout? layout;

    internal EditTextLayout Layout(string text, int width, Action reset)
    {
        if (layout?.Text != text || layout.Width != width)
        {
            layout = new EditTextLayout(text, width);
            reset();
        }
        return layout;
    }

    internal void Push(bool redo)
    {
        if (History.Limit == 0) return;
        var stack = redo ? History.Redo : History.Undo;
        if (stack.Count >= History.Limit) stack.RemoveAt(0);
        stack.Add((Buffer, Cursor, Anchor));
    }

    internal void Clear()
    {
        Original = Value = Buffer = "";
        Cursor = 0;
        Anchor = null;
        layout = null;
        History.Undo.Clear();
        History.Redo.Clear();
    }
}

internal sealed class TextHistory
{
    internal readonly List<(string Text, int Cursor, int? Anchor)> Undo = new(), Redo = new();
    private int limit = 100;
    internal int Limit
    {
        get => limit;
        set
        {
            if (value < 0) throw new ArgumentOutOfRangeException(nameof(value));
            limit = value;
            if (Undo.Count > limit) Undo.RemoveRange(0, Undo.Count - limit);
            if (Redo.Count > limit) Redo.RemoveRange(0, Redo.Count - limit);
        }
    }
}
