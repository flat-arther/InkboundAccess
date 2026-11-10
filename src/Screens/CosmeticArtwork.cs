using System;
using InkboundAccess.Localization;
using InkboundAccess.UI;
using Data = ShinyShoe.Ares.SharedSOs;

namespace InkboundAccess.Screens
{
    // Static catalogue artwork only. Native wearable previews and emote playback are separate.
    internal static class CosmeticArtwork
    {
        internal static void Bind(Widget widget, Func<Data.CosmeticData> cosmetic,
            Func<string> kind, Func<Data.CosmeticBundleData> bundle = null)
        {
            widget.DescriptionOverride = () =>
            {
                var data = cosmetic?.Invoke();
                var set = bundle?.Invoke();
                string id = data?.Guid ?? set?.Guid;
                // None remains empty; it never borrows the equipped slot's description.
                if (string.IsNullOrEmpty(id)) return widget.Description.Get();
                return Message.Join("\n", Message.Raw(widget.Description.Get()),
                    Message.Raw(Describe(id, kind())),
                    Message.Raw(string.IsNullOrEmpty(data?.AssetAddressNameplate) ? ""
                        : Loc.T("cosmetics.nameplate_art", new { text = Describe(id, "nameplate") }))).Resolve();
            };
        }

        internal static string Describe(string id, string kind)
        {
            string key = "artwork.cosmetic." + id + "." + kind;
            return Loc.T(Loc.Has(key) ? key : "artwork.unavailable");
        }

    }
}
