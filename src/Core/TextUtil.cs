using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace InkboundAccess
{
    /// <summary>Cleans game-sourced strings for speech. Inkbound UI text is TextMeshPro rich text.</summary>
    public static class TextUtil
    {
        /// <summary>Keep complete sentences together, targeting a readable review-section length.</summary>
        public static IEnumerable<string> ReviewSections(string text, int maxLength)
        {
            if (string.IsNullOrWhiteSpace(text)) yield break;
            foreach (var paragraph in StripRichText(text).Split('\n'))
                foreach (var (start, end) in ReviewSectionRanges(paragraph, maxLength))
                    yield return paragraph.Substring(start, end - start);
        }

        private static readonly Regex Sentence = new Regex(
            @".*?(?:[.!?][""')\]]*(?=\s|$)|[。！？]+[」』）】]*\p{M}*|$)", RegexOptions.Compiled);

        /// <summary>Group whole sentences from one paragraph, returning offsets into the input text.</summary>
        internal static IEnumerable<(int Start, int End)> ReviewSectionRanges(string paragraph, int maxLength)
        {
            int sectionStart = -1, sectionEnd = 0;
            foreach (Match match in Sentence.Matches(paragraph))
            {
                int start = match.Index, end = start + match.Length;
                while (start < end && char.IsWhiteSpace(paragraph[start])) start++;
                while (end > start && char.IsWhiteSpace(paragraph[end - 1])) end--;
                if (start == end) continue;

                if (sectionStart >= 0 && end - sectionStart > maxLength)
                {
                    yield return (sectionStart, sectionEnd);
                    sectionStart = -1;
                }
                if (sectionStart < 0) sectionStart = start;
                sectionEnd = end;
            }
            if (sectionStart >= 0) yield return (sectionStart, sectionEnd);
        }
        // Sub/superscripts are decorative; drop the tag and its content.
        private static readonly Regex SubSup =
            new Regex("<(sub|sup)>.*?</(sub|sup)>", RegexOptions.Compiled | RegexOptions.Singleline | RegexOptions.IgnoreCase);
        private static readonly Regex RichTextTag = new Regex("<[^>]+>", RegexOptions.Compiled);
        private static readonly Regex LineBreak = new Regex(@"<br\s*/?>", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex Whitespace = new Regex(@"[^\S\n]+", RegexOptions.Compiled);
        private static readonly Regex SpaceBeforePeriod = new Regex(@"(?<=\S) +(?=\.(?:\s|$))", RegexOptions.Compiled);

        public static string StripRichText(string s)
        {
            if (string.IsNullOrEmpty(s)) return s;
            s = Localization.GameIcons.Format(s);
            s = SubSup.Replace(s, "");
            s = LineBreak.Replace(s, "\n");
            // Tags are usually inline (e.g. a drop cap "<size=200%>N</size>ew"), so remove them without
            // inserting a space.
            s = RichTextTag.Replace(s, "");
            // Preserve authored line breaks, including those in localized/composed readouts.
            s = Whitespace.Replace(s.Replace("\r\n", "\n").Replace('\r', '\n'), " ");
            return s.Trim();
        }

        /// <summary>Flatten composed lines only at the output boundary, after normal text/icon filtering.</summary>
        public static string ForSpeech(string text)
        {
            text = StripRichText(text);
            if (string.IsNullOrEmpty(text)) return text;
            text = SpaceBeforePeriod.Replace(text, "");
            if (text.IndexOf('\n') < 0) return text;
            var output = new StringBuilder();
            foreach (var rawLine in text.Split('\n'))
            {
                var line = rawLine.Trim();
                if (line.Length == 0) continue;
                if (output.Length > 0)
                    output.Append(char.IsPunctuation(output[output.Length - 1]) ? " " : ", ");
                output.Append(line);
            }
            return output.ToString();
        }
    }
}
