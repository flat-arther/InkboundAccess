using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;

namespace InkboundAccess.Localization
{
    /// <summary>
    /// Loads the mod's own strings from <c>assets/locale/&lt;lang&gt;/&lt;table&gt;.json</c>, each a flat
    /// <c>{ "key": "template with {vars}" }</c> map, and resolves them for <see cref="Message"/>. The language
    /// follows the game's selected Unity locale code ("en-US", "de-DE", ...). English is always loaded as the
    /// fallback, so an untranslated key reads in English rather than as a raw key.
    ///
    /// The game's locale notifications reload the tables when it changes, so a
    /// mid-session language swap applies immediately. Game content is already localized by the game; these
    /// tables cover only the mod's own role, state and structural text.
    /// </summary>
    public static class LocalizationManager
    {
        private const string Fallback = "en-US";

        // table -> (key -> string). _tables holds the current language; _fallbackTables holds English.
        private static readonly Dictionary<string, Dictionary<string, string>> _tables =
            new Dictionary<string, Dictionary<string, string>>();
        private static readonly Dictionary<string, Dictionary<string, string>> _fallbackTables =
            new Dictionary<string, Dictionary<string, string>>();

        private static string _root;
        private static string _language = Fallback;
        private static bool _listening;
        private static readonly HashSet<string> ReportedFallbacks = new HashSet<string>();

        public static string Language => _language;

        public static void Initialize(string pluginDir)
        {
            _root = Path.Combine(pluginDir, "assets", "locale");
            LoadLanguage(Fallback, _fallbackTables);
            _language = CurrentGameLanguage();
            if (_language != Fallback) LoadLanguage(_language, _tables);
            Message.LocalizationResolver = Get;
            _listening = true;
            LocalizationSettings.SelectedLocaleChanged += LocaleChanged;
            LocalizationSettings.InitializationOperation.Completed += operation =>
            {
                if (_listening) Screens.ScreenLifecycle.Schedule(RefreshLocale);
            };
            Plugin.Log.LogInfo($"[loc] initialized, language {_language}");
        }

        private static void LocaleChanged(Locale locale) => Screens.ScreenLifecycle.Schedule(RefreshLocale);

        public static void Shutdown()
        {
            if (!_listening) return;
            _listening = false;
            LocalizationSettings.SelectedLocaleChanged -= LocaleChanged;
        }

        private static void RefreshLocale()
        {
            if (!_listening) return;
            var language = CurrentGameLanguage();
            if (language == _language) return;
            ReportedFallbacks.Clear();
            _language = language;
            _tables.Clear();
            if (language != Fallback) LoadLanguage(language, _tables);
            Plugin.Log.LogInfo($"[loc] language changed to {language}");
            Screens.TrinketsScreen.LanguageChanged();
            Screens.ClassSelectScreen.LanguageChanged();
            Screens.ScreenLifecycle.Schedule(Screens.EquipmentHud.Refresh);
            Screens.ScreenLifecycle.Schedule(Screens.PartyHud.Refresh);
        }

        /// <summary>Current language, then English. Null only if both miss the key (a dev error, logged).</summary>
        public static string Get(string table, string key)
        {
            var value = Find(table, key);
            if (value == null) Plugin.Log.LogWarning($"[loc] missing string: {table}.{key}");
            return value;
        }

        public static bool Has(string table, string key) => Find(table, key) != null;

        private static string Find(string table, string key)
        {
            if (key == null) return null;
            if (_language != Fallback && _tables.TryGetValue(table, out var t) && t.TryGetValue(key, out var v))
                return v;
            if (_fallbackTables.TryGetValue(table, out var ft) && ft.TryGetValue(key, out var fv))
            {
                if (ModLog.Tracing && _language != Fallback && ReportedFallbacks.Add(table + "." + key))
                    ModLog.Trace($"[loc] {_language} using {Fallback} for {table}.{key}");
                return fv;
            }
            return null;
        }

        private static string CurrentGameLanguage()
        {
            // Unity Localization initializes asynchronously after the plugin loads; until then use English and
            // let its initialization/locale notifications update it.
            if (!LocalizationSettings.IsInitialized()) return Fallback;
            return LocalizationSettings.SelectedLocale?.Identifier.Code ?? Fallback;
        }

        private static void LoadLanguage(string language, Dictionary<string, Dictionary<string, string>> target)
        {
            target.Clear();
            var dir = Path.Combine(_root, language);
            if (!Directory.Exists(dir))
            {
                Plugin.Log.LogInfo($"[loc] no locale dir: {dir}");
                return;
            }
            var merged = new Dictionary<string, string>();
            foreach (var file in Directory.GetFiles(dir, "*.json"))
            {
                try
                {
                    if (!(Json.Parse(File.ReadAllText(file)) is Dictionary<string, object> obj))
                        throw new FormatException("expected a JSON object");
                    foreach (var p in obj)
                    {
                        if (p.Value is string s)
                        {
                            if (merged.ContainsKey(p.Key))
                                Plugin.Log.LogWarning($"[loc] duplicate key '{p.Key}' in {file}");
                            merged[p.Key] = s;
                        }
                    }
                }
                catch (Exception e)
                {
                    Plugin.Log.LogError($"[loc] failed to load {file}: {e.Message}");
                }
            }
            target[Loc.Table] = merged;
        }
    }
}
