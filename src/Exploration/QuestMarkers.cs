using System;
using System.Collections.Generic;
using HarmonyLib;
using InkboundAccess.Localization;
using InkboundAccess.Screens;
using ShinyShoe;
using ShinyShoe.Ares;
using ShinyShoe.EcsEventSystem;

namespace InkboundAccess.Exploration
{
    internal static class QuestMarkers
    {
        private static readonly Dictionary<int, Marker> Markers = new Dictionary<int, Marker>();
        private static readonly List<int> Removed = new List<int>();
        private static string _stage;
        private static int _player = -1;

        // A native producer can emit several events (redirects, summons and clearing
        // the old target). Keep only copied context until that synchronous call ends.
        private sealed class Source
        {
            internal string Stage, NameKey;
            internal int Player;
        }
        private static Source _source;

        internal static void Clear()
        {
            Markers.Clear(); Removed.Clear(); _stage = null; _player = -1;
        }

        internal sealed class Marker
        {
            internal string NameKey, DescriptionKey;
            internal QuestMarkerKind Kind;
            internal string Name => GameText.Key(NameKey);
            internal string Description => GameText.Key(DescriptionKey);
            internal string Label => Loc.T("quests.marker." + Kind.ToString());
        }

        private static void EnsureContext(string stage, int player)
        {
            if (_stage == stage && _player == player) return;
            Clear(); _stage = stage; _player = player;
        }

        // Read the native event projection. Never rerun quest eligibility here, and
        // never retain native pooled events, Components, viewers or world references.
        internal static Dictionary<int, Marker> Collect(ClientApplicationState app, WorldState.IReadonly world)
        {
            EnsureContext(world.GetWorldGenerationDBRo().GetStageGuid(), app.GetNetworkRo().LocalEntityHandleInWorld.Handle);
            var board = world.GetWorldBoardDBRo();
            Removed.Clear();
            foreach (int id in Markers.Keys)
                if (!board.GetHasEntity(new EntityHandle(id))) Removed.Add(id);
            foreach (int id in Removed) Markers.Remove(id);
            return Markers;
        }

        private static void Observe(EventUpdateQuestAndDialogueVisibility ev)
        {
            if (_source == null || !ev.TargetEntityHandle.IsValid) return;
            EnsureContext(_source.Stage, _source.Player);
            var kind = QuestMarkerPriority.Select(ev.QuestReadyToTurnIn != null, ev.QuestReadyToAccept != null,
                ev.QuestAwaitingInteraction != null, ev.SpecialDialogueAvailable, ev.DialogueAvailable,
                ev.InteractableStateRequestsInteractionPrompt);
            int id = ev.TargetEntityHandle.Handle;
            if (kind == QuestMarkerKind.None) { Markers.Remove(id); return; }
            var quest = ev.QuestReadyToTurnIn ?? ev.QuestReadyToAccept ?? ev.QuestAwaitingInteraction;
            Markers[id] = new Marker { Kind = kind, NameKey = _source.NameKey,
                DescriptionKey = quest == null || quest.HideDisplayName ? null : quest.NameKey };
        }

        internal static void Apply(ScanItem item, Marker marker)
        {
            item.QuestMarker = marker.Label;
            if (string.IsNullOrWhiteSpace(item.Name)) item.Name = marker.Name;
            string description = marker.Description;
            if (!string.IsNullOrWhiteSpace(description))
                item.Description = Message.Join("\n", Message.Raw(item.Description), Message.Raw(description)).Resolve();
            if (marker.Kind != QuestMarkerKind.Interaction) item.Nodes.Add("quests");
        }

        [HarmonyPatch(typeof(QuestClientHelper), nameof(QuestClientHelper.UpdateQuestAndDialogueVisibility))]
        private static class NativeSource
        {
            [HarmonyPrefix]
            private static void Before(EntityHandle localPlayerUnitHandle, EntityHandle interactableHandle,
                WorldState.IReadonly worldStateRo, ShinyShoe.SharedDataLoader.AssetLibrary assetLibrary, out Source __state)
            {
                __state = _source;
                _source = null;
                try
                {
                    // The native producer is also used during transitions, before
                    // WorldModel.Available becomes true. Capture initial events too.
                    var player = localPlayerUnitHandle;
                    if (!player.IsValid) return;
                    var local = WorldModel.Application?.GetNetworkRo().LocalEntityHandleInWorld;
                    if (local.HasValue && local.Value.IsValid && local.Value != player) return;
                    InteractableHelper.TryGetInteractableData(interactableHandle, worldStateRo.GetInteractableDBRo(), assetLibrary, out var data);
                    _source = new Source { Stage = worldStateRo.GetWorldGenerationDBRo().GetStageGuid(),
                        Player = player.Handle, NameKey = data?.NameKey };
                }
                catch (Exception error) { Plugin.Log.LogError($"[QuestMarkers:source] {error}"); }
            }

            [HarmonyFinalizer]
            private static void Finished(Source __state) { _source = __state; }
        }

        [HarmonyPatch(typeof(EventUpdateQuestAndDialogueVisibility), nameof(EventUpdateQuestAndDialogueVisibility.Create))]
        private static class NativeMarker
        {
            [HarmonyPostfix]
            private static void After(EventUpdateQuestAndDialogueVisibility __result)
            {
                try { Observe(__result); }
                catch (Exception error) { Plugin.Log.LogError($"[QuestMarkers:event] {error}"); }
            }
        }

        [HarmonyPatch(typeof(InteractableSystem), nameof(InteractableSystem.OnEnterState_WorldTransitionIn))]
        private static class NativeWorldReset
        {
            [HarmonyPrefix]
            private static void Before() { Clear(); }
        }
    }
}
