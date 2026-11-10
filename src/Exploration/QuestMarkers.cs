using System;
using System.Collections.Generic;
using InkboundAccess.Localization;
using InkboundAccess.Screens;
using ShinyShoe;
using ShinyShoe.Ares;
using Data = ShinyShoe.Ares.SharedSOs;

namespace InkboundAccess.Exploration
{
    internal static class QuestMarkers
    {
        private static readonly HashSet<int> Failures = new HashSet<int>();
        internal static void Clear() => Failures.Clear();
        internal sealed class Marker
        {
            internal string Name, Description;
            internal QuestMarkerKind Kind;
            internal string Label => Loc.T("quests.marker." + Kind.ToString());
        }

        // Each collection uses current native queries, including the same redirect/summon rules
        // as QuestClientHelper. No event objects, Components or quest-state snapshots are retained.
        internal static Dictionary<int, Marker> Collect(ClientApplicationState app, WorldState.IReadonly world)
        {
            var result = new Dictionary<int, Marker>();
            var player = app.GetNetworkRo().LocalEntityHandleInWorld;
            var quests = world.GetQuestDBRo();
            if (!quests.GetHasEntity(player)) return result;
            var interactables = world.GetInteractableDBRo();
            var assets = app.AssetLibrary;
            var viewers = app.GetAppViewersDBRo();
            var engine = app.WorldClient.GetWorldEngineRo();
            foreach (var source in world.GetWorldBoardDBRo().GetEntityInWorlds())
            {
                try
                {
                    if (!interactables.GetHasEntity(source) || !viewers.TryGetViewer<IDataViewerInteractable>(source, out var viewer)
                        || !InteractableHelper.TryGetInteractableData(source, interactables, assets, out var data) || data.IsSummoner) continue;
                    if (!InteractableHelper.TryGetCanInteractInCurrentState(source, player, interactables, assets, out bool canInteract) || !canInteract) continue;
                    var turnIn = QuestHelper.QuestReadyToTurnIn(player, source, world, assets);
                    var available = QuestHelper.QuestReadyToAccept(player, source, quests, world.GetScriptableObjectDBRo(), engine, world, assets);
                    var objective = QuestHelper.QuestAwaitingInteraction(player, source, quests, engine, world, world.GetScriptableObjectDBRo(), assets);
                    Data.NpcDialogueEventData dialogue = null;
                    if (world.GetPlayerRecordDBRo().TryGetRolledDialogueEvent(player, source, out var dialogueId)) assets.TryGetData(dialogueId, out dialogue);
                    var kind = QuestMarkerPriority.Select(turnIn != null, available != null, objective != null,
                        dialogue?.ShowInteractionIconOverhead == true,
                        dialogue != null || app.GetDialogueSystemRo().ActiveStoriesRo.ContainsKey(source),
                        QuestClientHelper.DoesInteractableStateRequestInteractionPrompt(player, source, world, assets));
                    if (kind == QuestMarkerKind.None) continue;
                    var quest = turnIn ?? available ?? objective;
                    var marker = new Marker { Kind = kind, Name = GameText.Key(data.NameKey),
                        Description = quest == null || quest.HideDisplayName ? "" : GameText.Key(quest.NameKey) };
                    var target = source;
                    if (data.QuestPromptRedirect != null)
                    {
                        var redirect = DecorationHelper.FindDecorationWithSOGuid(data.QuestPromptRedirect.Guid, world.GetDecorationDBRo(), world.GetScriptableObjectDBRo());
                        if (redirect.IsValid) target = redirect;
                    }
                    QuestClientHelper.TryGetInteractableSummoner(player, source, interactables, assets, out var summoner);
                    void Add(EntityHandle destination)
                    {
                        if (!destination.IsValid) return;
                        if (!result.TryGetValue(destination.Handle, out var old) || (int)kind < (int)old.Kind) result[destination.Handle] = marker;
                    }
                    if (!viewer.CanBeSummoned || summoner.IsInvalid) Add(target);
                    if (viewer.CanBeSummoned && viewer.IsSummoned) Add(target);
                    else if (summoner.IsValid) Add(summoner);
                }
                catch (Exception error)
                {
                    if (Failures.Add(source.Handle)) Plugin.Log.LogError($"[QuestMarkers:{source.Handle}] {error}");
                }
            }
            return result;
        }

        internal static void Apply(ScanItem item, Marker marker)
        {
            item.QuestMarker = marker.Label;
            if (string.IsNullOrWhiteSpace(item.Name)) item.Name = marker.Name;
            if (!string.IsNullOrWhiteSpace(marker.Description))
                item.Description = Message.Join("\n", Message.Raw(item.Description), Message.Raw(marker.Description)).Resolve();
            // Generic prompts still read with their objects, but aren't advertised as quest destinations.
            if (marker.Kind != QuestMarkerKind.Interaction) item.Nodes.Add("quests");
        }
    }
}
