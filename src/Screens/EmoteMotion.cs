using HarmonyLib;
using InkboundAccess.Exploration;
using InkboundAccess.Localization;
using InkboundAccess.Speech;
using ShinyShoe;
using ShinyShoe.Ares;
using Data = ShinyShoe.Ares.SharedSOs;

namespace InkboundAccess.Screens
{
    internal static class EmoteMotion
    {
        // The catalogue distinguishes a held pose from a repeating movement even
        // when the native animation uses a looping clip for both.
        private static string Kind(Data.CosmeticData data)
        {
            if (data == null || !data.CosmeticSlotType.IsEmoteSlot()) return null;
            foreach (var kind in Kinds)
                if (Loc.Has("emotes." + kind + "." + data.Guid)) return kind;
            return null;
        }

        private static readonly string[] Kinds = { "once", "emoji", "loop", "hold" };

        private static string Detail(string kind, string id, string player, bool ongoing)
        {
            if (kind == "hold" && ongoing) kind = "pose";
            string text = Loc.T("emotes." + kind + "." + id, new { player });
            // Scribbles circles the boots instead of appearing by the raised hand.
            if (kind == "emoji")
                return id == "qRtdyN6V" ? text : Loc.T("emotes.reveal", new { player, text });
            string key = kind == "loop" ? (ongoing ? "emotes.ongoing" : "emotes.start") : "emotes.action";
            return Loc.T(key, new { player, text });
        }

        internal static string Tooltip(Data.CosmeticData data, bool includeMotion)
        {
            string kind = Kind(data);
            if (kind == null) return "";
            string playback = Loc.T("emotes.playback." + kind);
            if (!includeMotion) return playback;
            string text = Detail(kind, data.Guid, Loc.T("emotes.character"), kind == "loop");
            return Message.Join("\n", Message.Raw(playback), Message.Raw(text)).Resolve();
        }

        internal static string Ongoing(Data.CosmeticData data, string player)
        {
            string kind = Kind(data);
            return kind == "loop" || kind == "hold" ? Detail(kind, data.Guid, TextUtil.StripRichText(player), true) : "";
        }

        internal static string Started(Data.CosmeticData data, string player)
        {
            string kind = Kind(data);
            return kind == null ? Loc.T("emotes.unknown", new { player, name = GameText.Key(data.NameKey) })
                : Detail(kind, data.Guid, player, false);
        }
    }

    internal static partial class ChatScreen
    {
        private static bool InEmoteView(UnityEngine.Camera camera, UnityEngine.Vector3 position)
        {
            if (camera == null || !camera.isActiveAndEnabled) return false;
            var point = camera.WorldToViewportPoint(position);
            return point.z >= camera.nearClipPlane && point.z <= camera.farClipPlane
                && point.x >= 0 && point.x <= 1 && point.y >= 0 && point.y <= 1;
        }

        // Play runs on actual starts and intentional restarts, never on loop boundaries.
        [HarmonyPostfix, HarmonyPatch(typeof(FxStateCosmeticEmote), nameof(FxStateCosmeticEmote.Play))]
        private static void EmotePlayed(FxStateCosmeticEmote __instance) => Guard(() =>
        {
            if (__instance.IsPreviewMode || __instance.BoundUnitController == null || __instance.CosmeticData == null) return;
            var app = WorldModel.Application;
            var handle = __instance.BoundUnitController.EntityHandle;
            if (app == null || !handle.IsValid || app.UnityEntities.GetWorldUnitController(handle) != __instance.BoundUnitController) return;
            var units = app.GetWorldClientRo().GetPredictedWorldStateRo().GetUnitCombatDBRo();
            if (!units.GetHasEntity(handle) || !UnitCombatDBHelper.GetUnitIsPlayer(units, handle)) return;
            bool local = handle == app.GetNetworkRo().LocalEntityHandleInWorld;
            if (!local && (!__instance.BoundUnitController.GetEntityVisible()
                || !UnitCombatDBHelper.GetUnitIsVisible(handle, units)
                || !InEmoteView(UnityEngine.Camera.main, __instance.BoundUnitController.GetEntityWorldPosition().ToVector3()))) return;
            GameText.Localization = app.GetLocalizationRo();
            string text = EmoteMotion.Started(__instance.CosmeticData, TextUtil.StripRichText(units.GetDisplayName(handle)));
            Record(Category.Emotes, text, new ChatUIEntry());
            if (Spoken(Category.Emotes)) ScreenReader.Say(text);
        });
    }
}
