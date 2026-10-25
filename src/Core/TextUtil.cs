using System.Text.RegularExpressions;

namespace InkboundAccess
{
    /// <summary>Cleans game-sourced strings for speech. Inkbound UI text is TextMeshPro rich text.</summary>
    public static class TextUtil
    {
        // Sub/superscripts are decorative; drop the tag and its content.
        private static readonly Regex SubSup =
            new Regex("<(sub|sup)>.*?</(sub|sup)>", RegexOptions.Compiled | RegexOptions.Singleline | RegexOptions.IgnoreCase);
        private static readonly Regex RichTextTag = new Regex("<[^>]+>", RegexOptions.Compiled);
        private static readonly Regex Whitespace = new Regex(@"\s+", RegexOptions.Compiled);

        public static string StripRichText(string s)
        {
            if (string.IsNullOrEmpty(s)) return s;
            s = SubSup.Replace(s, "");
            // Tags are usually inline (e.g. a drop cap "<size=200%>N</size>ew"), so remove them without
            // inserting a space.
            s = RichTextTag.Replace(s, "");
            s = Whitespace.Replace(s, " ");
            return s.Trim();
        }
    }
}
