using System.Collections.Generic;
using System.Text.RegularExpressions;
namespace NodeUI;
internal static class TextLayout
{
        private static readonly Regex Sentence = new Regex(
            @".*?(?:[.!?][""')\]]*(?=\s|$)|[。！？]+[」』）】]*\p{M}*|$)");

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
}
