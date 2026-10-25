using System;
using FixedPointy;
using HarmonyLib;
using InkboundAccess.Localization;
using ShinyShoe;
using ShinyShoe.Ares;

namespace InkboundAccess.Exploration
{
    // Override only the ability aiming query, leaving native mouse movement and menus alone.
    [HarmonyPatch]
    internal static class CursorTargeting
    {
        private static bool _scope, _confirm, _attempted;
        internal static void Confirm() { _confirm = true; }
        internal static void CancelPending() { _confirm = false; }

        [HarmonyPrefix, HarmonyPatch(typeof(TargetingSystem), "UpdateClickToPlayAbility")]
        private static void Begin(TargetingSystem.Components comps)
        {
            try
            {
                _scope = NavigationCursor.Active && comps.targeting.IsTargeting && !comps.input.IsUsingGamepad;
                _attempted = false;
                if (!_confirm) return;
                _confirm = false;
                if (!_scope || !NavigationCursor.CanPlay(comps.targeting.AbilityHandle))
                { NavigationCursor.Announce(Loc.T("nav.cannot_cast")); return; }
                _attempted = true;
                comps.targeting.ForceClickNextUpdate = true;
            }
            catch (Exception e) { _scope = _confirm = false; Plugin.Log.LogError($"[navigation:aim] {e}"); }
        }

        [HarmonyPostfix, HarmonyPatch(typeof(TargetingSystem), "UpdateClickToPlayAbility")]
        private static void After(TargetingSystem.Components comps)
        {
            try
            {
                if (_attempted) NavigationCursor.Announce(Loc.T(comps.targeting.IsTargeting ? "nav.cannot_cast" : "nav.cast"));
            }
            catch (Exception e) { Plugin.Log.LogError($"[navigation:cast] {e}"); }
        }

        [HarmonyFinalizer, HarmonyPatch(typeof(TargetingSystem), "UpdateClickToPlayAbility")]
        private static void End() { _scope = false; _attempted = false; }

        [HarmonyPrefix, HarmonyPatch(typeof(WorldStatePhysics), nameof(WorldStatePhysics.GetPointerPositionInWorld))]
        private static bool Pointer(ref FixVec2 intoPosition, ref bool __result)
        {
            if (!_scope) return true;
            intoPosition = NavigationCursor.Position;
            __result = true;
            return false;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(WorldStatePhysics), nameof(WorldStatePhysics.IsPointerOverUI))]
        private static bool OverUI(ref bool __result)
        {
            if (!_scope) return true;
            __result = false;
            return false;
        }
    }
}
