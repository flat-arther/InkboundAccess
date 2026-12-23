using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Text.RegularExpressions;

namespace InkboundAccess.Localization
{
    /// <summary>Audited native icon meanings. Keep icons intact until their complete phrase is available.</summary>
    public static class GameIcons
    {
        private sealed class Definition
        {
            internal string NameKey, FallbackKey, AmountNameKey;
            internal bool EnglishFallback, RequiresContext;
            internal readonly List<string> LabelKeys = new List<string>();
            internal readonly Dictionary<string, List<string>> LiteralLabels = new Dictionary<string, List<string>>();
        }
        private sealed class KeywordDefinition { internal string Sprite, NameKey; }
        private sealed class Resolved { internal string Name; internal readonly List<string> Labels = new List<string>(); }
        private static readonly Dictionary<string, Definition> Definitions = new Dictionary<string, Definition>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, KeywordDefinition> Keywords = new Dictionary<string, KeywordDefinition>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, string> Replacements = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, Resolved> Cache = new Dictionary<string, Resolved>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> Missing = new HashSet<string>();
        private static readonly Regex Icon = new Regex(@"<(sprite|accessicon)\b[^>]*\bname\s*=\s*[""']?([^\s""'>]+)[^>]*>", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex Token = new Regex(@"\[([\w.]+)\]", RegexOptions.Compiled);
        private static readonly Regex Tags = new Regex("<[^>]+>", RegexOptions.Compiled);
        private static readonly Regex Break = new Regex(@"<(br\s*/?|/?p)>", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex Spaces = new Regex(@"[ \t]+", RegexOptions.Compiled);
        private static readonly Regex Plural = new Regex(@"^\[count:p:([^\]]+)\]$", RegexOptions.Compiled);
        private static readonly Regex NextAmount = new Regex(@"^[ \t]*([+-]?\d[\d.,\u00a0 ]*)", RegexOptions.Compiled);
        private static readonly Regex PreviousAmount = new Regex(@"([+-]?\d[\d.,\u00a0]*)[ \t]*$", RegexOptions.Compiled);
        private static Func<string, string> _nativeText;
        private static string _language;

        public static Action<string> ReportMissing { get; set; }
        /// <summary>Raw native localization lookup, without speech formatting or icon expansion.</summary>
        public static Func<string, string> NativeText
        {
            get => _nativeText;
            set { _nativeText = value; Cache.Clear(); }
        }

        public static void Initialize(string path)
        {
            var catalog = (Dictionary<string, object>)Json.Parse(File.ReadAllText(path));
            Definitions.Clear(); Keywords.Clear(); Replacements.Clear(); Cache.Clear(); Missing.Clear();
            foreach (var pair in (Dictionary<string, object>)catalog["icons"])
            {
                var data = (Dictionary<string, object>)pair.Value;
                var definition = new Definition
                {
                    NameKey = data["nameKey"] as string, FallbackKey = data["fallbackKey"] as string,
                    EnglishFallback = data["englishFallback"] is bool english && english,
                    RequiresContext = data.TryGetValue("requiresContext", out var required) && required is bool requires && requires,
                    AmountNameKey = data.TryGetValue("amountNameKey", out var amountKey) ? amountKey as string : null,
                };
                foreach (var key in (List<object>)data["labels"]) definition.LabelKeys.Add((string)key);
                if (data.TryGetValue("literalLabels", out var literals))
                    foreach (var locale in (Dictionary<string, object>)literals)
                        definition.LiteralLabels.Add(locale.Key, ((List<object>)locale.Value).ConvertAll(v => (string)v));
                Definitions.Add(pair.Key, definition);
            }
            foreach (var pair in (Dictionary<string, object>)catalog["keywords"])
            {
                var data = (Dictionary<string, object>)pair.Value;
                Keywords.Add(pair.Key, new KeywordDefinition { Sprite = (string)data["sprite"], NameKey = data["nameKey"] as string });
            }
            foreach (var pair in (Dictionary<string, object>)catalog["replacements"]) Replacements.Add(pair.Key, (string)pair.Value);
        }

        // A private speech marker preserves token semantics (e.g. Orb Chance versus Will Per Orb).
        // This markup is never written into native game UI.
        public static string Keyword(string keyword) => Keywords.ContainsKey(keyword) ? "<accessicon name=\"" + keyword + "\">" : null;

        private static string NativeLabel(string key, int depth = 0)
        {
            if (string.IsNullOrEmpty(key) || NativeText == null || depth >= 8) return null;
            string raw = NativeText(key);
            if (string.IsNullOrEmpty(raw)) return null;
            raw = Token.Replace(raw, m =>
            {
                string token = m.Groups[1].Value;
                if (Keywords.ContainsKey(token) || token == "oa" || token == "ca") return "";
                return Replacements.TryGetValue(token, out var nested) ? NativeLabel(nested, depth + 1) ?? m.Value : m.Value;
            });
            raw = Spaces.Replace(Tags.Replace(Icon.Replace(raw, ""), ""), " ").Trim();
            return raw.Length == 0 || raw.IndexOfAny(new[] { '[', ']', '\r', '\n' }) >= 0 ? null : raw;
        }

        private static string AmountName(string key, decimal amount)
        {
            if (key == null || NativeText == null) return null;
            var match = Plural.Match(NativeText(key) ?? "");
            if (!match.Success) return null;
            var forms = match.Groups[1].Value.Split('|');
            return forms.Length == 1 || Math.Abs(amount) == 1 ? forms[0] : forms[forms.Length - 1];
        }

        private static decimal NearbyAmount(string before, string after)
        {
            var match = NextAmount.Match(after);
            if (!match.Success) match = PreviousAmount.Match(before);
            return match.Success && decimal.TryParse(match.Groups[1].Value.Trim(), NumberStyles.Number,
                CultureInfo.GetCultureInfo(LocalizationManager.Language), out var number) ? number : 2;
        }

        private static Resolved Resolve(string sprite)
        {
            string language = LocalizationManager.Language;
            if (_language != language) { Cache.Clear(); _language = language; }
            if (Cache.TryGetValue(sprite, out var result)) return result;
            result = new Resolved();
            if (Definitions.TryGetValue(sprite, out var definition))
            {
                string fallback = definition.FallbackKey == null ? null : Loc.T(definition.FallbackKey);
                result.Name = definition.EnglishFallback && language == "en-US" ? fallback : NativeLabel(definition.NameKey) ?? fallback;
                foreach (string key in definition.LabelKeys)
                {
                    string label = NativeLabel(key);
                    if (!string.IsNullOrEmpty(label) && !result.Labels.Contains(label)) result.Labels.Add(label);
                }
                if (!string.IsNullOrEmpty(fallback)) result.Labels.Add(fallback);
                if (definition.LiteralLabels.TryGetValue(language, out var literalLabels)) result.Labels.AddRange(literalLabels);
                foreach (decimal amount in new[] { 1m, 2m })
                {
                    var label = AmountName(definition.AmountNameKey, amount);
                    if (!string.IsNullOrEmpty(label)) result.Labels.Add(label);
                }
                result.Labels.Sort((a, b) => b.Length.CompareTo(a.Length));
            }
            Cache.Add(sprite, result);
            return result;
        }

        // Retain line and other-icon boundaries while ignoring decorative TMP markup.
        private static string Visible(string text) => Spaces.Replace(Tags.Replace(Icon.Replace(Break.Replace(text, "\n"), "\uFFFC"), ""), " ");
        private static bool Cjk(char c) => c >= '\u2E80' && c <= '\u9FFF';
        private static bool Boundary(char a, char b) => !char.IsLetter(a) || !char.IsLetter(b) || Cjk(a) || Cjk(b);
        private static bool AlreadyLabeled(string before, string after, string label)
        {
            if (string.IsNullOrEmpty(label)) return false;
            after = after.TrimStart(' ', '\t'); before = before.TrimEnd(' ', '\t');
            if (after.StartsWith(label, StringComparison.OrdinalIgnoreCase)
                && (after.Length == label.Length || Boundary(label[label.Length - 1], after[label.Length]))) return true;
            return before.EndsWith(label, StringComparison.OrdinalIgnoreCase)
                && (before.Length == label.Length || Boundary(before[before.Length - label.Length - 1], label[0]));
        }

        public static string Format(string text) => FormatCore(text, null);
        internal static string DamageSchool(string tagId) => tagId == "IfpqPcVw" ? Resolve("DamageType_Magical").Name
            : tagId == "zeqa7QsK" ? Resolve("DamageType_Physical").Name : null;
        public static string WillName => Resolve("Resource_Mana").Name ?? Loc.T("icon.will");

        internal static string CurrencyName(string sprite, long amount) =>
            Definitions.TryGetValue(sprite, out var definition)
                ? AmountName(definition.AmountNameKey, amount) ?? Resolve(sprite).Name
                : null;
        /// <summary>One typed stat span, including an icon-only tooltip value. Never pass a multi-stat paragraph.</summary>
        public static string FormatStat(string text, string statName)
        {
            if (string.IsNullOrEmpty(statName)) throw new ArgumentException("A native stat name is required", nameof(statName));
            if (Icon.Matches(text ?? "").Count > 1) throw new ArgumentException("Expected one typed stat span", nameof(text));
            return FormatCore(text, statName);
        }
        private static string FormatCore(string text, string typedName)
        {
            if (string.IsNullOrEmpty(text)) return text;
            return Icon.Replace(text, m =>
            {
                string sprite = m.Groups[2].Value;
                KeywordDefinition keyword = null;
                if (m.Groups[1].Value.Equals("accessicon", StringComparison.OrdinalIgnoreCase))
                {
                    if (!Keywords.TryGetValue(sprite, out keyword)) return m.Value;
                    sprite = keyword.Sprite;
                }
                var resolved = Resolve(sprite);
                bool ambiguous = Definitions.TryGetValue(sprite, out var definition) && definition.RequiresContext;
                string name = typedName ?? (keyword == null ? null : NativeLabel(keyword.NameKey)) ?? (ambiguous ? null : resolved.Name);
                string before = Visible(text.Substring(0, m.Index));
                string after = Visible(text.Substring(m.Index + m.Length));
                if (typedName == null && keyword?.NameKey == null && definition?.AmountNameKey != null)
                    name = AmountName(definition.AmountNameKey, NearbyAmount(before, after)) ?? name;
                if (typedName != null)
                {
                    if (AlreadyLabeled(before, after, typedName)) return " ";
                }
                else foreach (string label in resolved.Labels)
                    if (AlreadyLabeled(before, after, label)) return " ";
                if (name == null)
                {
                    // Controller glyphs need the actual remapped action/device; do not invent button labels here.
                    if (sprite.StartsWith("PS5_") || sprite.StartsWith("SteamDeck_") || sprite.StartsWith("Switch_") || sprite.StartsWith("XboxSeriesX_")) return m.Value;
                    string id = LocalizationManager.Language + ":" + sprite;
                    if (Missing.Add(id)) ReportMissing?.Invoke("No unambiguous text icon meaning: " + id);
                    name = Loc.T("icon.unlabeled");
                }
                return Message.Localized(Loc.Table, "icon.inline", new { name }).ResolveRaw();
            });
        }
    }
}
