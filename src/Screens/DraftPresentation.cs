using System;
using HarmonyLib;
using ShinyShoe;

namespace InkboundAccess.Screens
{
    /// <summary>Data-backed draft interaction independent of intro playback, with native lifecycle bookkeeping.</summary>
    [HarmonyPatch]
    internal static class DraftPresentation
    {
        internal static bool CanBrowse(UpgradeDraftScreenVisual visual) => visual != null
            && visual.IsVisible() && visual.IsTweenableActive && visual.IsInteractable()
            && !visual.IsOutroVideoPlaying && !visual.isLocked;

        internal static bool CanBrowse(SwapScreenVisual visual, CardUI incoming, bool modification = false) => visual != null
            && visual.IsVisible() && visual.IsTweenableActive && visual.IsInteractable()
            && !visual.IsOutroVideoPlaying && !visual.isLocked
            && (modification || incoming != null && (incoming.AbilityData != null || incoming.ItemData != null));

        internal static void PrepareForAction(UpgradeDraftScreenVisual visual)
        {
            // Prevent a not-yet-started intro and its still-running waiter from completing later.
            visual.tryLoadNextUpdate = false;
            visual.KillCoroutine();
            visual.draftLockTimeRemaining = 0f;
            if (visual.IsDraftDoneOpening) return;
            visual.IsDraftDoneOpening = true;
            visual.ForceCheckMouseOverCards = true;
            // Native callback requests the default gamepad layer; mark completion before invoking it.
            visual.OnIntroAnimationCompleted?.Invoke();
        }

        internal static void PrepareForAction(SwapScreenVisual visual)
        {
            // Swap has no intro-completion coroutine/callback. Its native close replaces the video.
            visual.IsScreenOpening = false;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(UpgradeDraftScreenVisual), nameof(UpgradeDraftScreenVisual.Set))]
        private static void ReplacingData(UpgradeDraftScreenVisual __instance) => Guard(() =>
        {
            __instance.KillCoroutine();
            __instance.tryLoadNextUpdate = false;
            __instance.ForceCheckMouseOverCards = false;
        });

        [HarmonyPrefix, HarmonyPatch(typeof(UpgradeDraftScreenVisual), nameof(UpgradeDraftScreenVisual.SetContainerActive))]
        private static void Closing(UpgradeDraftScreenVisual __instance, bool setActive) => Guard(() =>
        {
            if (setActive) return;
            // Also cover native/server-driven closure without an accessible activation first.
            __instance.KillCoroutine();
            __instance.tryLoadNextUpdate = false;
            __instance.ForceCheckMouseOverCards = false;
        });

        private static void Guard(Action action)
        {
            try { action(); }
            catch (Exception error) { Plugin.Log.LogError($"[DraftPresentation] {error}"); }
        }
    }
}
