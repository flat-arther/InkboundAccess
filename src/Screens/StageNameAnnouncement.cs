using System;
using HarmonyLib;
using InkboundAccess.Events;
using ShinyShoe;

namespace InkboundAccess.Screens
{
    [HarmonyPatch(typeof(StageNameScreenVisual), nameof(StageNameScreenVisual.Set))]
    internal static class StageNameAnnouncement
    {
        [HarmonyPostfix]
        private static void Shown(StageNameScreenVisual __instance)
        {
            try { GameEventLog.Notification(GameText.Of(__instance.labelLocEvent), LogCategory.Progression); }
            catch (Exception e) { Plugin.Log.LogError($"[stage:name] {e}"); }
        }
    }
}
