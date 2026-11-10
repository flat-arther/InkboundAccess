using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using BepInEx.Logging;
using InkboundAccess;
using InkboundAccess.Localization;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe.SharedDataLoader.UnityEngine;
using Data = ShinyShoe.Ares.SharedSOs;

// Exercise installed tooltip rendering without Unity, a speech backend or desktop input.
public static class CosmeticArtworkChecks
{
    const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;
    const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;
    static int checks;
    static void Check(bool value, string message) { if (!value) throw new Exception(message); checks++; }
    static T Asset<T>(string id) where T : Data.BaseData
    {
        var data = (T)FormatterServices.GetUninitializedObject(typeof(T));
        typeof(Data.BaseData).GetField("id", Instance).SetValue(data, id);
        return data;
    }
    public static string Run(string pluginDir)
    {
        typeof(Plugin).GetField("Log", Static).SetValue(null, new ManualLogSource("CosmeticArtworkChecks"));
        var loc = typeof(LocalizationManager);
        loc.GetField("_root", Static).SetValue(null, System.IO.Path.Combine(pluginDir, "assets", "locale"));
        loc.GetMethod("LoadLanguage", Static).Invoke(null, new[] { (object)"en-US", loc.GetField("_fallbackTables", Static).GetValue(null) });
        Message.LocalizationResolver = LocalizationManager.Get;
        var type = typeof(Plugin).Assembly.GetType("InkboundAccess.Screens.CosmeticArtwork", true);
        string Describe(string id, string kind) => (string)type.GetMethod("Describe", Static).Invoke(null, new object[] { id, kind });
        void Bind(Widget widget, Func<Data.CosmeticData> resolve, string kind, Func<Data.CosmeticBundleData> bundle = null) =>
            type.GetMethod("Bind", Static).Invoke(null, new object[] { widget, resolve, (Func<string>)(() => kind), bundle });
        Check(Describe("EmxJPvFq", "normal").StartsWith("Two pale blue bubbles"), "Bubble Kwill must use corrected two-bubble image");
        Check(Describe("bIb14ToF", "store") == Loc.T("artwork.cosmetic.bIb14ToF.store"), "Bundle catalogue mapping");
        Check(Describe("missing", "normal") == Loc.T("artwork.unavailable"), "Unknown item fallback");
        Check(Describe("EmxJPvFq", "nameplate") == Loc.T("artwork.unavailable"), "Missing variant must not use another crop");
        var manager = new UIManager();
        manager.Speech.Label = manager.Speech.Role = manager.Speech.State = manager.Speech.Value = manager.Speech.Description = manager.Speech.Position = false;
        var root = new Panel("cosmetic-art-test");
        var dropdown = root.Add(new Dropdown("slot", new[] {
            new DropdownOption { Id="none", Label="None" }, new DropdownOption { Id="bubble", Label="Bubble" } }));
        Data.CosmeticData current = Asset<Data.CosmeticData>("EmxJPvFq");
        Bind(dropdown, () => current, "large");
        Check(type.GetMethod("Collect", Static) == null, "Cosmetics must not register custom review sources");
        manager.Add(root, announce:false, focusTarget:dropdown);
        var focus = manager.FocusedWidget;
        Check(dropdown.GetDescription() == Describe("EmxJPvFq", "large"), "Equipped artwork missing from tooltip");
        Check(manager.FocusedWidget == focus, "Tooltip rendering moved focus");
        var none = dropdown.List.Children[0];
        Bind(none, () => null, "normal");
        dropdown.Open(); manager.BeginTick(); manager.EndTick();
        Check(none.GetDescription() == "", "None inherited equipped slot artwork");
        var option = dropdown.List.Children[1];
        Bind(option, () => current, "normal");
        Check(option.GetDescription() == Describe("EmxJPvFq", "normal"), "Option tooltip used wrong crop");
        option.Description = "Assigned elsewhere";
        Check(option.GetDescription() == "Assigned elsewhere\n" + Describe("EmxJPvFq", "normal"), "Assignment text was lost or joined without a newline");
        current = Asset<Data.CosmeticData>("y0AJev6N");
        var banner = new AssetReferenceSprite();
        typeof(AssetReference).GetField("m_AssetGUID", Instance).SetValue(banner, "banner-guid");
        typeof(Data.CosmeticData).GetField("assetAddressNameplate", Instance).SetValue(current, banner);
        string tooltip = option.GetDescription();
        Check(tooltip.Contains(Describe("y0AJev6N", "normal")), "Live tooltip did not follow changed assignment");
        Check(tooltip.Contains("\n" + Loc.T("cosmetics.nameplate_art", new { text = Describe("y0AJev6N", "nameplate") })), "Wide banner missing from tooltip");
        var bundleRow = root.Add(new Button("bundle"));
        Bind(bundleRow, null, "store", () => Asset<Data.CosmeticBundleData>("bIb14ToF"));
        bundleRow.Description = "Native bundle description";
        Check(bundleRow.GetDescription() == "Native bundle description\n" + Describe("bIb14ToF", "store"), "Bundle tooltip lost native text or artwork");
        current = null;
        Check(option.GetDescription() == "Assigned elsewhere", "Departed assignment retained artwork");
        option.Description = "";
        Check(option.GetDescription() == "", "Departed assignment retained tooltip");
        manager.Clear();
        root.Destroy(); manager.Destroy();
        return checks + " cosmetic artwork checks passed";
    }
}
