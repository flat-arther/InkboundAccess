using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.Serialization;
using InkboundAccess;
using InkboundAccess.Localization;
using Data = ShinyShoe.Ares.SharedSOs;
using ShinyShoe.SharedDataLoader.UnityEngine;

public static class ConsumableArtworkChecks
{
    public static string Run(string pluginDir)
    {
        const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
        var localization = typeof(LocalizationManager);
        localization.GetField("_root", flags).SetValue(null, Path.Combine(pluginDir, "assets", "locale"));
        localization.GetMethod("LoadLanguage", flags).Invoke(null, new[] { (object)"en-US", localization.GetField("_fallbackTables", flags).GetValue(null) });
        Message.LocalizationResolver = LocalizationManager.Get;
        var art = typeof(Plugin).Assembly.GetType("InkboundAccess.Buffers.ItemBufferSources").GetMethod("Art", flags);
        var locale = (Dictionary<string, object>)Json.Parse(File.ReadAllText(Path.Combine(pluginDir, "assets", "locale", "en-US", "artwork.json")));
        int checks = 0;
        foreach (var pair in locale)
        {
            if (!pair.Key.StartsWith("artwork.consumable.", StringComparison.Ordinal)) continue;
            var actual = (string)art.Invoke(null, new object[] { "consumable", pair.Key.Substring("artwork.consumable.".Length), false });
            if (actual != Loc.T("items.art", new { text = (string)pair.Value })) throw new Exception("Consumable readout mismatch: " + pair.Key);
            checks++;
        }
        if (checks != 21) throw new Exception("Unexpected described consumable count: " + checks);
        foreach (string id in new[] { "missing", "00KfyWM6", "byLnfWRQ" })
        {
            var actual = (string)art.Invoke(null, new object[] { "consumable", id, false });
            if (actual != Loc.T("items.art", new { text = Loc.T("artwork.unavailable") })) throw new Exception("Missing consumable art was invented: " + id);
            checks++;
        }
        // An empty large reference is different from a null large reference.
        var equipment = (Data.EquipmentData)FormatterServices.GetUninitializedObject(typeof(Data.EquipmentData));
        var icon = new AssetReferenceSprite();
        const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
        typeof(AssetReference).GetField("m_AssetGUID", instance).SetValue(icon, "normal-guid");
        typeof(Data.EquipmentData).GetField("assetAddressIcon", instance).SetValue(equipment, icon);
        if (equipment.AssetAddressIconLarge != "normal-guid") throw new Exception("Null large reference did not use native fallback");
        checks++;
        typeof(Data.EquipmentData).GetField("assetAddressIconLarge", instance).SetValue(equipment, new AssetReferenceSprite());
        if (equipment.AssetAddressIconLarge != "") throw new Exception("Empty large reference incorrectly borrowed normal art");
        checks++;
        return checks + " consumable artwork readout checks passed.";
    }
}
