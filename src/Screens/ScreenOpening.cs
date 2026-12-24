using System;
using System.Collections.Generic;
using System.Diagnostics;
using HarmonyLib;
using ShinyShoe;

namespace InkboundAccess.Screens
{
    /// <summary>Release presentation-only input gates without skipping native loading or visuals.</summary>
    [HarmonyPatch]
    internal static class ScreenOpening
    {
        private static readonly Dictionary<ScreenName, long> Started = new Dictionary<ScreenName, long>();

        private static bool Supported(ScreenName name) => name == ScreenName.Logbook
            || name == ScreenName.Cosmetics || name == ScreenName.LevelPassStore;

        [HarmonyPrefix, HarmonyPatch(typeof(ScreenSystem), "OpenScreen")]
        private static void Opening(ScreenName screenName)
        {
            if (Supported(screenName)) Started[screenName] = Stopwatch.GetTimestamp();
        }

        internal static void Mark(ScreenName name, string stage)
        {
            if (!Started.TryGetValue(name, out var start)) return;
            double ms = (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
            Plugin.Log.LogDebug($"[screen-opening] {name}: {stage} at {ms:F1} ms");
            if (stage == "accessible focus") Started.Remove(name);
        }

        [HarmonyPostfix, HarmonyPatch(typeof(ScreenSystem), "UpdateInteractable")]
        private static void Reveal(ScreenSystem.Components comps)
        {
            try
            {
                var screens = comps.screens;
                var loading = screens.FindScreen(ScreenName.Loading)?.GetVisual() as LoadingScreenVisual;
                // A reveal can reverse if new work arrives: never ignore outstanding work.
                if (loading == null || loading.GetState() != LoadingScreen.State.FadingOutFromShowing
                    || screens.LoadingQueue.HasAnyTask() || !screens.LoadingWaits.IsEmpty()) return;

                bool blocked = false;
                foreach (var screen in screens.screens)
                {
                    if (!screen.IsOpen() || screen.GetScreenName() == ScreenName.Loading) continue;
                    var name = screen.GetScreenName();
                    if (!blocked && (Supported(name) || name == ScreenName.Store || name == ScreenName.StoreBuyItem))
                        screen.SetInteractable(true);
                    if (screen.DoesBlockInteractions()) blocked = true;
                }
            }
            catch (Exception error) { Plugin.Log.LogError($"[ScreenOpening] {error}"); }
        }
    }
}
