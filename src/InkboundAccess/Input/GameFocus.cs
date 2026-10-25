using System;
using HarmonyLib;

namespace InkboundAccess.Input
{
    // Native focus recovery waits for an InputSignal. ModInput consumes keyboard events
    // before native actions see them, so restore gameplay focus on the window callback.
    [HarmonyPatch(typeof(ShinyShoe.InputSystem), nameof(ShinyShoe.InputSystem.OnApplicationFocus))]
    internal static class GameFocus
    {
        [HarmonyPostfix]
        private static void AfterFocusChanged(bool focus, ShinyShoe.InputSystem.Components comps)
        {
            if (!focus) return;
            try
            {
                comps.input.AppHasFocus = true;
                comps.input.ShouldRegainFocus = false;
            }
            catch (Exception e) { Plugin.Log.LogError($"[input:focus] {e}"); }
        }
    }
}
