using System;
using System.Runtime.CompilerServices;
using FMODUnity;
using HarmonyLib;
using ShinyShoe;
using ShinyShoe.Ares.Networking;
using ShinyShoe.EcsEventSystem;

namespace InkboundAccess.Screens
{
    internal static partial class ChatScreen
    {
        private enum NpcPresentation { Voiced, UnvoicedPanel, UnvoicedChatter }

        private static readonly object Marker = new object();
        private static readonly ConditionalWeakTable<EventShowNpcDialogueInChat, object> VoicedLines =
            new ConditionalWeakTable<EventShowNpcDialogueInChat, object>();
        private static readonly ConditionalWeakTable<WebSocketMessage.ChatMessageIncoming, object> UnvoicedPanelMessages =
            new ConditionalWeakTable<WebSocketMessage.ChatMessageIncoming, object>();
        private static readonly ConditionalWeakTable<WebSocketMessage.ChatMessageIncoming, object> UnvoicedChatterMessages =
            new ConditionalWeakTable<WebSocketMessage.ChatMessageIncoming, object>();
        private static NpcPresentation _sendingNpc, _incomingNpc;

        [HarmonyPostfix, HarmonyPatch(typeof(EventShowNpcDialogueInChat), nameof(EventShowNpcDialogueInChat.Create))]
        private static void CaptureDialogueVoice(EventShowNpcDialogueInChat __result)
        {
            // A native event can be reused for the next line.
            VoicedLines.Remove(__result);
            if (NpcDialogueScreen.CurrentLineVoiced) VoicedLines.Add(__result, Marker);
        }

        [HarmonyPatch(typeof(MessagingSystem), nameof(MessagingSystem.HandleRecieveNpcDialogueLineEvent))]
        private static class SendDialogue
        {
            private static void Prefix(EventShowNpcDialogueInChat ev, out NpcPresentation __state)
            {
                __state = _sendingNpc;
                _sendingNpc = VoicedLines.TryGetValue(ev, out _) ? NpcPresentation.Voiced : NpcPresentation.UnvoicedPanel;
            }

            private static void Finalizer(NpcPresentation __state) => _sendingNpc = __state;
        }

        [HarmonyPatch(typeof(MessagingSystem), nameof(MessagingSystem.HandleRecieveShowChatterEvent))]
        private static class SendChatter
        {
            private static void Prefix(EventShowChatter ev, out NpcPresentation __state)
            {
                __state = _sendingNpc;
                _sendingNpc = ChatterHasVoice(ev.ChatterFmodEvent) ? NpcPresentation.Voiced : NpcPresentation.UnvoicedChatter;
            }

            private static void Finalizer(NpcPresentation __state) => _sendingNpc = __state;
        }

        private static bool ChatterHasVoice(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            try
            {
                if (!RuntimeManager.IsValid) return false;
                RuntimeManager.PathToGUID(path);
                return true;
            }
            catch (EventNotFoundException) { return false; }
            catch (Exception error)
            {
                Plugin.Log.LogError($"[ChatScreen:voice] {error}");
                return false;
            }
        }

        // Messaging queues the same message instance for later delivery to the native Chat panel.
        [HarmonyPostfix, HarmonyPatch(typeof(WebSocketMessage.ChatMessageIncoming), MethodType.Constructor)]
        private static void CaptureNpcMessage(WebSocketMessage.ChatMessageIncoming __instance)
        {
            if (_sendingNpc == NpcPresentation.UnvoicedPanel) UnvoicedPanelMessages.Add(__instance, Marker);
            if (_sendingNpc == NpcPresentation.UnvoicedChatter) UnvoicedChatterMessages.Add(__instance, Marker);
        }

        [HarmonyPatch(typeof(ShinyShoe.ChatScreen), nameof(ShinyShoe.ChatScreen.ProcessIncomingChatMessage))]
        private static class ReceiveNpcMessage
        {
            private static void Prefix(WebSocketMessage.ChatMessageIncoming chatMessage, out NpcPresentation __state)
            {
                __state = _incomingNpc;
                _incomingNpc = UnvoicedPanelMessages.TryGetValue(chatMessage, out _) ? NpcPresentation.UnvoicedPanel
                    : UnvoicedChatterMessages.TryGetValue(chatMessage, out _) ? NpcPresentation.UnvoicedChatter : NpcPresentation.Voiced;
            }

            private static void Finalizer(NpcPresentation __state) => _incomingNpc = __state;
        }
    }
}
