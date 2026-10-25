using System.Globalization;
using InkboundAccess.Localization;
using UnityEngine;

namespace InkboundAccess.Screens
{
    /// <summary>Approximate, localizable names for the base color, independent of scene lighting.</summary>
    internal static class AppearanceColors
    {
        internal static string Describe(Color color)
        {
            // RGBToHSV is present in Unity's reference package but stripped from Inkbound's runtime.
            float value = Mathf.Max(color.r, Mathf.Max(color.g, color.b));
            float min = Mathf.Min(color.r, Mathf.Min(color.g, color.b));
            float delta = value - min;
            float saturation = value == 0 ? 0 : delta / value;
            float hue = delta == 0 ? 0 : value == color.r ? (color.g - color.b) / delta :
                value == color.g ? (color.b - color.r) / delta + 2 : (color.r - color.g) / delta + 4;
            hue /= 6;
            if (hue < 0) hue += 1;
            float lightness = (value + min) / 2;
            string name;
            if (value < .09f) name = "black";
            else if (saturation < .12f)
                name = lightness > .93f ? "white" : lightness > .68f ? "light_gray" : lightness < .3f ? "dark_gray" : "gray";
            else
            {
                float degrees = hue * 360;
                name = degrees < 15 || degrees >= 345 ? "red" : degrees < 45 ? "orange" : degrees < 70 ? "yellow" :
                    degrees < 160 ? "green" : degrees < 195 ? "cyan" : degrees < 255 ? "blue" : degrees < 290 ? "purple" : "magenta";
                if (degrees >= 290 && degrees < 320 && lightness < .4f) name = "purple";
                if (degrees >= 15 && degrees < 50 && (lightness < .53f || saturation < .55f)) name = "brown";
                if (degrees >= 25 && degrees < 60 && lightness > .65f && saturation < .4f) name = "beige";
                else if ((degrees < 15 || degrees >= 320) && lightness > .65f) name = "pink";
                string shade = lightness < .23f ? "dark" : lightness > .78f ? "pale" : saturation < .35f ? "muted" : lightness > .64f ? "light" : saturation > .75f && value > .85f ? "bright" : "plain";
                return Loc.T("appearance.color." + shade, new { color = Loc.T("appearance.color." + name) });
            }
            return Loc.T("appearance.color." + name);
        }

        internal static string Hex(Color color) =>
            Mathf.RoundToInt(Mathf.Clamp01(color.r) * 255).ToString("X2", CultureInfo.InvariantCulture) +
            Mathf.RoundToInt(Mathf.Clamp01(color.g) * 255).ToString("X2", CultureInfo.InvariantCulture) +
            Mathf.RoundToInt(Mathf.Clamp01(color.b) * 255).ToString("X2", CultureInfo.InvariantCulture);

        internal static bool TryHex(string text, out Color color)
        {
            text = (text ?? "").Trim();
            if (text.StartsWith("#")) text = text.Substring(1);
            color = Color.white;
            if (text.Length != 6 || !int.TryParse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int rgb)) return false;
            color = new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f);
            return true;
        }
    }
}
