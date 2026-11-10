using System;
using System.Reflection;
using InkboundAccess;
using InkboundAccess.Localization;

public static class AugmentArtworkChecks
{
    public static string Run(string pluginDir)
    {
        const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
        typeof(Plugin).GetField("PluginDir", flags).SetValue(null, pluginDir);
        var localization = typeof(LocalizationManager);
        localization.GetField("_root", flags).SetValue(null, System.IO.Path.Combine(pluginDir, "assets", "locale"));
        localization.GetMethod("LoadLanguage", flags).Invoke(null, new[] { (object)"en-US", localization.GetField("_fallbackTables", flags).GetValue(null) });
        Message.LocalizationResolver = LocalizationManager.Get;
        var describe = typeof(Plugin).Assembly.GetType("InkboundAccess.Screens.AugmentArtwork").GetMethod("Describe", flags);
        string Text(string address, string assigned = null) => (string)describe.Invoke(null, new object[] { address, assigned });
        const string baseSprite = "UI_Atlas_AbilityIcons_MM_256px_0";
        const string ascensionSprite = "UI_Atlas_AbilityIcons_MM_256px_3";
        const string address = "edfbc0c0b28d0624a8dd1f3f258f5d09[unused]";
        if (Text("", baseSprite) != Loc.T("artwork.binding.AA2ASNnV")) throw new Exception("Loaded augment art mismatch");
        if (Text(null, ascensionSprite) != Loc.T("artwork.binding.uKmlmPMT")) throw new Exception("Ascended augment used base art");
        if (Text(address, baseSprite) != Loc.T("artwork.unavailable")) throw new Exception("Stale assigned image overrode unknown pending art");
        if (Text(null, "missing") != Loc.T("artwork.unavailable")) throw new Exception("Unknown sprite fallback failed");
        var sprites = (System.Collections.Generic.Dictionary<string, object>)Json.Parse(System.IO.File.ReadAllText(
            System.IO.Path.Combine(pluginDir, "assets", "augment-artwork.json")));
        int checks = 4;
        foreach (var pair in sprites)
        {
            if (Text(pair.Key, "stale") != Loc.T((string)pair.Value)) throw new Exception("Pending sprite mismatch: " + pair.Key);
            string sprite = pair.Key.Substring(pair.Key.IndexOf('[') + 1).TrimEnd(']');
            if (Text("", sprite) != Loc.T((string)pair.Value)) throw new Exception("Assigned sprite mismatch: " + sprite);
            checks += 2;
        }
        return checks + " augment artwork lookup checks passed.";
    }
}
