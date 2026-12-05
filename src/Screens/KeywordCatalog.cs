using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using ShinyShoe;
using ShinyShoe.EcsEventSystem;
using ShinyShoe.SharedDataLoader;

namespace InkboundAccess.Screens
{
    /// <summary>Prepare static keyword identities/names when native localization and resources are ready.</summary>
    [HarmonyPatch]
    internal static class KeywordCatalog
    {
        internal sealed class Item
        {
            internal ItemKeywords.Entry Definition;
            internal string Name;
        }

        // Independent services, never the native system's pooled Components.
        private static AssetLibrary _assets, _preparedAssets;
        private static LocalizationSystem.State.IReadonly _localization;
        private static ResourceRegistrySystem.State.IReadonly _resources;
        private static AllReplacementStringsData _preparedResource;
        private static string _preparedLanguage;
        private static bool _tablesReady, _replacementsReady;
        private static IReadOnlyList<Item> _items;
        internal static int Revision { get; private set; }

        internal static void Restore(ClientApplicationState app)
        {
            Configure(app.AssetLibrary, app.GetLocalizationRo(), app.GetResourceRegistryRo(), app.Localization.sharedTables.Count > 0,
                app.Localization.ReplacementStringLookup.initialized);
        }

        private static void Configure(AssetLibrary assets, LocalizationSystem.State.IReadonly localization,
            ResourceRegistrySystem.State.IReadonly resources, bool tablesReady, bool replacementsReady)
        {
            _assets = assets;
            _localization = localization;
            _resources = resources;
            _tablesReady = tablesReady;
            _replacementsReady = replacementsReady;
            ScreenLifecycle.Schedule(Prepare);
        }

        internal static IReadOnlyList<Item> Get(AssetLibrary assets)
        {
            // Normally already prepared during loading or hotload. Finish any queued preparation
            // synchronously if the player reaches the tab first: never publish partial catalogues.
            _assets = assets;
            Prepare();
            return _items ?? Array.Empty<Item>();
        }

        private static void Prepare()
        {
            if (!_tablesReady || !_replacementsReady || _assets == null || _localization == null || _resources == null) return;
            var resource = _resources.GetResource<AllReplacementStringsData>(AllReplacementStringsData.ResourceName);
            if (resource == null) return;
            string language = _localization.GetCurrentLanguage()?.Identifier.Code;
            if (_items != null && ReferenceEquals(_assets, _preparedAssets) && resource == _preparedResource
                && language == _preparedLanguage) return;
            GameText.Localization = _localization;
            var keys = resource.AllReplacementStrings.SelectMany(data => data.ReplacementStrings)
                .Select(replacement => replacement.ReplacementTextKey).Distinct();
            var items = ItemKeywords.Glossary(_assets, keys).Select(entry => new Item
                { Definition = entry, Name = GameText.Key(entry.NameKey) }).ToArray();
            _items = items;
            _preparedAssets = _assets;
            _preparedResource = resource;
            _preparedLanguage = language;
            Revision++;
            LogbookScreen.KeywordsPrepared();
        }

        internal static void Shutdown()
        {
            _assets = null; _preparedAssets = null; _localization = null; _resources = null;
            _preparedResource = null; _preparedLanguage = null; _items = null; _tablesReady = false; _replacementsReady = false;
            ItemKeywords.Clear();
        }

        [HarmonyPostfix, HarmonyPatch(typeof(LocalizationSystem), nameof(LocalizationSystem.Initialize))]
        private static void Initialized(LocalizationSystem.Components comps) => Guard(() =>
            Configure(comps.assetLibrary, comps.localization, comps.resourcesRo, comps.localization.sharedTables.Count > 0,
                comps.localization.ReplacementStringLookup.initialized));

        [HarmonyPostfix, HarmonyPatch(typeof(LocalizationSystem), "HandleEventResourceRegistered")]
        private static void ResourceReady(EventResourceRegistered ev) => Guard(() =>
        {
            if (ev.IsRegistering() && ev.GetResourceName() == AllReplacementStringsData.ResourceName)
            {
                _replacementsReady = true;
                ScreenLifecycle.Schedule(Prepare);
            }
        });

        [HarmonyPrefix, HarmonyPatch(typeof(LocalizationSystem.State), nameof(LocalizationSystem.State.OnSelectedLocaleChangedFromUnity))]
        private static void LanguageChanging() => _tablesReady = false;

        // The game emits this only after the localized tables have finished loading.
        [HarmonyPostfix, HarmonyPatch(typeof(EventOnCurrentLanguageChanged), nameof(EventOnCurrentLanguageChanged.Create))]
        private static void LanguageReady() => Guard(() =>
        {
            _tablesReady = true;
            _items = null;
            ItemKeywords.Clear();
            ScreenLifecycle.Schedule(Prepare);
        });

        [HarmonyPostfix, HarmonyPatch(typeof(LocalizationSystem), nameof(LocalizationSystem.Deinitialize))]
        private static void Deinitialized() => Shutdown();

        private static void Guard(Action action)
        {
            try { action(); }
            catch (Exception error) { Plugin.Log.LogError($"[keyword-catalog] {error}"); }
        }
    }
}
