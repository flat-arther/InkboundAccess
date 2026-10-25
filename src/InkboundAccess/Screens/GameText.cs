using System;
using System.Text.RegularExpressions;
using ShinyShoe;
using TMPro;
using UnityEngine.Localization.Components;

namespace InkboundAccess.Screens
{
    /// <summary>Reads text the game shows: localized string events, button labels and data name keys.</summary>
    public static class GameText
    {
        /// <summary>The game's localization, captured when a screen registers. Needed to resolve data keys.</summary>
        public static LocalizationSystem.State.IReadonly Localization { get; set; }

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
                if (context != null && context.TryGetLocalizationParameterReplacementText(name, out var value))
                    return value;
                if (depth < 4 && Localization.ReplacementStringLookupRo.TryGetReplacementString(name, out var replacement)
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
            return TextUtil.StripRichText(Localization.LocalizeSafe(key)) ?? "";
        }
    }
}
