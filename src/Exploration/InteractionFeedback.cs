using System;
using HarmonyLib;
using InkboundAccess.Localization;
using InkboundAccess.Speech;
using ShinyShoe;
using ShinyShoe.Ares;
using ShinyShoe.EcsEventSystem;

namespace InkboundAccess.Exploration
{
    internal static class InteractionFeedback
    {
        [HarmonyPatch(typeof(InteractableSystem), nameof(InteractableSystem.HandleEntityInteractionTriggered))]
        private static class WorldInteraction
        {
            private static void Prefix(EntityHandle entityInstigator, bool isForProximityInteract,
                InteractableSystem.Components comps, out int __state)
            {
                __state = isForProximityInteract && entityInstigator != EntityHandle.InvalidEntity
                    && entityInstigator == comps.network.LocalEntityHandleInWorld
                    ? comps.events.GetEventDB().GetNumEvents()
                    : -1;
            }

            private static void Postfix(EntityHandle entityInstigator, InteractableSystem.Components comps,
                int __state, bool __result)
            {
                if (__state < 0) return;
                try
                {
                    // Inspect only messages queued by this attempt, before the event pool reuses them.
                    var events = comps.events.GetEventDB().GetEvents();
                    for (int i = __state; i < events.Count; i++)
                    {
                        string message;
                        switch (events[i])
                        {
                            case EventOnInteractableTransitionFailed failure:
                                message = failure.Message;
                                break;
                            case EventOnPickupActivationFailed failure:
                                message = failure.Message;
                                break;
                            case EventGenericNotification notification
                                when notification.IsError && notification.EntityHandle == entityInstigator:
                                message = notification.Message;
                                break;
                            default:
                                continue;
                        }
                        ReportUnavailable(message);
                        return;
                    }
                    if (!__result) ReportUnavailable();
                }
                catch (Exception error) { Plugin.Log.LogError($"[interaction] {error}"); }
            }
        }

        [HarmonyPatch(typeof(NpcDialogueSystem), nameof(NpcDialogueSystem.OnEventTriggerDialog))]
        private static class DialogueInteraction
        {
            private static void Prefix(EventTriggerNpcDialogue eventTriggerDialog, NpcDialogueSystem.Components comps,
                out int __state)
            {
                __state = eventTriggerDialog.DialogType == EventTriggerNpcDialogue.TriggeredDialogType.Interact
                    ? comps.events.GetEventDB().GetNumEvents()
                    : -1;
            }

            private static void Postfix(EventTriggerNpcDialogue eventTriggerDialog, NpcDialogueSystem.Components comps,
                int __state, HandlerResult __result)
            {
                if (__state < 0 || __result != HandlerResult.Success) return;
                try
                {
                    var target = eventTriggerDialog.InteractableEntityHandle;
                    var events = comps.events.GetEventDB().GetEvents();
                    for (int i = __state; i < events.Count; i++)
                    {
                        if ((events[i] is EventOpenNpcDialogueScreen dialogue && dialogue.InteractableHandle == target)
                            || (events[i] is EventShowChatter chatter && chatter.ChatterEntHandle == target))
                            return;
                    }
                    if (IsDialogueOnly(eventTriggerDialog, comps))
                        ReportUnavailable();
                }
                catch (Exception error) { Plugin.Log.LogError($"[interaction] {error}"); }
            }

            private static bool IsDialogueOnly(EventTriggerNpcDialogue dialogue, NpcDialogueSystem.Components comps)
            {
                // The state change is emitted before its dialogue step. The authored sequence can
                // include a screen open that is dispatched later, after server confirmation.
                var player = comps.network.LocalEntityHandleInWorld;
                var events = comps.events.GetEventDB().GetEvents();
                for (int i = events.Count - 1; i >= 0; i--)
                {
                    var entry = events[i];
                    if (entry.GetId() >= dialogue.GetId()) continue;
                    if (entry.GetFrameWhenAdded() != dialogue.GetFrameWhenAdded()) break;
                    if (!(entry is EventOnEntityInteractionStateChange stateChange)) continue;
                    var change = stateChange.WorldStateChange;
                    if (change.EntityHandle != dialogue.InteractableEntityHandle || change.EntityHandleInstigator != player)
                        continue;
                    if (!InteractableHelper.TryGetInteractionStateTransition(change.EntityHandle, change.TransitionHandle,
                        comps.interactableDB, comps.assetLibrary, out var transition)) return false;

                    foreach (var step in transition.GetSequencingEvents())
                    {
                        var command = step.GetCommand();
                        if (command != SequencingEventCommand.ForInstigatorClient_HandleDialog
                            && command != SequencingEventCommand.ForInstigatorClient_UpdateQuestVisibility)
                            return false;
                    }
                    return true;
                }
                return false;
            }
        }

        [HarmonyPatch(typeof(UnitAnimationSystem), nameof(UnitAnimationSystem.HandleEventOnLootInteractionBlocked))]
        private static class LootInteraction
        {
            private static void Postfix(EventOnLootInteractionBlocked ev, UnitAnimationSystem.Components comps)
            {
                try
                {
                    var change = ev.WorldStateChange;
                    if (change.UnitHandle.IsValid && change.UnitHandle == comps.network.LocalEntityHandleInWorld)
                        ReportUnavailable(comps.localizationRo.Localize(change.Message));
                }
                catch (Exception error) { Plugin.Log.LogError($"[interaction] {error}"); }
            }
        }

        private static void ReportUnavailable(string message = null)
            => ScreenReader.Say(string.IsNullOrWhiteSpace(message)
                ? Loc.T("nav.interaction_unavailable") : message);
    }
}
