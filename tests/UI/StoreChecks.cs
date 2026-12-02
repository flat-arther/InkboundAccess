using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using InkboundAccess;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using ShinyShoe.Ares;
using Data = ShinyShoe.Ares.SharedSOs;

// Installed catalogue rules and disabled-bundle widget inspection. No native visuals or purchases.
public static class StoreChecks
{
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly Type Catalog = typeof(UIManager).Assembly.GetType("InkboundAccess.Screens.StoreCatalog", true);
    private static readonly Type Screen = typeof(UIManager).Assembly.GetType("InkboundAccess.Screens.StoreScreen", true);
    private static int checks;
    private static object Call(string name, params object[] args) => Catalog.GetMethod(name, Static).Invoke(null, args);
    private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); checks++; }
    private static void Press(UIManager manager, UnityEngine.InputSystem.Key key)
    {
        var input = new InputEvent();
        typeof(InputEvent).GetProperty("Key").GetSetMethod(true).Invoke(input, new object[] { key });
        typeof(InputEvent).GetProperty("Phase").GetSetMethod(true).Invoke(input, new object[] { InkboundAccess.Input.InputPhase.Press });
        manager.Dispatch(input);
    }
    private static T Blank<T>() => (T)FormatterServices.GetUninitializedObject(typeof(T));
    private static void Set(object obj, string field, object value) => obj.GetType().GetField(field, Instance).SetValue(obj, value);
    private static void Id(Data.BaseData obj, string id) => typeof(Data.BaseData).GetField("id", Instance).SetValue(obj, id);
    private static Data.CosmeticData Cosmetic(string id, CosmeticSlotType type, int cost, params CharacterClassType[] aspects)
    {
        var data = Blank<Data.CosmeticData>(); Id(data, id); Set(data, "slot", type); Set(data, "characterClassFilter", aspects.ToList());
        var price = Blank<Data.CosmeticCostData>(); Set(price, "premiumCurrencyCost", cost); Set(data, "costData", price); return data;
    }
    public static string Run()
    {
        string localePath = Path.Combine(Path.GetDirectoryName(typeof(UIManager).Assembly.Location), "assets", "locale", "en-US", "ui.json");
        var locale = (Dictionary<string, object>)Json.Parse(File.ReadAllText(localePath));
        var previousResolver = Message.LocalizationResolver;
        Message.LocalizationResolver = (table, key) => locale.TryGetValue(key, out var value) ? (string)value : key;
        var manager = new UIManager();
        manager.Speech.Label = manager.Speech.Role = manager.Speech.State = manager.Speech.Value = manager.Speech.Description = manager.Speech.Position = false;
        try
        {
            string Label(int cost, bool owned, bool loaded, int balance, bool offline) => (string)Call("Label", "Wave", "Emote", cost, "Vault Dust", owned, loaded, balance, offline, "Owned", "Free");
            Check(Label(200, false, true, 200, false) == "Wave, Emote, 200 Vault Dust", "Affordable label");
            Check(Label(200, false, true, 199, false) == "Wave, Emote, 200 Vault Dust, Cannot afford", "Unaffordable label");
            Check(Label(200, true, true, 0, false) == "Wave, Emote, Owned", "Owned label must omit price/affordability");
            Check(Label(0, false, true, 0, false) == "Wave, Emote, Free", "Free label");
            Check(Label(200, false, false, 0, false).EndsWith(", Balance unavailable"), "Unknown balance must not claim unaffordability");
            Check(Label(200, false, true, 200, true).EndsWith(", Unavailable offline"), "Offline label");
            Check((string)Call("Label", "Set", "Bundle", 400, "Vault Dust", false, true, 300, false, "Owned", "Free") == "Set, Bundle, 400 Vault Dust, Cannot afford", "Bundle label");
            Check((string)Call("Label", "Set", "Bundle", 0, "Vault Dust", true, true, 0, false, "Native owned caption", "Native free caption")
                == "Set, Bundle, Native owned caption", "Catalogue preserves supplied native owned wording");
            Check((string)Call("Label", "Set", "Bundle", 0, "Vault Dust", false, true, 0, false, "Native owned caption", "Native free caption")
                == "Set, Bundle, Native free caption", "Catalogue preserves supplied native free wording");
            Check(Loc.T("store.tree_balance", new { amount = "200", currency = "Vault Dust" }) == "Cosmetics, 200 Vault Dust", "Tree balance label");
            Check(Loc.T("store.content_label", new { name = "Wave", type = "Emote" }) == "Wave, Emote", "Bundle contents omit price");
            foreach (bool owned in new[] { false, true }) foreach (bool loaded in new[] { false, true })
                foreach (bool offline in new[] { false, true }) foreach (int balance in new[] { 199, 200, 201 })
                    Check((bool)Call("Purchasable", 200, owned, loaded, balance, offline) == (!owned && loaded && !offline && balance >= 200), "Affordability/ownership/readiness combination");
            Check(!(bool)Call("Purchasable", -1, false, true, 200, false), "Negative prices are unavailable");
            var emote = Cosmetic("wave", CosmeticSlotType.EmoteVictory, 200, CharacterClassType.C01);
            var nameplate = Cosmetic("nameplate", CosmeticSlotType.Nameplate, 150);
            var headwear = Cosmetic("headwear", CosmeticSlotType.Helmet, 100, CharacterClassType.C02);
            var bundle = Blank<Data.CosmeticBundleData>(); Id(bundle, "bundle");
            Set(bundle, "cosmetics", new List<Data.CosmeticData> { emote, nameplate, headwear });
            Set(bundle, "characterClassFilter", new List<CharacterClassType> { CharacterClassType.C01 });
            var bundlePrice = Blank<Data.CosmeticCostData>(); Set(bundlePrice, "premiumCurrencyCost", 400); Set(bundle, "costData", bundlePrice);
            var set = Blank<Data.CosmeticSetData>(); Id(set, "set");
            Set(set, "cosmeticDatas", new List<Data.CosmeticData> { emote, nameplate, headwear });
            Set(set, "cosmeticBundleDatas", new List<Data.CosmeticBundleData> { bundle });
            var entries = ((IEnumerable<StoreItemEntry>)Call("Entries", set)).ToArray();
            Check(entries.Select(e => (string)Call("Key", e)).SequenceEqual(new[] { "wave", "nameplate", "headwear", "bundle" }), "Native catalogue ordering/identity");
            Check(entries.Select(e => e.currentCost).SequenceEqual(new[] { 200, 150, 100, 400 }), "Native source prices");
            Check((CosmeticSlotType)Call("Type", entries[0]) == CosmeticSlotType.Emote1, "Special emotes share the Emote filter");
            var types = new HashSet<CosmeticSlotType> { CosmeticSlotType.Emote1 };
            var aspects = new HashSet<CharacterClassType> { CharacterClassType.C01 };
            bool Matches(StoreItemEntry entry) => (bool)Call("Matches", entry, types, aspects);
            Check(Matches(entries[0]) && !Matches(entries[1]) && !Matches(entries[3]), "Type filtering");
            types.Add(CosmeticSlotType.Nameplate); types.Add(CosmeticSlotType.Helmet); types.Add(CosmeticSlotType.None);
            Check(Matches(entries[1]), "Universal cosmetics match selected aspects");
            Check(!Matches(entries[2]) && Matches(entries[3]), "Aspect/type intersection and bundles");
            aspects.Add(CharacterClassType.C02);
            Check(entries.All(Matches), "All aspects and types show the full catalogue");
            aspects.Remove(CharacterClassType.C01);
            Check(!Matches(entries[0]) && !Matches(entries[3]) && Matches(entries[2]), "Clearing one aspect hides its exclusive cosmetics and bundles");
            var shared = Cosmetic("shared", CosmeticSlotType.Helmet, 100, CharacterClassType.C01, CharacterClassType.C02);
            Check(Matches(new StoreItemEntry { cosmeticData = shared }), "Cosmetics shared with a selected aspect stay visible");
            aspects.Clear();
            Check(entries.Where(Matches).SequenceEqual(new[] { entries[1] }), "No selected aspects shows only universal entries");
            aspects.Add(CharacterClassType.C01);
            types.Remove(CosmeticSlotType.None);
            Check(!Matches(entries[3]), "Bundle filter is independent");
            types.Clear();
            Check(!entries.Any(Matches), "No selected types means no items");
            Check(bundle.Cosmetics.Count == 3, "Filtering does not trim bundle contents");
            Check((bool)Call("PriceMatches", entries[0], 200), "Unchanged quote");
            Set(emote.CostData, "premiumCurrencyCost", 250);
            Check(!(bool)Call("PriceMatches", entries[0], 200), "Source price changes invalidate a pending quote");
            entries[0].currentCost = 250;
            Check(!(bool)Call("PriceMatches", entries[0], 200) && (bool)Call("PriceMatches", entries[0], 250), "Changed catalogue price needs a fresh quote");

            // Exercise the actual store row with the shared tree keys; no native UI is constructed.
            var targetType = Screen.GetNestedType("Target", BindingFlags.NonPublic);
            var target = Activator.CreateInstance(targetType, true);
            targetType.GetField("Id", Instance).SetValue(target, "fixture:bundle");
            targetType.GetField("Entry", Instance).SetValue(target, entries[3]);
            var targets = (IDictionary)Screen.GetField("Targets", Static).GetValue(null);
            targets.Add("fixture:bundle", target);
            var row = (TreeItem)Screen.GetMethod("ItemRow", Static).Invoke(null, new[] { target });
            row.Add(new TreeItem("fixture:content") { Label = "Read-only contents" });
            var root = new Panel("fixture:store"); var tree = root.Add(new Tree("fixture:tree")); tree.Add(row);
            manager.Add(root, announce: false, focusTarget: row);
            Check(!row.IsEnabled() && !row.Activate(), "Unavailable bundle cannot activate purchase");
            Press(manager, UnityEngine.InputSystem.Key.RightArrow);
            Check(row.Expanded && !row.IsEnabled(), "Disabled bundle remains expandable");
            manager.SetFocus(row.Children[0], announce: false);
            Check(manager.FocusedWidget == row.Children[0], "Disabled bundle contents remain focusable");
            Press(manager, UnityEngine.InputSystem.Key.LeftArrow);
            Check(manager.FocusedWidget == row && row.Expanded, "Left returns from disabled bundle contents to the bundle");
            Press(manager, UnityEngine.InputSystem.Key.LeftArrow);
            Check(!row.Expanded, "Disabled bundle can collapse");
            var popup = new Panel("fixture:popup") { Layer = 100 }; var cancel = popup.Add(new Button("fixture:cancel"));
            manager.Add(popup, announce: false);
            var capture = manager.CaptureFocus(tree); row.Label = "Updated"; row.Refresh();
            manager.RestoreFocus(tree, capture, announce: false);
            Check(manager.FocusedWidget == cancel, "Background state update does not steal popup focus");
            Screen.GetField("_closing", Static).SetValue(null, true);
            // Closing must stop preview work even before native visuals are destroyed/cleared.
            // No visuals exist in this fixture: any accidental access would fail here.
            Screen.GetMethod("UpdatePreview", Static).Invoke(null, null);
            Check(Screen.GetField("_previewId", Static).GetValue(null) == null,
                "Closing store restarted a preview");
        }
        finally { manager.Destroy(); Screen.GetMethod("Shutdown", Static).Invoke(null, null); Message.LocalizationResolver = previousResolver; }
        return "PASS: " + checks + " installed store label, price, filter, quote and disabled-bundle checks; no native previews or purchases.";
    }
}
