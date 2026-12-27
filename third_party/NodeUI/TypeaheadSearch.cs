#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using NodeUI.Widgets;

namespace NodeUI
{
    public enum SearchMatchTier { StartWholeWord, StartPrefix, WholeWord, Prefix, Substring, WordPrefixAbbreviation }

    /// <summary>A searchable widget with caller-provided text and stable traversal order.</summary>
    public sealed class SearchCandidate
    {
        public Widget? Widget { get; }
        public string Label { get; }
        public string Tooltip { get; }
        public int BreadthFirstIndex { get; }
        internal string FoldedLabel { get; }
        internal string FoldedTooltip { get; }
        public SearchCandidate(Widget? widget, string label, int index, string? tooltip = null)
        {
            Widget = widget; Label = label ?? ""; Tooltip = tooltip ?? ""; BreadthFirstIndex = index;
            FoldedLabel = TypeaheadSearch.FoldText(Label); FoldedTooltip = TypeaheadSearch.FoldText(Tooltip);
        }
    }

    public sealed class SearchResult
    {
        public SearchCandidate Candidate { get; internal set; } = default!;
        public SearchMatchTier Tier { get; internal set; }
        public int SourceRank { get; internal set; }
        /// <summary>One-based UTF-8 byte position, matching the Civ search helper.</summary>
        public int MatchPosition { get; internal set; }
        public int TextLength { get; internal set; }
        public int Proximity { get; internal set; }
    }

    /// <summary>Port of CAIWidgetHelpers_Search's complete widget typeahead matching/ranking pipeline.</summary>
    public static class TypeaheadSearch
    {
        private const string Separators = " -_/\\()[]{}.,:;\t\n";
        private const string InvalidStarts = "\"'/\\<>|?*:;.,()[]{}+=%`~!@#$^&_-";
        private static readonly Dictionary<char, char> Folding = CreateFolding();

        private static Dictionary<char, char> CreateFolding()
        {
            var result = new Dictionary<char, char>();
            // Latin-1/Extended-A and the four Romanian code points supported by Civ's CP_FOLD.
            var groups = new[] {
                "aÀÁÂÃÄÅàáâãäåĀāĂăĄą", "cÇçĆćĈĉĊċČč", "dĎďĐđ", "eÈÉÊËèéêëĒēĔĕĖėĘęĚě",
                "gĜĝĞğĠġĢģ", "iÌÍÎÏìíîïĨĩĪīĬĭĮįİı", "lĹĺĻļĽľĿŀŁł", "nÑñŃńŅņŇň",
                "oÒÓÔÕÖØòóôõöøŌōŎŏŐő", "rŔŕŖŗŘř", "sŚśŜŝŞşŠšȘș", "tŢţŤťŦŧȚț",
                "uÙÚÛÜùúûüŨũŪūŬŭŮůŰűŲų", "yÝýÿŶŷŸ", "zŹźŻżŽž",
            };
            foreach (var group in groups) foreach (char character in group.Skip(1)) result[character] = group[0];
            return result;
        }

        public static string FoldText(string text)
        {
            if (string.IsNullOrEmpty(text)) return text ?? "";
            var output = new StringBuilder(text.Length);
            foreach (char character in text)
                output.Append(character >= 'A' && character <= 'Z' ? (char)(character + 32)
                    : Folding.TryGetValue(character, out var folded) ? folded : character);
            return output.ToString();
        }

        public static bool IsValidSearchStartCharacter(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            if (Encoding.UTF8.GetByteCount(text) != 1) return true;
            char c = text[0];
            return c >= 32 && c != ' ' && !(c >= '0' && c <= '9') && InvalidStarts.IndexOf(c) < 0;
        }

        // Preserve the reference helper's boundary convention, including its end-position check.
        private static bool WordBoundary(string text, int index) => index <= 0 || Separators.IndexOf(text[index - 1]) >= 0;

        private static List<(string Text, int Position)> Words(string text)
        {
            var words = new List<(string, int)>();
            int start = -1;
            for (int i = 0; i <= text.Length; i++)
                if (i == text.Length || Separators.IndexOf(text[i]) >= 0)
                {
                    if (start >= 0) words.Add((text.Substring(start, i - start), start));
                    start = -1;
                }
                else if (start < 0) start = i;
            return words;
        }

        private static int MatchPosition(string text, string query, SearchMatchTier tier)
        {
            if (query.Length == 0 || text.Length == 0) return -1;
            if (tier == SearchMatchTier.WordPrefixAbbreviation)
            {
                var labelWords = Words(text); var queryWords = Words(query);
                if (queryWords.Count == 0 || queryWords.Count > labelWords.Count) return -1;
                for (int start = 0; start <= labelWords.Count - queryWords.Count; start++)
                {
                    bool matched = true;
                    for (int i = 0; i < queryWords.Count; i++)
                        if (!labelWords[start + i].Text.StartsWith(queryWords[i].Text, StringComparison.Ordinal)) { matched = false; break; }
                    if (matched) return labelWords[start].Position;
                }
                return -1;
            }
            int position = text.IndexOf(query, StringComparison.Ordinal);
            while (position >= 0)
            {
                bool match;
                switch (tier)
                {
                    case SearchMatchTier.StartWholeWord: match = position == 0 && WordBoundary(text, position + query.Length); break;
                    case SearchMatchTier.StartPrefix: match = position == 0; break;
                    case SearchMatchTier.WholeWord: match = WordBoundary(text, position) && WordBoundary(text, position + query.Length); break;
                    case SearchMatchTier.Prefix: match = WordBoundary(text, position); break;
                    default: match = true; break;
                }
                if (match) return position;
                position = text.IndexOf(query, position + 1, StringComparison.Ordinal);
            }
            return -1;
        }

        public static SearchResult? ScoreCandidate(SearchCandidate candidate, string foldedQuery, SearchMatchTier tier,
            string? foldedText = null, int? textLength = null, int sourceRank = 0)
        {
            string text = foldedText ?? candidate.FoldedLabel;
            int position = MatchPosition(text, foldedQuery ?? "", tier);
            return position < 0 ? null : new SearchResult { Candidate = candidate, Tier = tier, SourceRank = sourceRank,
                MatchPosition = Encoding.UTF8.GetByteCount(text.Substring(0, position)) + 1,
                TextLength = textLength ?? Encoding.UTF8.GetByteCount(candidate.Label) };
        }

        public static SearchResult? MatchSearchText(string label, string query)
        {
            if (string.IsNullOrEmpty(label) || string.IsNullOrEmpty(query)) return null;
            var candidate = new SearchCandidate(null, label, 0);
            return ScoreText(candidate, FoldText(query), false, null);
        }

        public static int CompareResults(SearchResult a, SearchResult b)
        {
            int result = b.Proximity.CompareTo(a.Proximity);
            if (result == 0) result = a.SourceRank.CompareTo(b.SourceRank);
            if (result == 0) result = a.Tier.CompareTo(b.Tier);
            if (result == 0) result = a.MatchPosition.CompareTo(b.MatchPosition);
            if (result == 0) result = a.TextLength.CompareTo(b.TextLength);
            if (result == 0) result = a.Candidate.BreadthFirstIndex.CompareTo(b.Candidate.BreadthFirstIndex);
            return result;
        }

        private static Dictionary<Widget, int>? FocusDepths(Widget? anchor, Widget root)
        {
            var chain = new List<Widget>();
            for (var node = anchor; node != null; node = node.Parent)
            {
                chain.Add(node);
                if (node == root) return chain.Select((w, i) => (w, Depth: chain.Count - i - 1)).ToDictionary(x => x.w, x => x.Depth);
            }
            return null;
        }

        private static SearchResult? ScoreText(SearchCandidate candidate, string query, bool tooltip, Dictionary<Widget, int>? depths)
        {
            string text = tooltip ? candidate.FoldedTooltip : candidate.FoldedLabel;
            for (var tier = SearchMatchTier.StartWholeWord; tier <= SearchMatchTier.WordPrefixAbbreviation; tier++)
            {
                var result = ScoreCandidate(candidate, query, tier, text,
                    Encoding.UTF8.GetByteCount(tooltip ? candidate.Tooltip : candidate.Label), tooltip ? 1 : 0);
                if (result == null) continue;
                result.Proximity = depths == null ? 0 : -1;
                if (depths != null)
                    for (var node = candidate.Widget; node != null; node = node.Parent)
                        if (depths.TryGetValue(node, out int depth)) { result.Proximity = depth; break; }
                return result;
            }
            return null;
        }

        public static IReadOnlyList<SearchResult> FindResults(Container root, string query, Widget? anchor = null, bool includeTooltips = true)
        {
            if (root == null || string.IsNullOrEmpty(query)) return new SearchResult[0];
            var depths = FocusDepths(anchor ?? root.Manager?.FocusedWidget, root);
            var labels = new List<SearchResult>(); var tooltips = new List<SearchResult>();
            string folded = FoldText(query);
            foreach (var candidate in root.GetTypeToFindCandidates(includeTooltips) ?? Enumerable.Empty<SearchCandidate>())
            {
                if (candidate?.Widget == null || candidate.Widget.IsLocallyHidden()) continue;
                var result = ScoreText(candidate, folded, false, depths);
                if (result != null) labels.Add(result);
                else if (includeTooltips && (result = ScoreText(candidate, folded, true, depths)) != null) tooltips.Add(result);
            }
            labels.Sort(CompareResults); tooltips.Sort(CompareResults); labels.AddRange(tooltips);
            return labels;
        }

        public static IEnumerable<SearchCandidate> CollectCandidates(Container root, int maxDepth, bool includeTooltips = true)
        {
            var level = root.Children.ToList(); int index = 1;
            for (int depth = 0; depth <= maxDepth && level.Count > 0; depth++)
            {
                var next = new List<Widget>();
                foreach (var widget in level)
                {
                    if (widget.IsLocallyHidden()) continue;
                    string label = widget.GetLabel();
                    if (widget.Focusable && label.Length > 0) yield return new SearchCandidate(widget, label, index++, includeTooltips ? widget.GetDescription() : "");
                    // These native-style widgets hide children through parent visibility rather than
                    // local predicates; respect that while still searching closed tree branches.
                    if (widget is Dropdown dropdown && !dropdown.IsOpen) continue;
                    if (!root.SearchCollapsed && widget.ExpandedState == false) continue;
                    if (widget is TabControl tabs) next.AddRange(widget.Children.Where(w => tabs.IsChildVisible(w)));
                    else next.AddRange(widget.Children);
                }
                level = next;
            }
        }
    }
}
