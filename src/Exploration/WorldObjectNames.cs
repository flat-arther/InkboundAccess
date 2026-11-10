using System.Collections.Generic;
using InkboundAccess.Screens;
using ShinyShoe.Ares;
using ShinyShoe.SharedDataLoader;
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

        internal static Dictionary<int, string> SeaBreachChoices(WorldState.IReadonly world,
            EntityHandle local, WorldEngine.IReadonly engine, AssetLibrary library)
        {
            var names = new Dictionary<int, string>();
            var interactables = world.GetInteractableDBRo();
            foreach (var owner in interactables.GetInteractables())
            {
                if (!InteractableHelper.TryGetInteractableData(owner, interactables, library, out var data)
                    || !data.TryGetSeaBreachEventData(out _)) continue;
                // Native matching resolves duplicate instances by chunk and choice order.
                // Never match a choice by position, asset name or a cached entity handle.
                foreach (var state in SeaBreachHelper.GetSeaBreachEventChoiceStates(local, owner, engine, world, library))
                {
                    string name = GameText.Key(state.EventChoice.ChoiceNameKey);
                    if (!string.IsNullOrWhiteSpace(name)) names[state.EventChoiceInteractableHandle.Handle] = name;
                }
            }
            return names;
        }
    }
}
