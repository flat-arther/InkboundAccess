using System;
using System.Collections.Generic;
using System.Globalization;

namespace InkboundAccess.UI.Widgets
{
    /// <summary>Character and line boundaries as offsets into the original buffer.</summary>
    internal sealed class EditTextLayout
    {
        private readonly int[] _characters;
        private readonly List<(int Start, int End)> _lines = new List<(int, int)>();

        public string Text { get; }
        public int Width { get; }
        public int LineCount => _lines.Count;

        public EditTextLayout(string text, int width)
        {
            Text = text;
            Width = width;
            _characters = CharacterStarts(text);
            int start = 0;
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] != '\n') continue;
                AddLines(start, i);
                start = i + 1;
            }
            AddLines(start, text.Length);
        }

        private static int[] CharacterStarts(string text)
        {
            // Older Unity runtimes can split emoji sequences even when StringInfo handles accents.
            var starts = new List<int>();
            int regionalIndicators = 0;
            foreach (int pos in StringInfo.ParseCombiningCharacters(text))
            {
                int scalar = char.IsSurrogatePair(text, pos) ? char.ConvertToUtf32(text, pos) : text[pos];
                bool regional = scalar >= 0x1F1E6 && scalar <= 0x1F1FF;
                bool joined = pos > 0 && text[pos - 1] == '\u200D' && !char.IsWhiteSpace(text[pos]);
                bool extending = scalar == 0x200D || (scalar >= 0x1F3FB && scalar <= 0x1F3FF)
                    || (scalar >= 0xE0020 && scalar <= 0xE007F);
                if (pos == 0 || (!joined && !(extending && !char.IsWhiteSpace(text[pos - 1]))
                    && !(regional && regionalIndicators % 2 == 1)))
                    starts.Add(pos);
                regionalIndicators = regional ? regionalIndicators + 1 : 0;
            }
            starts.Add(text.Length);
            return starts.ToArray();
        }

        private int CharacterIndex(int pos)
        {
            int index = Array.BinarySearch(_characters, pos);
            return index >= 0 ? index : ~index - 1;
        }

        public int Next(int pos) => _characters[Math.Min(_characters.Length - 1, CharacterIndex(pos) + 1)];
        public int Previous(int pos)
        {
            int index = CharacterIndex(pos);
            return _characters[_characters[index] == pos ? Math.Max(0, index - 1) : index];
        }
        public int Floor(int pos) => _characters[CharacterIndex(pos)];
        public string CharacterAt(int pos) => Text.Substring(pos, Next(pos) - pos);

        private enum WordPart { Space, LineBreak, Word, Punctuation }

        private WordPart PartAt(int pos)
        {
            if (Text[pos] == '\n') return WordPart.LineBreak;
            if (char.IsWhiteSpace(Text[pos])) return WordPart.Space;
            var category = CharUnicodeInfo.GetUnicodeCategory(Text, pos);
            return char.IsPunctuation(Text, pos) && category != UnicodeCategory.ConnectorPunctuation
                ? WordPart.Punctuation : WordPart.Word;
        }

        public int WordLeft(int pos)
        {
            while (pos > 0 && PartAt(Previous(pos)) == WordPart.Space) pos = Previous(pos);
            if (pos == 0) return 0;
            var part = PartAt(Previous(pos));
            if (part == WordPart.LineBreak) return Previous(pos);
            while (pos > 0 && PartAt(Previous(pos)) == part) pos = Previous(pos);
            return pos;
        }

        private int WordEnd(int pos)
        {
            if (pos == Text.Length) return pos;
            var part = PartAt(pos);
            if (part == WordPart.LineBreak) return Next(pos);
            while (pos < Text.Length && PartAt(pos) == part) pos = Next(pos);
            return pos;
        }

        public int WordRight(int pos)
        {
            if (pos == Text.Length) return pos;
            if (PartAt(pos) == WordPart.Space) pos = WordEnd(pos);
            if (pos < Text.Length) pos = WordEnd(pos);
            if (pos < Text.Length && PartAt(pos) == WordPart.Space) pos = WordEnd(pos);
            return pos;
        }

        public string WordAt(int pos) => pos == Text.Length || PartAt(pos) == WordPart.Space
            ? CharacterAt(pos) : Text.Substring(pos, WordEnd(pos) - pos);

        public (int Start, int End) Line(int index) => _lines[index];

        public int EndOfLine(int line)
        {
            int end = _lines[line].End;
            // At a soft break, End includes the separator up to the next line's start.
            return line + 1 < _lines.Count && end < Text.Length && Text[end] != '\n'
                ? _lines[line + 1].Start : end;
        }

        public int LineAt(int pos, int? hint)
        {
            // At a soft break, End can stop on the preceding line at the next line's start.
            if (hint is int i && pos >= _lines[i].Start && pos <= EndOfLine(i)) return i;
            int low = 0, high = _lines.Count - 1;
            while (low < high)
            {
                int mid = (low + high + 1) / 2;
                if (_lines[mid].Start <= pos) low = mid;
                else high = mid - 1;
            }
            return low;
        }

        public int Column(int line, int pos) => CharacterIndex(pos) - CharacterIndex(_lines[line].Start);

        public int AtColumn(int line, int column)
        {
            int start = CharacterIndex(_lines[line].Start);
            return _characters[Math.Min(start + column, CharacterIndex(EndOfLine(line)))];
        }

        private void AddLines(int start, int end)
        {
            int first = _lines.Count;
            if (Width > 0 && end - start > Width)
            {
                foreach (var (from, to) in TextUtil.ReviewSectionRanges(Text.Substring(start, end - start), Width))
                    _lines.Add((start + from, start + to));
            }
            if (_lines.Count == first)
            {
                _lines.Add((start, end));
                return;
            }
            // Keep the authored paragraph edges available to Home and End.
            _lines[first] = (start, _lines[first].End);
            int last = _lines.Count - 1;
            _lines[last] = (_lines[last].Start, end);
        }
    }
}
