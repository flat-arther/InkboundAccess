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

        private static string Detail(string kind, string id)
        {
            string text = Loc.T("emotes." + kind + "." + id);
            // Scribbles circles the boots instead of appearing by the raised hand.
            return kind == "emoji" && id != "qRtdyN6V" ? Loc.T("emotes.reveal", new { text }) : text;
        }

        internal static string Tooltip(Data.CosmeticData data)
        {
            string kind = Kind(data);
            return kind == null ? "" : Loc.T("emotes.playback." + kind, new { text = Detail(kind, data.Guid) });
        }

        internal static string Ongoing(Data.CosmeticData data, string player)
        {
            string kind = Kind(data);
            return kind == "loop" || kind == "hold" ? Describe(data, kind, player, true) : "";
        }

        internal static string Started(Data.CosmeticData data, string player) => Describe(data, Kind(data), player, false);

        private static string Describe(Data.CosmeticData data, string kind, string player, bool ongoing)
        {
            string key = ongoing ? "emotes.ongoing" : "emotes.start";
            string header = Loc.T(key + (player == null ? ".you" : ".other"),
                new { player, name = GameText.Key(data.NameKey) });
            return Message.Join("\n", Message.Raw(header), Message.Raw(kind == null ? "" : Detail(kind, data.Guid))).Resolve();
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
            string text = EmoteMotion.Started(__instance.CosmeticData, local ? null : TextUtil.StripRichText(units.GetDisplayName(handle)));
            Record(Category.Emotes, text, new ChatUIEntry());
            if (Spoken(Category.Emotes)) ScreenReader.Say(text);
        });
    }
}
