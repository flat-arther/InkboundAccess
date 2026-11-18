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
            {
                string pending = "";
                foreach (Match match in Regex.Matches(paragraph, @".*?(?:[.!?][\""')\]]*(?=\s|$)|$)"))
                {
                    string sentence = match.Value.Trim();
                    if (sentence.Length == 0) continue;
                    if (pending.Length > 0 && pending.Length + sentence.Length + 1 > maxLength)
                    { yield return pending; pending = ""; }
                    pending = pending.Length == 0 ? sentence : pending + " " + sentence;
                }
                if (pending.Length > 0) yield return pending;
            }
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
