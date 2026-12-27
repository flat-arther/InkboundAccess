#nullable disable warnings
using System;

namespace NodeUI.Widgets;

public partial class EditBox
{
    public bool Overwrite { get; set; }
    public string TabText { get; set; }
    public bool AutoIndent { get; set; }
    public Func<string,int,int,bool> WordBoundary { get; set; }
    public int LineNumber => CurrentLine + 1;
    public int ColumnNumber => Layout.Column(CurrentLine,Cursor) + 1;
    private string search = "";
    private StringComparison comparison;
    public bool Find(string query, bool matchCase = false, bool backwards = false)
    {
        if (Sensitive || string.IsNullOrEmpty(query)) return false;
        search = query;
        comparison = matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        return FindNext(backwards);
    }
    public bool FindPrevious() => FindNext(true);
    public bool FindNext(bool backwards = false)
    {
        if (Sensitive || search.Length == 0 || Buffer.Length == 0) return false;
        int index = backwards
            ? Selection.Start == 0 ? -1 : Buffer.LastIndexOf(search,Selection.Start-1,comparison)
            : Buffer.IndexOf(search, Selection.End, comparison);
        if (index < 0) index = backwards ? Buffer.LastIndexOf(search,comparison) : Buffer.IndexOf(search,comparison);
        if (index < 0 || Layout.Floor(index) != index || Layout.Floor(index+search.Length) != index+search.Length ||
            !SetSelection(index,index+search.Length)) return false;
        Say(FormatSelected(GetSelectedText()));
        return true;
    }
    public bool ReplaceAll(string query, string replacement)
    {
        if (Sensitive || string.IsNullOrEmpty(query) || !Buffer.Contains(query)) return false;
        return ReplaceRange(0,Buffer.Length,Buffer.Replace(query,replacement ?? ""));
    }
    public bool GoToLine(int line)
    {
        if (line < 1 || line > Layout.LineCount || !SetCaret(Layout.Line(line-1).Start)) return false;
        _lineHint = line-1;
        Say(LineText(line-1));
        return true;
    }
    public bool SelectWord()
    {
        if (Buffer.Length == 0) return false;
        int point = Cursor == Buffer.Length ? Layout.Previous(Cursor) : Cursor;
        int start = char.IsWhiteSpace(Buffer[point]) ? point : Layout.WordLeft(Layout.Next(point));
        return SelectSpan(start,Layout.WordEnd(point));
    }
    private bool SelectSpan(int start, int end)
    {
        if (!SetSelection(start,end)) return false;
        Say(FormatSelected(GetSelectedText()));
        return true;
    }
    public bool SelectLine()
    {
        var line = Layout.Line(CurrentLine);
        return SelectSpan(line.Start,line.End);
    }
    public bool SelectParagraph()
    {
        int start = Cursor == 0 ? 0 : Buffer.LastIndexOf('\n',Cursor-1)+1;
        int end = Buffer.IndexOf('\n',Cursor);
        return SelectSpan(start,end < 0 ? Buffer.Length : end);
    }
    public bool DuplicateLine()
    {
        if (!Multiline) return false;
        var (start,end) = Layout.Line(CurrentLine);
        return ReplaceRange(end,end,"\n" + Buffer.Substring(start,end-start));
    }
    public bool DeleteLine()
    {
        var (start,end) = Layout.Line(CurrentLine);
        if (end < Buffer.Length) end++;
        else if (start > 0) start--;
        return ReplaceRange(start,end,"");
    }
    public bool MoveCurrentLine(int direction)
    {
        int line = CurrentLine, next = line + direction;
        if (!Multiline || (direction != -1 && direction != 1) || next < 0 || next >= Layout.LineCount) return false;
        int column = ColumnNumber - 1;
        var a = Layout.Line(Math.Min(line,next));
        var b = Layout.Line(Math.Max(line,next));
        string swap = Buffer.Substring(b.Start,b.End-b.Start) + "\n" + Buffer.Substring(a.Start,a.End-a.Start);
        if (!ReplaceRange(a.Start,b.End,swap)) return false;
        return SetCaret(Layout.AtColumn(next,column));
    }
    private void InsertNewline()
    {
        string indent = "";
        if (AutoIndent)
        {
            int at = Selection.Start;
            int start = at == 0 ? 0 : Buffer.LastIndexOf('\n',at-1)+1;
            int end = start;
            while (end < at && Buffer[end] is ' ' or '\t') end++;
            indent = Buffer.Substring(start,end-start);
        }
        InsertText("\n" + indent);
    }
}
