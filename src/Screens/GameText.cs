using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using InkboundAccess.Localization;
using ShinyShoe;
using ShinyShoe.Ares;
using ShinyShoe.SharedDataLoader;
using TMPro;
using UnityEngine.Localization;
using UnityEngine.Localization.Components;
using Data = ShinyShoe.Ares.SharedSOs;

namespace InkboundAccess.Screens
{
    /// <summary>Reads text the game shows: localized string events, button labels and data name keys.</summary>
    public static class GameText
    {
        /// <summary>The game's localization, captured when a screen registers. Needed to resolve data keys.</summary>
        private static LocalizationSystem.State.IReadonly _localization;
        public static LocalizationSystem.State.IReadonly Localization
        {
            get => _localization;
            set
            {
                _localization = value;
                GameIcons.NativeText = key => value != null && value.TryLocalize(key, null, null, false, null, out var raw) ? raw : null;
            }
        }

        public static string WillCost(int amount) => Loc.T("format.resource_cost", new { amount, resource = GameIcons.WillName });

        internal static string BindingName(string name, bool critical) => critical
            ? Loc.T("binding.critical_name", new { name }) : name;

        public static string CurrencyName(CurrencyVisualEntry currency, long amount)
        {
            if (currency == null) return "";
            // Match native unlock notifications: give this read its own count
            // variable without changing the shared currency asset's string.
            var text = new LocalizedString {
                TableReference = currency.LocString.TableReference,
                TableEntryReference = currency.LocString.TableEntryReference };
            text.SetLongVariable("count", amount);
            return TextUtil.StripRichText(text.GetLocalizedString());
        }
        public static string Cooldown(int turns) => turns > 0 ? Loc.T("format.cooldown", new { turns }) : "";

        /// <summary>Append the native card's stat/keyword explanations, shared with aspect readouts.</summary>
        public static string WithKeywords(string text, IEnumerable<Data.HelperData> helpers,
            ILocalizationParameterContext context, IEnumerable<Data.StatData> stats = null, string sourceKey = null, AssetLibrary assets = null)
        {
            var parts = new List<Message> { Message.Raw(text) };
            assets = assets ?? Exploration.WorldModel.Application?.AssetLibrary;
            if (assets != null)
            {
                parts.AddRange(ItemKeywords.TextEntries(ItemKeywords.Expand(sourceKey, helpers, assets, stats), context).Select(entry => Message.Raw(entry)));
                return Message.Join("\n", parts.ToArray()).Resolve();
            }
            var seen = new HashSet<string>();
            void Add(string id, string nameKey, string descriptionKey)
            {
                if (!seen.Add(id)) return;
                string name = Format(nameKey, context), description = Format(descriptionKey, context);
                if (name == "" && description == "") return;
                parts.Add(Message.Raw(Loc.T("format.keyword", new { name, description })));
            }
            foreach (var helper in helpers ?? Enumerable.Empty<Data.HelperData>())
                if (helper != null) Add("helper:" + helper.Guid, helper.NameKey, helper.DescriptionKey);
            foreach (var stat in stats ?? Enumerable.Empty<Data.StatData>())
                if (stat != null) Add("stat:" + stat.Guid, stat.NameKey, stat.DescriptionKey);
            return Message.Join("\n", parts.ToArray()).Resolve();
        }

        internal static string BindingKeywords(string text, Data.AbilityData data, EntityHandle owner,
            WorldState.IReadonly world, AssetLibrary assets)
        {
            var helpers = new List<Data.HelperData>();
            StatusEffectHelper.PopulateAdditionalHelperDatasFromAbilityData(data, owner, world.GetStatusEffectDBRo(), helpers);
            using (UnitEntityLocalizationContext.GetFromPool(owner, owner, DamagePreviewType.HelperData, assets, world, out var context))
                return WithKeywords(text, helpers, context, sourceKey: data.DescriptionKey, assets: assets);
        }

        internal static string EquipmentKeywords(string text, Data.EquipmentData data, EntityHandle owner,
            WorldState.IReadonly world, AssetLibrary assets)
        {
            using (UnitEntityLocalizationContext.GetFromPool(owner, owner, DamagePreviewType.HelperData, assets, world, out var context))
                return WithKeywords(text, data.AdditionalHelperDatas, context,
                    data.GetEquipmentAttributeStatEntries().Where(s => s.IsPrimaryAttribute).Select(s => s.StatData), data.DescriptionKey, assets);
        }

        internal static string EffectKeywords(string text, Data.StatusEffectData data, EntityHandle owner,
            WorldState.IReadonly world, AssetLibrary assets)
        {
            using (StatusEffectDataLocalizationContext.GetFromPool(data, owner, owner, world, assets, out var context))
                return WithKeywords(text, data.GetAdditionalHelperDatas(), context, sourceKey: data.DescriptionKey, assets: assets);
        }

        /// <summary>Use the actual stat for icon-only tooltip rows; a shared sprite does not identify a stat.</summary>
        public static string StatValue(string preparedSpan, ShinyShoe.Ares.SharedSOs.StatData stat) =>
            TextUtil.StripRichText(GameIcons.FormatStat(preparedSpan, Key(stat.NameKey)));

        /// <summary>
        /// The resolved string of a localize event. Resolved from its string reference rather than the TMP text,
        /// which can still hold a pooled visual's previous string for a frame.
        /// </summary>
        public static string Of(LocalizeStringEvent locEvent)
        {
            if (locEvent == null) return "";
            try
            {
                var text = locEvent.StringReference?.GetLocalizedString();
                if (!string.IsNullOrEmpty(text)) return TextUtil.StripRichText(text);
            }
            catch (Exception e)
            {
                Plugin.Log.LogDebug($"[GameText] {locEvent.name}: {e.Message}");
            }
            return Of(locEvent.GetComponent<TMP_Text>());
        }

        public static string Of(TMP_Text text) => text == null ? "" : TextUtil.StripRichText(text.text) ?? "";

        public static string Label(GameUIButton button)
        {
            if (button == null) return "";
            button.TryGetLabel(out var label, out var locEvent);
            var text = Of(locEvent);
            return text != "" ? text : Of(label);
        }

        private static readonly Dictionary<string, LocalizedString> UiStrings = new Dictionary<string, LocalizedString>();

        /// <summary>Native static UI captions whose label lives outside the interactive component.
        /// Keep the localized reference, not translated text, so a language change is reflected immediately.</summary>
        public static string UI(string key) => Native("UIStaticStringTable", key);
        public static string DialogOption(string option) => Native("DialogStaticStringTable", "Dialog_Option_" + option);
        public static string CosmeticSlot(CosmeticSlotType slot, bool fullEmoteName = true) => Native("CosmeticSlotStaticStringTable",
            "CosmeticSlot_" + (!fullEmoteName && slot.IsEmoteSlot() ? "Emote" : slot == CosmeticSlotType.None ? "CosmeticBundle" : slot.ToString()));

        private static TooltipTitleArea _tooltipTitle;

        /// <summary>The item type the native tooltip title shows (Vestige, Head Slot, ...), or empty when the
        /// game shows none or its type data is not loaded. Mirrors <c>TooltipTitleArea.Set</c>.</summary>
        public static string ItemType(object data)
        {
            try
            {
                if (data is Data.CosmeticData cosmetic) return CosmeticSlot(cosmetic.CosmeticSlotType, fullEmoteName: false);
                if (data is Data.CosmeticBundleData) return CosmeticSlot(CosmeticSlotType.None);
                if (_tooltipTitle == null) _tooltipTitle = UnityEngine.Resources.FindObjectsOfTypeAll<TooltipTitleArea>().FirstOrDefault();
                var equipmentTypes = _tooltipTitle != null ? _tooltipTitle.equipmentTypeVisualData : null;
                var dataTypes = _tooltipTitle != null ? _tooltipTitle.dataTypesVisualData : null;
                switch (data)
                {
                    case Data.EquipmentData equipment: return equipmentTypes == null ? "" : Safe(equipmentTypes.GetEquipmentTypeNameKey(equipment.EquipmentType));
                    case Data.PlainItemData _: return dataTypes == null ? "" : Safe(dataTypes.GetPlainItemNameKey());
                    case Data.QuestRewardLootPackData _: return dataTypes == null ? "" : Safe(dataTypes.GetQuestRewardLootPackNameKey());
                    case Data.PlayerRecordLootPackData pack:
                        return !string.IsNullOrEmpty(pack.ItemTypeName) ? Safe(pack.ItemTypeName) : dataTypes == null ? "" : Safe(dataTypes.GetPlayerRecordLootPackNameKey());
                    default: return "";
                }
            }
            catch (Exception error) { Plugin.Log.LogError($"[GameText] item type: {error}"); return ""; }
        }

        // The native title localizes type names with LocalizeSafe, which also accepts literal names.
        private static string Safe(string key) =>
            string.IsNullOrEmpty(key) || Localization == null ? "" : TextUtil.StripRichText(Localization.LocalizeSafe(key)) ?? "";

        private static string Native(string table, string key)
        {
            try
            {
                string identity = table + ":" + key;
                if (!UiStrings.TryGetValue(identity, out var reference))
                    UiStrings[identity] = reference = new LocalizedString {
                        TableReference = table, TableEntryReference = key };
                return TextUtil.StripRichText(reference.GetLocalizedString()) ?? "";
            }
            catch (Exception e)
            {
                Plugin.Log?.LogDebug($"[GameText:UI] {key}: {e.Message}");
                return "";
            }
        }

        private static readonly Regex Parameter = new Regex(@"\[([^\[\]]+)\]", RegexOptions.Compiled);

        /// <summary>
        /// Localizes a key and fills its [parameter] tokens (damage, stacks, keywords) from the game's parameter
        /// context, the way ability cards and tooltips do. The game's own pass (ApplyParameters) leaves the tokens
        /// in place under the mod, so they are resolved here through the same context and replacement strings.
        /// </summary>
        public static string Format(string key, ILocalizationParameterContext context)
        {
            if (string.IsNullOrEmpty(key) || Localization == null) return "";
            if (!Localization.TryLocalize(key, null, null, false, null, out var raw)) return "";
            return TextUtil.StripRichText(Fill(raw, context, 0)) ?? "";
        }

        /// <summary>Resolve parameters left in a prepared card, preserving its stats and draft-specific filtering.</summary>
        public static string Prepared(string text, ILocalizationParameterContext context) =>
            TextUtil.StripRichText(Fill(text ?? "", context, 0)) ?? "";

        private static string Fill(string text, ILocalizationParameterContext context, int depth)
        {
            text = text.Replace("[oa]", "").Replace("[ca]", "");
            text = LocalizationUtil.NoDraftRegex.Replace(text, "");
            return Parameter.Replace(text, m => Resolve(m.Groups[1].Value, context, depth));
        }

        private static string Resolve(string name, ILocalizationParameterContext context, int depth)
        {
            try
            {
                var icon = InkboundAccess.Localization.GameIcons.Keyword(name);
                if (icon != null) return icon;
                // Totem aura contexts report every parameter as handled, with empty text for
                // keyword replacements such as damage or Hex. Fall through to the native lookup.
                if (context != null && context.TryGetLocalizationParameterReplacementText(name, out var value)
                    && !string.IsNullOrEmpty(value))
                    return value;
                int colon = name.IndexOf(':');
                if (context != null && colon > 0 && context.TryGetLocalizationParameterPluralAmount(name.Substring(0, colon), out int amount))
                {
                    string format = name.Substring(colon + 1);
                    if (Regex.IsMatch(format, @"^[nNfFpP]\d?$") || format == "0") return amount.ToString(format);
                }
                if (depth < 4 && Localization != null && Localization.ReplacementStringLookupRo.TryGetReplacementString(name, out var replacement)
                    && Localization.TryLocalize(replacement.ReplacementTextKey, null, null, false, null, out var raw))
                    return Fill(raw, context, depth + 1);
            }
            catch (Exception e)
            {
                Plugin.Log.LogDebug($"[GameText] parameter {name}: {e.Message}");
            }
            Plugin.Log.LogWarning($"[GameText] unresolved parameter {name}");
            return "";
        }

        /// <summary>Localizes a game string key, or "" when it can't be resolved yet.</summary>
        public static string Key(string key)
        {
            if (string.IsNullOrEmpty(key) || Localization == null) return "";
            return Localization.TryLocalize(key, out var text) ? TextUtil.StripRichText(text) ?? "" : "";
        }
    }
}
