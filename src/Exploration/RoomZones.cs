using System.Collections.Generic;
using System.Linq;
using FixedPointy;
using InkboundAccess.Localization;
using InkboundAccess.Screens;
using ShinyShoe;
using ShinyShoe.Ares;
using ShinyShoe.Ares.Navigation;
using UnityEngine;
using Data = ShinyShoe.Ares.SharedSOs;

namespace InkboundAccess.Exploration
{
    // Chunk identities and enabled navigation bounds come from the current native stage.
    // Never retain a mesh or a chunk across pruning, stage changes or room unlocks.
    internal static class RoomZones
    {
        private static string _cursorContext, _cursorText;
        private static int _cursorRoom = -1;

        internal static void Reset() { _cursorContext = _cursorText = null; _cursorRoom = -1; }

        private static string Name(EntityHandle handle, WorldState.IReadonly world)
        {
            var library = WorldModel.Application.AssetLibrary;
            var generation = world.GetWorldGenerationDBRo();
            if (WorldGenerationHelper.IsCurrentWorldHub(generation)
                && library.TryGetData<Data.WorldGen.Stage>(generation.GetStageGuid(), out var stage, false))
                return GameText.Key(stage.NameKey);
            // Some authored rooms supply a title for their entrance; preserve that title
            // after unlocking. Reward previews and debug asset names are not room names.
            if (world.GetScriptableObjectDBRo().TryGetGuid(handle, out string id)
                && library.TryGetData<Data.WorldGen.Chunk>(id, out var chunk, false))
            {
                string title = GameText.Key(chunk.interactableNameLeadingToChunkOverride);
                if (!string.IsNullOrWhiteSpace(title)) return title;
            }
            int number = RoomPassages.Number(handle, world, library);
            return number > 0 ? Loc.T("scanner.room", new { room = number }) : null;
        }

        internal static void Add(List<ScanItem> items, WorldState.IReadonly world, EntityHandle local, Vector3 origin,
            EntityHandle cursorRoom, bool compareAtOrigin = false)
        {
            var app = WorldModel.Application;
            var library = app.AssetLibrary;
            var generation = world.GetWorldGenerationDBRo();
            var navigation = app.GetWorldClientRo().GetNavigationRo() as WorldStateNavigation;
            if (navigation == null) return;
            var current = RoomPassages.Containing(local, world, library);
            var containing = current;
            if (compareAtOrigin)
                navigation.TryGetNavMeshInstanceWithPointInBounds(new FixVec2(origin.x.ToFix(), origin.z.ToFix()), out containing);
            var rooms = new HashSet<EntityHandle>();
            if (current.IsValid) rooms.Add(current);
            if (cursorRoom.IsValid) rooms.Add(cursorRoom);
            var passages = new Dictionary<EntityHandle, string>();
            var details = new Dictionary<EntityHandle, (string Description, int East, int North, bool OnBridge, bool AtTarget, bool Back)>();
            foreach (var source in generation.GetActiveStageChunks())
            {
                int from = RoomPassages.Number(source, world, library);
                if (from == 0) continue;
                foreach (var connection in generation.GetOutgoingChunksForChunk(source))
                {
                    var target = connection.GetChunkHandle();
                    int to = RoomPassages.Number(target, world, library);
                    if (to == 0) continue;
                    var bridges = generation.GetOutgoingBridgesForChunk(source)
                        .Where(b => b.GetDirection() == connection.GetDirection()).Select(b => b.GetChunkHandle()).ToArray();
                    bool Adjacent(EntityHandle room) => room.IsValid && (room == source || room == target || bridges.Any(b => b == room));
                    bool byPlayer = Adjacent(current);
                    if (!byPlayer && !Adjacent(cursorRoom)) continue;
                    var reference = byPlayer ? current : cursorRoom;
                    var position = byPlayer ? world.GetWorldBoardDBRo().GetEntityPosition(local) : NavigationCursor.Position;
                    rooms.Add(source); rooms.Add(target);
                    foreach (var bridge in bridges)
                    {
                        if (!generation.GetChunkIsUnlocked(bridge)
                            || !world.GetWorldBoardDBRo().GetHasEntity(bridge)) continue;
                        var delta = position - world.GetWorldBoardDBRo().GetEntityPosition(bridge);
                        int east = 0, north = 0;
                        switch (connection.GetDirection())
                        {
                            case StageWalkDirection.North: north = 1; break;
                            case StageWalkDirection.South: north = -1; break;
                            case StageWalkDirection.East: east = 1; break;
                            case StageWalkDirection.West: east = -1; break;
                        }
                        double? progress = east == 0 && north == 0 ? (double?)null
                            : east * delta.X.ToFloat() + north * delta.Y.ToFloat();
                        int destination = PassageDestination.Resolve(from, to,
                            RoomPassages.Number(reference, world, library), progress);
                        passages[bridge] = destination > 0
                            ? Loc.T("scanner.passage_to_zone", new { name = Name(destination == from ? source : target, world) })
                            : Loc.T("scanner.passage");
                        details[bridge] = (Loc.T("scanner.passage_between", new { source = from, destination = to }),
                            east, north, reference == bridge, reference == target, destination == from);
                    }
                }
            }
            rooms.UnionWith(passages.Keys);
            foreach (var handle in rooms)
            {
                if (!generation.GetChunkIsUnlocked(handle)
                    || !world.GetWorldBoardDBRo().GetHasEntity(handle)
                    || !navigation.RegisteredNavMeshInstances.TryGetValue(handle, out var mesh)
                    || mesh == null || !mesh.IsEnabled) continue;
                bool passage = passages.TryGetValue(handle, out string name);
                if (!passage)
                {
                    name = Name(handle, world);
                    if (string.IsNullOrWhiteSpace(name)) continue;
                }
                var bounds = mesh.Bounds;
                var min = bounds.min; var max = bounds.max;
                var edge = ZoneBoundary.Rectangle(new ZoneBoundary.Point(origin.x, origin.z),
                    new ZoneBoundary.Point(min.X.ToFloat(), (min.Z.ToFloat() + max.Z.ToFloat()) / 2),
                    new ZoneBoundary.Point(max.X.ToFloat(), (min.Z.ToFloat() + max.Z.ToFloat()) / 2),
                    max.Z.ToFloat() - min.Z.ToFloat());
                var item = new ScanItem { Id = handle.Handle, IsZone = true, Name = name,
                    IsHere = containing == handle, Position = new Vector3((float)edge.X, origin.y, (float)edge.Z) };
                if (passage)
                {
                    var info = details[handle];
                    item.Description = info.Description;
                    if (info.East != 0 || info.North != 0)
                        item.PassageAudio = new PassageDestination.AudioEnds(
                            new ZoneBoundary.Point(min.X.ToFloat(), min.Z.ToFloat()),
                            new ZoneBoundary.Point(max.X.ToFloat(), max.Z.ToFloat()),
                            info.East, info.North, info.OnBridge, info.AtTarget, info.Back);
                }
                item.Nodes.Add(passage ? "travel.passages" : "environment.rooms");
                items.Add(item);
            }
        }

        internal static string Read(bool repeat)
        {
            var world = NavigationCursor.World;
            string context = world.GetWorldGenerationDBRo().GetStageGuid() + ":" + NavigationCursor.Player.Handle;
            var zone = At(world, NavigationCursor.Player, NavigationCursor.Position);
            string text = zone?.Name;
            int room = zone?.Id ?? -1;
            bool changed = context != _cursorContext || room != _cursorRoom || text != _cursorText;
            _cursorContext = context; _cursorText = text; _cursorRoom = room;
            return repeat || changed ? text : null;
        }

        internal static ScanItem At(WorldState.IReadonly world, EntityHandle local, FixVec2 position)
        {
            var navigation = WorldModel.Application.GetWorldClientRo().GetNavigationRo();
            if (!navigation.TryGetNavMeshInstanceWithPointInBounds(position, out var room)) return null;
            var zones = new List<ScanItem>();
            Add(zones, world, local, position.FixVec2ToVector3(), RoomPassages.FollowedRoom(world));
            return zones.Find(z => z.Id == room.Handle);
        }
    }
}
