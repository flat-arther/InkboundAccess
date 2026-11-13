using System.Collections.Generic;
using System.Linq;
using InkboundAccess.Exploration;
using ShinyShoe.Ares;

namespace InkboundAccess.Screens
{
    // Resolve the player's occupied room, not a generated or scanner-selected destination.
    internal static class RoomTutorials
    {
        private const string Carver = "UCadn18t";
        private static string _current;

        internal static bool IsReady(string key) => key != "seabreaches" && key != "carver" && key != "atheneum" || key == _current;

        internal static string SelectPending(IEnumerable<string> pending) => _current != null && pending.Contains(_current)
            ? _current : pending.FirstOrDefault(IsReady);

        internal static void Observe(WorldState.IReadonly world, EntityHandle player)
        {
            _current = null;
            var generation = world.GetWorldGenerationDBRo();
            if (WorldGenerationHelper.IsCurrentWorldHub(generation))
            {
                _current = "atheneum";
                TutorialExplanations.Queue(_current);
                return;
            }
            if (!TutorialExplanations.Needs("seabreaches") && !TutorialExplanations.Needs("carver")
                && !TutorialExplanations.IsPending("seabreaches") && !TutorialExplanations.IsPending("carver")) return;
            var library = WorldModel.Application.AssetLibrary;
            var room = RoomPassages.Containing(player, world, library);
            if (!room.IsValid || !generation.GetChunkIsUnlocked(room)) return;
            var interactables = world.GetInteractableDBRo();
            foreach (var handle in interactables.GetInteractables())
            {
                if (RoomPassages.Owner(handle, world) != room
                    || !InteractableHelper.TryGetInteractableData(handle, interactables, library, out var data)) continue;
                if (data.TryGetSeaBreachEventData(out _)) _current = "seabreaches";
                else if (data.Guid == Carver) _current = "carver";
                else continue;
                TutorialExplanations.Queue(_current);
                break;
            }
        }
    }
}
