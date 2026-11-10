using System;
using System.Collections.Generic;
using System.IO;
using InkboundAccess.Localization;

namespace InkboundAccess.Screens
{
    /// <summary>Augments reuse binding art. Resolve the displayed asset, not the augment name.</summary>
    internal static class AugmentArtwork
    {
        private static Dictionary<string, object> _sprites;

        internal static string Describe(string address, string assignedSprite = null)
        {
            try
            {
                if (_sprites == null)
                    _sprites = (Dictionary<string, object>)Json.Parse(File.ReadAllText(
                        Path.Combine(Plugin.PluginDir, "assets", "augment-artwork.json")));
                string key = null;
                if (!string.IsNullOrEmpty(address))
                {
                    if (_sprites.TryGetValue(address, out var value)) key = value as string;
                }
                else if (!string.IsNullOrEmpty(assignedSprite))
                    foreach (var pair in _sprites)
                        if (pair.Key.EndsWith("[" + assignedSprite + "]", StringComparison.Ordinal))
                        { key = pair.Value as string; break; }
                return Loc.T(key != null && Loc.Has(key) ? key : "artwork.unavailable");
            }
            catch (Exception error)
            {
                Plugin.Log.LogError($"[Augment artwork] {error}");
                _sprites = new Dictionary<string, object>();
                return Loc.T("artwork.unavailable");
            }
        }
    }
}
