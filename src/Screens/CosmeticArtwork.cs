using System;
using InkboundAccess.Localization;
using Data = ShinyShoe.Ares.SharedSOs;

namespace InkboundAccess.Screens
{
    // Keep static artwork separate from the action shown in an emote preview.
    internal static class CosmeticArtwork
    {
        internal static void Bind(Widget widget, Func<Data.CosmeticData> cosmetic,
            Func<string> kind, Func<Data.CosmeticBundleData> bundle = null, bool includeMotion = true)
        {
            widget.DescriptionOverride = () =>
            {
                var data = cosmetic?.Invoke();
                var set = bundle?.Invoke();
                return Tooltip(data, set, widget.Description.Get(), kind(), includeMotion);
            };
        }

        internal static string Tooltip(Data.CosmeticData data, Data.CosmeticBundleData set, string description, string kind,
            bool includeMotion = true)
        {
            string id = data?.Guid ?? set?.Guid;
            // None remains empty; it never borrows the equipped slot's description.
            if (string.IsNullOrEmpty(id)) return description;
            return Message.Join("\n", Message.Raw(description), Message.Raw(EmoteMotion.Tooltip(data, includeMotion)),
                Message.Raw(Describe(id, kind)),
                Message.Raw(string.IsNullOrEmpty(data?.AssetAddressNameplate) ? ""
                    : Loc.T("cosmetics.nameplate_art", new { text = Describe(id, "nameplate") }))).Resolve();
        }

        internal static string Describe(string id, string kind)
        {
            string key = "artwork.cosmetic." + id + "." + kind;
            return Loc.T(Loc.Has(key) ? key : "artwork.unavailable");
        }

    }
}
