using System.Linq;
using ShinyShoe.Ares;
using ShinyShoe.SharedDataLoader;
using Data = ShinyShoe.Ares.SharedSOs;

namespace InkboundAccess.Exploration
{
    internal static class RoomPassages
    {
        internal static EntityHandle FollowedRoom(WorldState.IReadonly world)
        {
            if (!NavigationCursor.InitializedForWorld || !NavigationCursor.FollowCursor)
                return EntityHandle.InvalidEntity;
            var navigation = WorldModel.Application.GetWorldClientRo().GetNavigationRo();
            return navigation.TryGetNavMeshInstanceWithPointInBounds(NavigationCursor.Position, out var room)
                && world.GetWorldGenerationDBRo().GetChunkIsUnlocked(room) ? room : EntityHandle.InvalidEntity;
        }

        internal static bool AvailableHere(EntityHandle handle, Data.InteractableData data, WorldState.IReadonly world,
            AssetLibrary library, EntityHandle player, EntityHandle cursorRoom)
        {
            bool choice = !string.IsNullOrEmpty(data.GameplayTagForChunkSelection) || data.VillainData != null;
            if (!choice && !data.IsSegmentPortal && data.StageToTransitionTo == null) return true;
            // A retained entrance mesh is not a travel target. Unlocked room/bridge zones
            // represent traversable connections after the native interaction has finished.
            if (!InteractableHelper.TryGetCanInteractInCurrentState(data, handle, player,
                world.GetInteractableDBRo(), out bool usable) || !usable) return false;
            var generation = world.GetWorldGenerationDBRo();
            if (WorldGenerationHelper.IsCurrentWorldHub(generation)) return true;
            var current = Containing(player, world, library);
            var source = Owner(handle, world);
            // Inspection expands visibility only. Eligibility always belongs to the player.
            return source.IsValid && (source == current || source == cursorRoom)
                && (!choice || (data.VillainData != null
                    ? generation.TryFindPendingVillain(data.VillainData.Guid, out var villain)
                    : generation.TryGetPendingChunkChoiceForInteractable(handle, out var pending)));
        }

        internal static int CurrentRoom(WorldState.IReadonly world, AssetLibrary library, EntityHandle player)
        {
            var room = Containing(player, world, library);
            return Number(room, world, library);
        }

        // Native PruneChunks uses these spawn ranges to associate non-loot entities with their chunks.
        internal static EntityHandle Owner(EntityHandle handle, WorldState.IReadonly world) => new EntityHandle(
            PassageDestination.Owner(handle.Handle, world.GetWorldGenerationDBRo().GetActiveStageChunks().Select(c => c.Handle)));

        // Use the same navigation query as the game's current-room audio tracking. Authored chunk
        // AABBs can overlap and ChunkContainingPosition then chooses the last matching room.
        internal static EntityHandle Containing(EntityHandle handle, WorldState.IReadonly world, AssetLibrary library) =>
            WorldModel.Application.GetWorldClientRo().GetNavigationRo()
                .TryGetNavMeshInstanceWithPointInBounds(world.GetWorldBoardDBRo().GetEntityPosition(handle), out var room)
                ? room : EntityHandle.InvalidEntity;

        internal static int Number(EntityHandle handle, WorldState.IReadonly world, AssetLibrary library)
        {
            var generation = world.GetWorldGenerationDBRo();
            if (!handle.IsValid || !generation.GetChunkIsUnlocked(handle)
                || !world.GetWorldBoardDBRo().GetHasEntity(handle)
                || !world.GetScriptableObjectDBRo().TryGetGuid(handle, out string id)
                || !library.TryGetData<Data.WorldGen.Chunk>(id, out var chunk, false)
                || chunk.chunkType != Data.WorldGen.ChunkType.Standard) return 0;
            return PassageDestination.RoomNumber(generation.GetChunkLayerAbsolute(handle));
        }
    }
}
