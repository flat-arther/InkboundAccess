using System;
using HarmonyLib;
using InkboundAccess.Screens;
using ShinyShoe.Ares;
using ShinyShoe.SharedDataLoader;

namespace InkboundAccess.Exploration
{
    internal static partial class VotingChoices
    {
        [HarmonyPatch(typeof(WorldCommandEntityInteractionStateChange), nameof(WorldCommandEntityInteractionStateChange.Resolve),
            new[] { typeof(EntityHandle), typeof(EntityHandle), typeof(InteractionStateTransitionHandle),
                typeof(WorldEngine), typeof(WorldState), typeof(AssetLibrary), typeof(WorldStateChanges) })]
        private static class CapturePatch
        {
            [HarmonyPrefix]
            private static void Prefix(EntityHandle entityInstigator, EntityHandle entityInteractable,
                InteractionStateTransitionHandle transitionHandle, WorldEngine worldEngine, WorldState worldState,
                AssetLibrary assetLibrary, WorldStateChanges worldStateChanges, out (int Start, string Name) __state)
            {
                __state = default;
                try
                {
                    var app = WorldModel.Application;
                    if (app == null || !ReferenceEquals(app.GetWorldClientRo().GetWorldEngineRo(), worldEngine)
                        || worldEngine.IsDoingPrediction
                        || !IsPartyPlayer(entityInstigator, app.GetNetworkRo().LocalEntityHandleInWorld, worldState.GetUnitCombatDBRo())
                        || !InteractableHelper.TryGetInteractableData(entityInteractable, worldState.GetInteractableDBRo(), assetLibrary, out var data)
                        || !data.TryGetInteractionStateTransition(transitionHandle, out var transition, expectToFind: false)) return;

                    foreach (var sequence in transition.GetSequencingEvents())
                    {
                        if (sequence.GetCommand() != SequencingEventCommand.ForInstigatorClient_PartyStartVote) continue;
                        var localization = app.GetLocalizationRo();
                        GameText.Localization = localization;
                        __state = (worldStateChanges.WorldStateChangesListRo.Count,
                            WorldModel.InteractableName(entityInteractable, entityInstigator, worldState, assetLibrary, localization));
                        break;
                    }
                }
                catch (Exception e) { Plugin.Log.LogError("[events:vote name] " + e); }
            }

            [HarmonyPostfix]
            private static void Postfix(EntityHandle entityInstigator, EntityHandle entityInteractable,
                WorldStateChanges worldStateChanges, (int Start, string Name) __state)
            {
                var (start, name) = __state;
                if (string.IsNullOrWhiteSpace(name)) return;
                try
                {
                    var changes = worldStateChanges.WorldStateChangesListRo;
                    for (int i = start; i < changes.Count; i++)
                        if (changes[i] is WorldStateChangeChannelingStarted vote
                            && vote.PlayerHandle == entityInstigator && vote.InteractableHandle == entityInteractable)
                            RememberName(vote, name);
                }
                catch (Exception e) { Plugin.Log.LogError("[events:vote name] " + e); }
            }
        }
    }
}
