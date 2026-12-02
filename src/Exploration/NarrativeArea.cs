using System.Collections.Generic;
using FixedPointy;
using ShinyShoe.Ares;
using ShinyShoe.SharedDataLoader;

namespace InkboundAccess.Exploration
{
    // The narrative area is a distant, disconnected part of the hub chunk. The game teleports
    // players between its tagged entrance marker and the hub's exit marker. The nearer marker
    // tells which side a position is on. Do not use the native narrative mode here: it survives
    // leaving the world, so a stale value could hide the whole hub.
    internal readonly struct NarrativeArea
    {
        private readonly bool _active, _playerInside;
        private readonly FixVec2 _inside, _hub;

        private NarrativeArea(FixVec2 inside, FixVec2 hub, FixVec2 player)
        {
            _active = true;
            _inside = inside;
            _hub = hub;
            _playerInside = Inside(player, inside, hub);
        }

        internal static NarrativeArea ForPlayer(WorldState.IReadonly world, EntityHandle player, AssetLibrary library)
        {
            if (!WorldGenerationHelper.IsCurrentWorldHub(world.GetWorldGenerationDBRo())
                || !TryFind(DecorationTag.NarrativeStageEntranceLocation, world, library, out var inside)
                || !TryFind(DecorationTag.NarrativeStageExitLocation, world, library, out var hub)) return default;
            return new NarrativeArea(inside, hub, world.GetWorldBoardDBRo().GetEntityPosition(player));
        }

        // Whether a position is on the player's side. Always true outside the hub.
        internal bool Allows(FixVec2 position) => !_active || Inside(position, _inside, _hub) == _playerInside;

        // Whether a position is in the narrative area. Always false outside the hub.
        internal bool IsInside(FixVec2 position) => _active && Inside(position, _inside, _hub);

        private static bool Inside(FixVec2 position, FixVec2 inside, FixVec2 hub)
            => (position - inside).GetMagnitude() < (position - hub).GetMagnitude();

        private static bool TryFind(DecorationTag tag, WorldState.IReadonly world, AssetLibrary library, out FixVec2 position)
        {
            var found = new List<EntityHandle>();
            DecorationHelper.FindDecorationsWithTag(tag, world.GetDecorationDBRo(), world.GetScriptableObjectDBRo(), library, found);
            // The native teleports also use the first match.
            bool valid = found.Count > 0 && world.GetWorldBoardDBRo().GetHasEntity(found[0]);
            position = valid ? world.GetWorldBoardDBRo().GetEntityPosition(found[0]) : FixVec2.Zero;
            return valid;
        }
    }
}
