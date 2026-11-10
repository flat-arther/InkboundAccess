using System;
using HarmonyLib;
using ShinyShoe;

namespace InkboundAccess.Screens
{
    internal static partial class LogbookScreen
    {
        [HarmonyPostfix, HarmonyPatch(typeof(ShinyShoe.LogbookScreen), "GetFadeTransitionParams")]
        private static void NoLogbookFade(ref LoadingScreen.DisplayParams __result)
        {
            // Load the native scene immediately; opening and closing need no visual fade.
            __result = default;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(LogbookScreenAnimationController), nameof(LogbookScreenAnimationController.PlayEndRunSequence))]
        private static bool SkipRewardSequence(bool isDailyChallenge, LogbookScreenVisual logbookScreenVisual)
        {
            try
            {
                // Native initialization has already applied current quest/season/collection data.
                // Do not run PrepareForAnimation, which rewinds it to the previous run's values.
                // Preserve the sequence's non-animation daily-challenge destination/request.
                if (isDailyChallenge)
                {
                    logbookScreenVisual.InitializeLeaderboardEntries();
                    logbookScreenVisual.SetNextTab(LogbookScreenVisual.Tab.Leaderboard);
                }
                return false;
            }
            catch (Exception error)
            {
                Plugin.Log.LogError($"[LogbookScreen] Skip reward sequence: {error}");
                return true;
            }
        }
    }
}
