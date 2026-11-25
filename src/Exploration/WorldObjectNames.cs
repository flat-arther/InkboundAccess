using InkboundAccess.Screens;
using Data = ShinyShoe.Ares.SharedSOs;

namespace InkboundAccess.Exploration
{
    internal static class WorldObjectNames
    {
        internal static string Totem(Data.TotemData data)
        {
            string name = GameText.Key(data?.NameKey);
            // This totem's NameKey is old, unlocalized development text. The default
            // weapon cosmetic supplies the native player-facing name in every locale.
            if (string.IsNullOrWhiteSpace(name) && data?.Guid == "TjY8goFd")
                name = GameText.Key("CosmeticData_cosmeticName-I6bEeSa6-7605292fc57c16c46ae485cdf7f65193");
            return name;
        }
    }
}
