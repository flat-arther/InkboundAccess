#nullable disable warnings
using System;
using System.Globalization;
using System.Linq;
using System.Text;

namespace NodeUI.Widgets;

[Flags]
public enum CharacterSet { None = 0, Letters = 1, Digits = 2, Spaces = 4, Punctuation = 8, Symbols = 16, All = 31 }
public enum TextLengthUnit { Utf16, Graphemes, Scalars, Utf8Bytes }
public enum TextCase { Preserve, Upper, Lower }
public enum PastePolicy { Truncate, Reject, Filter }
public enum TextWhitespace { Preserve, TrimOnCommit, Collapse, Disallow }

public partial class EditBox
{
    public CharacterSet? AllowedCharacters { get; set; }
    public string AdditionalCharacters { get; set; } = "";
    public string ProhibitedCharacters { get; set; } = "";
    public int? MinLength { get; set; }
    public int? MaxLength { get => MaxCharacters; set => MaxCharacters = value; }
    public int? MinWords { get; set; }
    public int? MaxWords { get; set; }
    public int? MaxLines { get; set; }
    public decimal? Minimum { get; set; }
    public decimal? Maximum { get; set; }
    public int? DecimalPlaces { get; set; }
    public CultureInfo Culture { get; set; } = CultureInfo.InvariantCulture;
    public TextLengthUnit LengthUnit { get; set; }
    public TextCase Casing { get; set; }
    public TextWhitespace Whitespace { get; set; }
    public PastePolicy InvalidPaste { get; set; }
    public Func<string,string> TransformInput { get; set; }
    public int CharacterCount => Measure(Buffer);
    public int WordCount => Words(Buffer);
    public int? Remaining => MaxLength - CharacterCount;
    private static int Words(string s) => s.Split((char[])null, StringSplitOptions.RemoveEmptyEntries).Length;
    private int Measure(string s) => LengthUnit switch
    {
        TextLengthUnit.Graphemes => EditTextLayout.CharacterStarts(s).Length - 1,
        TextLengthUnit.Scalars => s.Count(c => !char.IsLowSurrogate(c)),
        TextLengthUnit.Utf8Bytes => Encoding.UTF8.GetByteCount(s),
        _ => s.Length
    };

    private bool Allows(string s, int i)
    {
        char c = s[i];
        if (Mode == EditMode.Normal && AllowedCharacters == null && ProhibitedCharacters.Length == 0 && Whitespace != TextWhitespace.Disallow) return true;
        string unit = s.Substring(i, char.IsSurrogatePair(s, i) ? 2 : 1);
        if (ProhibitedCharacters.Contains(unit) || (Whitespace == TextWhitespace.Disallow && char.IsWhiteSpace(c))) return false;
        if (AdditionalCharacters.Contains(unit)) return true;
        if (AllowedCharacters is CharacterSet flags)
        {
            var group = char.IsLetter(s,i) ? CharacterSet.Letters : char.IsDigit(s,i) ? CharacterSet.Digits :
                char.IsWhiteSpace(c) ? CharacterSet.Spaces : char.IsPunctuation(s,i) ? CharacterSet.Punctuation :
                char.IsSymbol(s,i) ? CharacterSet.Symbols : CharacterSet.None;
            return (flags & group) != 0;
        }
        return Mode switch
        {
            EditMode.LettersAndSpaces => char.IsLetter(s,i) || c == ' ',
            EditMode.AlphanumericAndSpaces => char.IsLetterOrDigit(s,i) || c == ' ',
            EditMode.AlphanumericAndSymbols => char.IsLetterOrDigit(s,i) || char.IsPunctuation(s,i) || char.IsSymbol(s,i),
            EditMode.Hexadecimal => Uri.IsHexDigit(c),
            EditMode.Binary => c == '0' || c == '1',
            EditMode.Integer or EditMode.Decimal => c >= '0' && c <= '9' || c == '+' || c == '-' ||
                Mode == EditMode.Decimal && Culture.NumberFormat.NumberDecimalSeparator.Contains(unit),
            EditMode.Phone => char.IsDigit(c) || "+()- .".Contains(unit),
            EditMode.Email or EditMode.Url => !char.IsWhiteSpace(c) && !char.IsControl(c),
            _ => CharAllowed(Mode, s, i)
        };
    }

    private bool Numeric => Mode is EditMode.Integer or EditMode.Decimal or EditMode.NumericSymbols;
    private bool ValidSyntax(string text)
    {
        if (!Numeric) return true;
        var unsigned = text.StartsWith("+", StringComparison.Ordinal) || text.StartsWith("-", StringComparison.Ordinal)
            ? text.Substring(1) : text;
        var parts = unsigned.Split(new[] { Culture.NumberFormat.NumberDecimalSeparator }, StringSplitOptions.None);
        return parts.Length <= (Mode == EditMode.Decimal ? 2 : 1)
            && (parts.Length == 1 || !(parts[1].Length > DecimalPlaces))
            && parts.All(part => part.All(c => c >= '0' && c <= '9'));
    }

    private bool PrepareInsertion(ref string text, int start, int end, bool paste)
    {
        text = Normalize(TransformInput == null ? text : TransformInput(text));
        if (paste && InputMask != null) text = InputMask.Unformat(text);
        if (!Multiline) text = text.Replace("\n", "");
        if (Casing == TextCase.Upper) text = text.ToUpper(Culture);
        if (Casing == TextCase.Lower) text = text.ToLower(Culture);
        var accepted = new StringBuilder();
        for (int i = 0; i < text.Length;)
        {
            int size = char.IsSurrogatePair(text, i) ? 2 : 1;
            if (size == 1 && char.IsSurrogate(text[i]) || !Allows(text,i))
            {
                if (!paste || InvalidPaste != PastePolicy.Filter) return Reject("edit.invalid");
            }
            else if (Whitespace == TextWhitespace.Collapse && char.IsWhiteSpace(text[i]))
            {
                if (accepted.Length == 0 ? start == 0 || !char.IsWhiteSpace(Buffer[start-1]) : accepted[accepted.Length-1] != ' ')
                    accepted.Append(' ');
            }
            else accepted.Append(text, i, size);
            i += size;
        }
        text = accepted.ToString();
        if (text.Length == 0) return false;
        if (MaxLength is int max)
        {
            string before = Buffer.Substring(0,start), after = Buffer.Substring(end);
            if (Measure(before + text + after) > max)
            {
                if (paste && InvalidPaste == PastePolicy.Reject) return Reject("edit.limit");
                var layout = new EditTextLayout(text, 0);
                int low = 0, high = text.Length;
                while (low < high)
                {
                    int middle = low + (high - low + 1) / 2;
                    if (Measure(before + text.Substring(0,layout.Floor(middle)) + after) <= max) low = middle;
                    else high = middle - 1;
                }
                text = text.Substring(0,layout.Floor(low));
                if (text.Length == 0) return Reject("edit.limit");
            }
        }
        return true;
    }

    private bool AcceptEdit(string proposed)
    {
        if (MaxWords.HasValue && Words(proposed) > MaxWords || MaxLines.HasValue && proposed.Count(c => c == '\n') + 1 > MaxLines
            || MaxLength.HasValue && Measure(proposed) > MaxLength) return Reject("edit.limit");
        return (InputMask == null || InputMask.Accepts(proposed)) && ValidSyntax(proposed) && (Validator == null || Validator(proposed)) || Reject("edit.invalid");
    }

    public event EventHandler InputRejected, LimitReached;
    public bool AnnounceRejections { get; set; }
    private bool Reject(string key)
    {
        Feedback.RejectionCue?.Invoke();
        InputRejected?.Invoke(this, EventArgs.Empty);
        if (key == "edit.limit") LimitReached?.Invoke(this, EventArgs.Empty);
        if (AnnounceRejections && HasFocus) Say(Services.T(key));
        return false;
    }
}
