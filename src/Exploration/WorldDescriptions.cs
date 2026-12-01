using System;
using System.Collections.Generic;
using FixedPointy;
using InkboundAccess.Localization;
using ShinyShoe.Ares;
using ShinyShoe.SharedDataLoader;
using Data = ShinyShoe.Ares.SharedSOs;

namespace InkboundAccess.Exploration
{
    // Authored descriptions of how world objects and rooms look, resolved from current game data
    // on each request. See docs/world-descriptions.md for the identities the map uses.
    internal static class WorldDescriptions
    {
        private static readonly Dictionary<string, string> Keys = new Dictionary<string, string>();

        internal static void Initialize() => WorldModel.LoadMap("world-descriptions.json", Keys);

        /// <summary>The look of a scanner object or room; null when there is no description.</summary>
        internal static string For(ScanItem item)
        {
            if (item == null || item.Id < 0 || item.HazardKey != null) return null;
            try
            {
                var world = NavigationCursor.World;
                var library = WorldModel.Application.AssetLibrary;
                var handle = new EntityHandle(item.Id);
                // A listed room is on the player's side of the hub.
                return item.IsZone ? Room(handle, NavigationCursor.PlayerPosition, world, library)
                    : Object(handle, world, library);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"[world description {item.Id}] {e}");
                return null;
            }
        }

        /// <summary>The look of the unlocked room or passage containing a position.</summary>
        internal static string At(FixVec2 position)
        {
            try
            {
                return WorldModel.Application.GetWorldClientRo().GetNavigationRo()
                    .TryGetNavMeshInstanceWithPointInBounds(position, out var room)
                    ? Room(room, position, NavigationCursor.World, WorldModel.Application.AssetLibrary) : null;
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"[world description zone] {e}");
                return null;
            }
        }

        private static string Room(EntityHandle handle, FixVec2 position, WorldState.IReadonly world, AssetLibrary library)
        {
            // Combat areas are zones too, but only chunks have room descriptions.
            if (!world.GetScriptableObjectDBRo().TryGetGuid(handle, out string id)
                || !library.TryGetData<Data.WorldGen.Chunk>(id, out var unused, false)
                || !world.GetWorldGenerationDBRo().GetChunkIsUnlocked(handle)) return null;
            // The narrative area shares the hub's chunk but is a separate place.
            bool narrative = NarrativeArea.ForPlayer(world, NavigationCursor.Player, library).IsInside(position);
            return Text("room:" + id + (narrative ? ":narrative" : ""));
        }

        private static string Object(EntityHandle handle, WorldState.IReadonly world, AssetLibrary library)
        {
            string id = null, model = null;
            switch (world.GetEntityDBRo().GetEntityType(handle, false))
            {
                case EntityType.Unit:
                    // Players wear cosmetics, and a revival orb stands in for its player.
                    if (!string.IsNullOrEmpty(world.GetUnitCombatDBRo().GetPlayerId(handle))
                        || world.GetRespawnOrbDBRo().GetHasEntity(handle)) return null;
                    var unit = WorldModel.GetData<Data.UnitData>(handle, world, library);
                    id = unit?.Guid;
                    model = unit?.AssetAddress;
                    break;
                case EntityType.Interactable:
                    if (!InteractableHelper.TryGetInteractableData(handle, world.GetInteractableDBRo(), library,
                        out var interactable)) return null;
                    id = interactable.Guid;
                    model = interactable.AssetAddress;
                    break;
                case EntityType.Loot:
                    // The model on the ground, not the worn model or the card icon.
                    id = world.GetLootDBRo().GetItemDataId(handle);
                    if (library.TryGetData<Data.IItemable>(id, out var item, false))
                        model = (item as ILootable)?.AssetAddressLoot;
                    break;
                case EntityType.Pickup:
                    if (world.GetPickupDBRo().TryGetPickupDataGuid(handle, out id)
                        && library.TryGetData<Data.PickupData>(id, out var pickup, false)) model = pickup.AssetAddress;
                    break;
                case EntityType.Totem:
                    if (world.GetTotemDBRo().TryGetTotemDataGuid(handle, out id)
                        && library.TryGetData<Data.TotemData>(id, out var totem, false)) model = totem.AssetAddress;
                    break;
            }
            return Text("data:" + id) ?? Text("model:" + model);
        }

        private static string Text(string identity)
            => Keys.TryGetValue(identity, out string key) && Loc.Has(key) ? Loc.T(key) : null;
    }
}
