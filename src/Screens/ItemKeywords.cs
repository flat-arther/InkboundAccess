using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using ShinyShoe;
using ShinyShoe.SharedDataLoader;
using ShinyShoe.Ares;
using InkboundAccess.Localization;
using Data = ShinyShoe.Ares.SharedSOs;

namespace InkboundAccess.Screens
{
    /// <summary>Follow native replacement references in text order, then supplemental helpers. Cycles emit once.</summary>
    internal static class ItemKeywords
    {
        internal sealed class Entry
        {
            internal string Id, NameKey, DescriptionKey;
            internal Data.AbilityData Binding;
            internal Data.VestigeSetData Set;
            internal Data.StatData Stat;
            internal bool IsBasic, IsStatusEffect, IsSetTier;
        }

        private static AssetLibrary _assets;
        private static string _language;
        private static readonly Dictionary<string, Entry> Keys = new Dictionary<string, Entry>();
        private static readonly Dictionary<string, Entry> Ids = new Dictionary<string, Entry>();
        private static readonly Dictionary<string, Entry> Names = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
        private static readonly Regex Tokens = new Regex(@"\[se\](?<caption>.*?)\[/se\]|\[(?<token>[^\[\]]+)\]", RegexOptions.Compiled | RegexOptions.Singleline);

        internal static Entry Helper(Data.HelperData data) => data == null ? null :
            new Entry { Id = "helper:" + data.Guid, NameKey = data.NameKey, DescriptionKey = data.DescriptionKey, IsBasic = data.IsStatHelper };
        internal static Entry Stat(Data.StatData data) => data == null ? null :
            new Entry { Id = "stat:" + data.Guid, NameKey = data.NameKey, DescriptionKey = data.DescriptionKey, Stat = data, IsBasic = true };

        internal static void Clear()
        {
            _assets = null; _language = null;
            Keys.Clear(); Ids.Clear(); Names.Clear();
        }

        /// <summary>Definitions reachable from the game's registered keyword replacements.</summary>
        internal static IReadOnlyList<Entry> Glossary(AssetLibrary assets, IEnumerable<string> replacementKeys)
        {
            Index(assets);
            var roots = replacementKeys.SelectMany(key => Keys.TryGetValue(key, out var entry)
                ? new[] { entry }.Concat(References(key, assets)) : References(key, assets));
            return Ordered(roots, entry => References(entry.DescriptionKey, assets))
                .Where(entry => entry.Binding == null && entry.Set == null && !entry.IsSetTier
                    && !string.IsNullOrWhiteSpace(GameText.Key(entry.NameKey))
                    && !string.IsNullOrWhiteSpace(GameText.Key(entry.DescriptionKey)))
                .GroupBy(entry => GameText.Key(entry.NameKey), StringComparer.CurrentCultureIgnoreCase)
                .Select(group => group.OrderByDescending(entry => entry.Stat != null).ThenByDescending(entry => entry.IsStatusEffect).First())
                .OrderBy(entry => GameText.Key(entry.NameKey), StringComparer.CurrentCultureIgnoreCase).ToArray();
        }

        private static void Index(AssetLibrary assets)
        {
            if (ReferenceEquals(_assets, assets) && _language == InkboundAccess.Localization.LocalizationManager.Language) return;
            _assets = null;
            Keys.Clear(); Ids.Clear(); Names.Clear();
            void Add(Entry entry, params string[] keys)
            {
                Ids[entry.Id] = entry;
                foreach (string key in keys.Where(k => !string.IsNullOrEmpty(k) && !k.StartsWith("EmptyString-"))) Keys[key] = entry;
                string name = GameText.Key(entry.NameKey);
                // Binding titles are not keyword identities: Hemorrhage also names a status.
                if (entry.Binding == null && !string.IsNullOrWhiteSpace(name)
                    && (!Names.ContainsKey(name) || entry.Set != null || entry.Stat != null || entry.IsBasic || entry.IsStatusEffect)) Names[name] = entry;
            }
            var helpers = assets.GetDataList<Data.HelperData>();
            var sets = assets.GetDataList<Data.VestigeSetData>();
            // Native TooltipVestigeSetEntryArea uses the first helper as tier text.
            // Remaining helpers can be actual status definitions (for example Molten's Burn).
            var tierHelpers = new HashSet<string>(sets.SelectMany(s => s.SetTiers)
                .Select(t => t.HelperData.FirstOrDefault()).Where(h => h != null).Select(h => h.Guid));
            var statusHelpers = new HashSet<string>(assets.GetDataList<Data.StatusEffectData>()
                .Where(s => s.HelperData != null && s.GetVisualizeInUILocation() != VisualizeInUILocation.None)
                .Select(s => s.HelperData.Guid));
            var statNames = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
            foreach (var data in helpers)
            {
                var entry = Helper(data);
                entry.IsStatusEffect = !entry.IsBasic && statusHelpers.Contains(data.Guid);
                entry.IsSetTier = tierHelpers.Contains(data.Guid);
                Add(entry, data.NameKey);
            }
            foreach (var data in assets.GetDataList<Data.StatData>())
            {
                var entry = Stat(data);
                Add(entry, data.NameKey, data.ReplacementStringKey);
                string name = GameText.Key(data.NameKey);
                if (!string.IsNullOrWhiteSpace(name)) statNames[name] = entry;
            }
            foreach (var data in assets.GetDataList<Data.AbilityData>())
                Add(new Entry { Id = "binding:" + data.Guid, NameKey = data.NameKey, DescriptionKey = data.DescriptionKey, Binding = data }, data.NameKey);
            foreach (var data in sets)
                Add(new Entry { Id = "set:" + data.Guid, NameKey = data.HelperData.NameKey,
                    DescriptionKey = data.HelperData.DescriptionKey, Set = data }, data.HelperData.NameKey);
            foreach (var helper in helpers.Where(h => h.IsStatHelper))
                if (statNames.TryGetValue(GameText.Key(helper.NameKey), out var stat)
                    && (!Keys.TryGetValue(helper.NameKey, out var existing) || existing.Set == null))
                {
                    Keys[helper.NameKey] = stat;
                    Ids["helper:" + helper.Guid] = stat;
                }
            _assets = assets; _language = InkboundAccess.Localization.LocalizationManager.Language;
        }

        internal static IEnumerable<Entry> References(string key, AssetLibrary assets, IReadOnlyDictionary<string, Entry> preferred = null)
        {
            if (assets == null || GameText.Localization == null || string.IsNullOrEmpty(key)) yield break;
            Index(assets);
            if (!GameText.Localization.TryLocalize(key, null, null, false, null, out var raw)) yield break;
            raw = LocalizationUtil.NoDraftRegex.Replace(raw, "");
            foreach (Match token in Tokens.Matches(raw))
            {
                if (token.Groups["caption"].Success)
                {
                    string captionName = TextUtil.StripRichText(token.Groups["caption"].Value);
                    if (preferred != null && preferred.TryGetValue(captionName, out var supplied)) yield return supplied;
                    else if (Names.TryGetValue(captionName, out var caption)) yield return caption;
                    continue;
                }
                string name = token.Groups["token"].Value;
                if (GameText.Localization.ReplacementStringLookupRo.TryGetReplacementString(name, out var replacement)
                    && (Keys.TryGetValue(replacement.ReplacementTextKey, out var entry)
                        || preferred != null && preferred.TryGetValue(GameText.Key(replacement.ReplacementTextKey), out entry)
                        || Names.TryGetValue(GameText.Key(replacement.ReplacementTextKey), out entry))) yield return entry;
                if (Ids.TryGetValue("binding:" + name, out var binding)) yield return binding;
                else if (Ids.TryGetValue("set:" + name, out var set)) yield return set;
                else if (GameText.Localization.LocSoGuidLookupRo != null
                    && GameText.Localization.LocSoGuidLookupRo.TryGetBaseDataNameKey(name, out var nameKey)
                    && Keys.TryGetValue(nameKey, out var named)) yield return named;
                // Data-name references are native parameters, not numeric action/status-effect parameters.
                var parts = name.Split('.');
                if (parts.Length >= 2 && (parts[0] == "ability" || parts[0] == "binding" || parts[0] == "helper")
                    && (parts.Length == 2 || parts[2] == "name")
                    && Ids.TryGetValue((parts[0] == "ability" ? "binding" : parts[0]) + ":" + parts[1], out var data)) yield return data;
            }
        }

        internal static IReadOnlyList<Entry> Expand(string key, IEnumerable<Data.HelperData> helpers, AssetLibrary assets,
            IEnumerable<Data.StatData> stats = null, bool separateBindings = false)
            => ExpandCore(key, helpers, assets, stats, separateBindings, false);

        internal static IReadOnlyList<Entry> TooltipGraph(string key, IEnumerable<Data.HelperData> helpers, AssetLibrary assets,
            bool separateBindings = false) => ExpandCore(key, helpers, assets, null, separateBindings, true);

        private static IReadOnlyList<Entry> ExpandCore(string key, IEnumerable<Data.HelperData> helpers, AssetLibrary assets,
            IEnumerable<Data.StatData> stats, bool separateBindings, bool referencedOnly)
        {
            if (assets != null) Index(assets);
            Entry Enrich(Data.HelperData data)
            {
                if (data == null) return null;
                if (data.IsStatHelper && Names.TryGetValue(GameText.Key(data.NameKey), out var stat) && stat.Stat != null) return stat;
                return Keys.TryGetValue(data.NameKey, out var entry) ? entry : Helper(data);
            }
            var supplied = (helpers ?? Enumerable.Empty<Data.HelperData>()).Select(Enrich).Where(e => e != null).ToArray();
            var preferred = supplied.Where(e => e.Binding == null && !string.IsNullOrWhiteSpace(GameText.Key(e.NameKey)))
                .GroupBy(e => GameText.Key(e.NameKey), StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
            IEnumerable<Entry> Visible(IEnumerable<Entry> entries) => entries.Where(e => e != null && (separateBindings || e.Binding == null));
            // Supplemental helpers resolve native captions, but tooltip roots must occur in the item's text.
            var roots = References(key, assets, preferred).Concat(referencedOnly ? Enumerable.Empty<Entry>() : supplied)
                .Concat((stats ?? Enumerable.Empty<Data.StatData>()).Select(Stat));
            return Ordered(Visible(roots), entry => (separateBindings && entry.Binding != null)
                || (referencedOnly && (entry.Set != null || entry.IsSetTier))
                ? Enumerable.Empty<Entry>() : Visible(References(entry.DescriptionKey, assets, preferred)));
        }

        internal static IReadOnlyList<Entry> Ordered(IEnumerable<Entry> roots, Func<Entry, IEnumerable<Entry>> children)
        {
            var result = new List<Entry>();
            var seen = new HashSet<string>();
            void Visit(Entry entry)
            {
                if (entry == null || !seen.Add(entry.Id)) return;
                result.Add(entry);
                foreach (var child in children(entry)) Visit(child);
            }
            foreach (var entry in roots) Visit(entry);
            return result;
        }

        internal static IReadOnlyList<string> TextEntries(IEnumerable<Entry> entries, ILocalizationParameterContext context,
            Func<Data.StatData, string> value = null)
        {
            // Tier helpers are traversed for their keywords, but their text already belongs to the set breakdown.
            var unique = entries.Where(e => e != null && e.Set == null && !e.IsSetTier).GroupBy(e => e.Id).Select(g => g.First()).ToArray();
            var lines = new List<string>();
            var spoken = new HashSet<string>(StringComparer.Ordinal);
            // Status effects precede the basic glossary. Encounter order is stable in both groups.
            foreach (var entry in unique.Where(e => e.IsStatusEffect).Concat(unique.Where(e => !e.IsStatusEffect)))
            {
                string name = GameText.Key(entry.NameKey), description = Message.Join("\n",
                    Message.Raw(GameText.Format(entry.DescriptionKey, context)), Message.Raw(UnitNote(entry.Stat, name))).Resolve();
                string amount = entry.Stat == null ? null : value?.Invoke(entry.Stat);
                string text = !string.IsNullOrWhiteSpace(amount)
                    ? Message.Join("\n", Message.Raw(Loc.T("items.stat_value", new { name, value = amount })), Message.Raw(description)).Resolve()
                    : !string.IsNullOrWhiteSpace(description) ? Loc.T("format.keyword", new { name, description }) : null;
                if (!string.IsNullOrWhiteSpace(text) && spoken.Add(text)) lines.Add(text);
            }
            return lines;
        }

        /// <summary>Mod explanation for stats whose native units differ from spoken distances.</summary>
        internal static string UnitNote(Data.StatData stat, string name) =>
            stat?.Guid == Buffers.BufferValues.MovementStat ? Loc.T("stats.movement_conversion", new { name }) : null;

        internal static IReadOnlyList<string> TooltipEntries(IEnumerable<Entry> entries, ILocalizationParameterContext context) =>
            TextEntries(entries.Where(e => e != null && !e.IsBasic && e.Binding == null), context);
    }
}
