#nullable enable annotations
#nullable disable warnings
using System;
using System.Globalization;
using System.Text;

namespace NodeUI.Widgets;

/// <summary># accepts an ASCII digit, A a letter, X a letter or digit. Other characters are literals.</summary>
public sealed class TextMask
{
    private readonly string pattern;
    public int Capacity { get; }
    public TextMask(string pattern)
    {
        this.pattern = pattern ?? throw new ArgumentNullException(nameof(pattern));
        foreach (char c in pattern) if (Slot(c)) Capacity++;
        if (Capacity == 0) throw new ArgumentException("A mask needs at least one slot.", nameof(pattern));
    }
    private static bool Slot(char c) => c is '#' or 'A' or 'X';
    public bool Accepts(string raw, bool complete = false)
    {
        if (raw.Length > Capacity || complete && raw.Length != Capacity) return false;
        int i = 0;
        foreach (char c in pattern)
        {
            if (i == raw.Length) break;
            if (!Slot(c)) continue;
            char ch = raw[i++];
            if (!(c == '#' ? ch >= '0' && ch <= '9' : c == 'A' ? char.IsLetter(ch) : char.IsLetterOrDigit(ch))) return false;
        }
        return true;
    }
    public string Format(string raw)
    {
        if (raw.Length == 0 || !Accepts(raw)) return raw;
        var output = new StringBuilder();
        int i = 0;
        foreach (char c in pattern)
        {
            if (i == raw.Length && i < Capacity) break;
            output.Append(Slot(c) ? raw[i++] : c);
        }
        return output.ToString();
    }
    public string Unformat(string text)
    {
        if (Accepts(text)) return text;
        var raw = new StringBuilder();
        int i = 0;
        foreach (char c in pattern)
        {
            if (i == text.Length) break;
            if (Slot(c)) raw.Append(text[i++]);
            else if (text[i] == c) i++;
        }
        return i == text.Length ? raw.ToString() : text;
    }
}

public partial class EditBox
{
    public TextMask? InputMask { get; set; }
    public string NumericFormat { get; set; }
    public Func<string,string> Formatter { get; set; }
    public string FormattedText => Sensitive ? Mask(Buffer) : FormatText(Buffer);
    private string FormatText(string text)
    {
        if (Formatter != null) return Formatter(text);
        if (InputMask != null) return InputMask.Format(text);
        if (NumericFormat != null && Numeric && decimal.TryParse(text, NumberStyles.Number, Culture, out var value))
            return value.ToString(NumericFormat, Culture);
        return text;
    }
}
