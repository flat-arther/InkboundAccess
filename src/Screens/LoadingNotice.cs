using System;
using HarmonyLib;
using InkboundAccess.Localization;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;

namespace InkboundAccess.Screens
{
    /// <summary>
    /// One Loading text root while the native full-screen loading visual covers a game-state
    /// transition (main menu to hub, entering a run, changing rooms). Screen scene loads and short
    /// spinner waits stay silent. Driven by native queue changes and fade calls; nothing is polled.
    /// </summary>
    [HarmonyPatch]
    internal static class LoadingNotice
    {
        private static StaticText _root;
        /// <summary>The current native loading sequence carries the game-state transition tag.</summary>
        private static bool _transition;
        /// <summary>Already mounted once in this sequence; intermediate fades do not repeat it.</summary>
        private static bool _announced;

        /// <summary>
        /// Native tags reset to None only when a loading sequence fully ends, so None before the
        /// update marks a new sequence, which may speak again.
        /// </summary>
        [HarmonyPrefix, HarmonyPatch(typeof(LoadingScreen), "UpdateTags")]
        private static void UpdatingTags(LoadingScreen __instance)
        {
            try { if (__instance._tagsSoFarThisLoading == LoadingScreen.Tags.None) _announced = false; }
            catch (Exception error) { Plugin.Log.LogError($"[LoadingNotice] {error}"); }
        }

        /// <summary>Runs only when the native loading queue or waits change, just before any FadeIn.</summary>
        [HarmonyPostfix, HarmonyPatch(typeof(LoadingScreen), "UpdateTags")]
        private static void TagsUpdated(LoadingScreen __instance)
        {
            try
            {
                _transition = (__instance._tagsSoFarThisLoading & LoadingScreen.Tags.GameStateTransition) != 0;
                if (!_transition) return;
                var visual = __instance.GetVisualSpecific();
                if (visual == null) return;
                var state = visual.GetState();
                if (state == LoadingScreen.State.FadingInToShow || state == LoadingScreen.State.FullyShowing)
                    Mount(visual);
            }
            catch (Exception error) { Plugin.Log.LogError($"[LoadingNotice] {error}"); }
        }

        [HarmonyPostfix, HarmonyPatch(typeof(LoadingScreenVisual), nameof(LoadingScreenVisual.FadeIn))]
        private static void FadedIn(LoadingScreenVisual __instance)
        {
            try { if (_transition) Mount(__instance); }
            catch (Exception error) { Plugin.Log.LogError($"[LoadingNotice] {error}"); }
        }

        [HarmonyPostfix, HarmonyPatch(typeof(LoadingScreenVisual), nameof(LoadingScreenVisual.FadeOut))]
        private static void FadedOut()
        {
            try { Remove(); }
            catch (Exception error) { Plugin.Log.LogError($"[LoadingNotice] {error}"); }
        }

        [HarmonyPostfix, HarmonyPatch(typeof(LoadingScreenVisual), "OnDestroyInternal")]
        private static void Destroyed()
        {
            try { Shutdown(); }
            catch (Exception error) { Plugin.Log.LogError($"[LoadingNotice] {error}"); }
        }

        private static void Mount(LoadingScreenVisual visual)
        {
            if (_announced || visual.GetDisplayStyle() != LoadingScreen.DisplayStyle.FullScreen) return;
            var manager = UIManager.Instance;
            if (manager == null) return;
            _announced = true;
            _root = new StaticText("loading")
            {
                Label = new Dynamic<string>(() => Loc.T("logbook.loading")),
                // Just under the startup legal notice (80): queued beneath it without taking focus,
                // so the manager lands on Loading when the notice closes. Above all game screens.
                Layer = 79,
            };
            manager.Add(_root);
        }

        private static void Remove()
        {
            if (_root != null && !_root.Destroyed) _root.RemoveFromParent(destroy: true);
            _root = null;
        }

        internal static void Shutdown()
        {
            Remove();
            _transition = false;
            _announced = false;
        }
    }
}
