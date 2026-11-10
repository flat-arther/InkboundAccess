using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using InkboundAccess.Diagnostics;
using InkboundAccess.Localization;
using InkboundAccess.Screens;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using ShinyShoe.Ares;
using ShinyShoe.Ares.WorldHandle;
using Data = ShinyShoe.Ares.SharedSOs;

// Open/ready logbook required. Compares every catalogue tooltip with native helper sources.
// Changes browsing state only; never activates items, claims rewards or advances the run.
public static class InkboundQuery
{
    private static int checks;
    private static void Check(bool value, string message) { if (!value) throw new Exception(message); checks++; }
    public static object Run()
    {
        var manager = UIManager.Instance;
        var flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        var staticFlags = BindingFlags.NonPublic | BindingFlags.Static;
        var adapter = typeof(UIManager).Assembly.GetType("InkboundAccess.Screens.LogbookScreen");
        var read = adapter.GetField("_context", staticFlags).GetValue(null);
        var player = (EntityHandle)read.GetType().GetField("Player", flags).GetValue(read);
        var world = (WorldState.IReadonly)read.GetType().GetField("World", flags).GetValue(read);
        var assets = (ShinyShoe.SharedDataLoader.AssetLibrary)read.GetType().GetField("Assets", flags).GetValue(read);
        var visual = UnityEngine.Object.FindObjectOfType<LogbookScreenVisual>();
        var area = (CollectionInnerAreaUI)typeof(LogbookScreenVisual).GetField("collectionInnerAreaUI", flags).GetValue(visual);
        var dropdown = (ArtemisDropdown)typeof(CollectionInnerAreaUI).GetField("modeFilterDropdown", flags).GetValue(area);
        int original = dropdown.CurrentOptionIndex;
        int bindings = 0, augments = 0, stats = 0, keywords = 0, gated = 0;
        var examples = new Dictionary<string, object>();
        void Refresh() => adapter.GetMethod("Tick", staticFlags).Invoke(null, null);
        try
        {
            manager.SetFocus(manager.Get("logbook:tabs:tab:logbook:Collection"));
            using (UnitEntityLocalizationContext.GetFromPool(player, player, DamagePreviewType.HelperData, assets, world, out var context))
            {
                string Paragraph(string name, string description) => Loc.T("format.keyword", new {
                    name = GameText.Format(name, context), description = GameText.Format(description, context) });
                void Helpers(string text, IEnumerable<Data.HelperData> helpers, IEnumerable<Data.StatData> statData)
                {
                    foreach (var stat in statData.Where(s => s != null).GroupBy(s => s.Guid).Select(g => g.First()))
                    {
                        string expected = Paragraph(stat.NameKey, stat.DescriptionKey);
                        if (string.IsNullOrWhiteSpace(expected)) continue;
                        Check(text.Contains(expected), "Native stat explanation missing: " + stat.Guid); stats++;
                    }
                    foreach (var helper in helpers.Where(h => h != null).GroupBy(h => h.Guid).Select(g => g.First()))
                    {
                        string expected = Paragraph(helper.NameKey, helper.DescriptionKey);
                        if (string.IsNullOrWhiteSpace(expected)) continue;
                        Check(text.Contains(expected), "Native keyword explanation missing: " + helper.Guid); keywords++;
                        Check(GameText.WithKeywords("", new[] { helper, null, helper }, context) == expected,
                            "Shared aspect/collection formatter duplicates native helpers");
                    }
                }
                void Example(string type, Widget row)
                {
                    if (examples.ContainsKey(type)) return;
                    string text = row.GetDescription();
                    examples.Add(type, DevContext.Object("name", row.GetLabel(), "tooltip", text.Length > 1200 ? text.Substring(0, 1200) : text));
                }
                void Binding(TreeItem row, PlayerCollectionsWrapper.AbilityWrapper entry, bool descend)
                {
                    string text = row.GetDescription();
                    var data = entry.abilityData;
                    var tag = data.GetActionTags().FirstOrDefault(t => t != null && !string.IsNullOrWhiteSpace(t.AssetAddressIcon));
                    string type = tag == null ? "" : GameText.Key(tag.NameKey);
                    if (!string.IsNullOrWhiteSpace(type))
                        Check(text.Contains(Loc.T("format.binding_type", new { type })), "Native binding-type label missing: " + data.Guid);
                    var helpers = new List<Data.HelperData>();
                    StatusEffectHelper.PopulateAdditionalHelperDatasFromAbilityData(data, player, world.GetStatusEffectDBRo(), helpers);
                    Helpers(text, helpers, Array.Empty<Data.StatData>());
                    foreach (var candidate in data.GetHelperDatas())
                        if (candidate.TryGetRequiredToUnlockStatusEffectData(out var required)
                            && !world.GetStatusEffectDBRo().TryFindStatusEffectInstanceHandle(player, required.Guid, out _))
                        {
                            var helper = candidate.GetHelperData();
                            if (helper == null || helpers.Any(h => h?.Guid == helper.Guid)) continue;
                            string expected = Paragraph(helper.NameKey, helper.DescriptionKey);
                            if (expected.Length > 0) Check(!text.Contains(expected), "Native conditional helper was exposed: " + helper.Guid);
                            gated++;
                        }
                    bindings++;
                    if (helpers.Count > 0) Example("binding", row);
                    if (!descend) return;
                    row.Expand(silent: true, skipAnnouncement: true);
                    foreach (var ascension in entry.ascenionAbilityWrappers)
                        Binding((TreeItem)row.Children.Single(c => c.Id.EndsWith(":" + ascension.abilityData.Guid)), ascension, true);
                }
                foreach (int mode in new[] { 1, 2, 0, 3 })
                {
                    dropdown.SetCurrentOption(mode); area.CheckFilterChanged(true); Refresh();
                    var tree = manager.Get("logbook:collection:tree");
                    var native = (PlayerCollectionsWrapper)typeof(CollectionInnerAreaUI).GetField("currentPlayerCollectionsWrapper", flags).GetValue(area);
                    for (int i = 0; i < tree.Children.Count; i++)
                    {
                        var row = (TreeItem)tree.Children[i];
                        if (mode == 1 || mode == 2)
                        {
                            var data = mode == 1 ? native.vestigeWrappers[i].equipmentData : native.consumableWrappers[i].consumableData;
                            Helpers(row.GetDescription(), data.AdditionalHelperDatas,
                                data.GetEquipmentAttributeStatEntries().Where(s => s.IsPrimaryAttribute).Select(s => s.StatData));
                            if (data.AdditionalHelperDatas.Count > 0 || data.GetEquipmentAttributeStatEntries().Any(s => s.IsPrimaryAttribute)) Example("equipment", row);
                        }
                        else
                        {
                            var entry = native.abilityWrappers[i]; Binding(row, entry, mode == 0);
                            if (mode != 3) continue;
                            row.Expand(silent: true, skipAnnouncement: true);
                            foreach (var augment in entry.augmentWrappers)
                            {
                                var child = row.Children.Single(c => c.Id.EndsWith(":augment:" + augment.abilityUpgradeData.Guid));
                                var helpers = augment.abilityUpgradeData.StatusEffect.GetAdditionalHelperDatas();
                                Helpers(child.GetDescription(), helpers, Array.Empty<Data.StatData>());
                                if (helpers.Count > 0) Example("augment", child);
                                augments++;
                            }
                        }
                    }
                }
            }
            return DevContext.Object("checks", checks, "bindingsIncludingAscensions", bindings, "augments", augments,
                "statExplanations", stats, "keywordExplanations", keywords, "conditionalHelpersHidden", gated, "examples", examples);
        }
        finally { dropdown.SetCurrentOption(original); area.CheckFilterChanged(true); Refresh(); }
    }
}
