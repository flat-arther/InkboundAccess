using InkboundAccess.Exploration;
using System;
using FixedPointy;
using HarmonyLib;
using InkboundAccess.Localization;
using ShinyShoe;
using ShinyShoe.Ares;

namespace InkboundAccess.Combat
{
    // Override only the ability aiming query, leaving native mouse movement and menus alone.
    [HarmonyPatch]
    internal static class CursorTargeting
    {
        private static bool _scope, _confirm, _attempted;
        private static Func<bool> _armedAim;
        private static Func<bool> _queuedAim;
        private static string _armedWarning;
        private static bool _fromHere;
        internal static void Confirm(bool fromHere = false)
        {
            if (fromHere) AssistedCast.Cancel();
            if (ScannerMovement.MovingToCast) return;
            _fromHere = fromHere;
            _confirm = true;
        }
        internal static void CancelPending() { AssistedCast.Cancel(); _confirm = false; _queuedAim = null; Disarm(); }

        private static void Disarm() { _armedAim = null; _armedWarning = null; }

        [HarmonyPostfix, HarmonyPatch(typeof(TargetingSystem), "HandleAbilityActivateEvent")]
        private static void Activated() => CancelPending();

        // Deactivation events (including clicking the selected binding again) call State.Clear
        // directly, bypassing TargetingSystem.ClearTargeting. Hook the common native clear.
        [HarmonyPostfix, HarmonyPatch(typeof(TargetingSystem.State), nameof(TargetingSystem.State.Clear))]
        private static void Cleared() => CancelPending();

        [HarmonyPrefix, HarmonyPatch(typeof(TargetingSystem), "UpdateClickToPlayAbility")]
        private static void Begin(TargetingSystem.Components comps)
        {
            try
            {
                _scope = NavigationCursor.Active && comps.targeting.IsTargeting && !comps.input.IsUsingGamepad;
                _attempted = false;
                if (_queuedAim != null && (!_scope || !_queuedAim())) CancelPending();
                if (!_scope || (_armedAim != null && !_armedAim())) Disarm();
                if (!_confirm) return;
                _confirm = false;
                string failure = BindingAvailability.Failure(comps.targeting.AbilityHandle);
                if (!_scope || failure != null)
                {
                    if (ModLog.Tracing) ModLog.Trace($"[combat] Cast blocked, active={_scope}, reason={failure}");
                    CancelPending();
                    NavigationCursor.Announce(BindingAvailability.NamedFailure(comps.targeting.AbilityHandle,
                        failure ?? Loc.T("binding.input_blocked")));
                    return;
                }
                // Native simulation is paused during friendly action resolution. Retain this
                // exact aim until it can be checked, rather than rejecting input or bypassing
                // the damage-warning confirmation with the native unchecked input queue.
                if (comps.targeting.IsTargetingFinalizeLocked)
                {
                    if (_queuedAim == null)
                    {
                        ModLog.Trace("[combat] Cast queued during action resolution");
                        _queuedAim = BindingPreview.CaptureAim();
                        NavigationCursor.Announce(Loc.T("binding.cast_queued"));
                    }
                    _confirm = true;
                    return;
                }
                if (!_fromHere && _armedAim == null && AssistedCast.TryOffer())
                {
                    _queuedAim = null;
                    return;
                }
                AssistedCast.Cancel();
                if (!comps.targeting.TargetIsValid)
                {
                    CancelPending();
                    ModLog.Trace("[combat] Invalid target");
                    NavigationCursor.Announce(BindingPreview.TargetFailure());
                    return;
                }
                // Require a completed native simulation for this aim before deciding it is safe.
                if (!BindingPreview.TryCastWarning(out string warning))
                {
                    if (_queuedAim != null) { _confirm = true; return; }
                    Disarm();
                    ModLog.Trace("[combat] Waiting for simulation");
                    NavigationCursor.Announce(Loc.T("binding.cast_updating"));
                    return;
                }
                _queuedAim = null;
                if (warning != null && (_armedAim == null || _armedWarning != warning))
                {
                    _armedAim = BindingPreview.CaptureAim();
                    ModLog.Trace("[combat] Awaiting damage confirmation");
                    _armedWarning = warning;
                    NavigationCursor.Announce(Loc.T(BindingPreview.Ready
                        ? "binding.cast_warning" : "binding.cast_warning_unavailable", new { warning }));
                    return;
                }
                Disarm();
                _attempted = true;
                comps.targeting.ForceClickNextUpdate = true;
            }
            catch (Exception e) { _scope = false; CancelPending(); Plugin.Log.LogError($"[navigation:aim] {e}"); }
        }

        [HarmonyPostfix, HarmonyPatch(typeof(TargetingSystem), "UpdateClickToPlayAbility")]
        private static void After(TargetingSystem.Components comps)
        {
            try
            {
                if (!_attempted) return;
                if (ModLog.Debugging) Plugin.Log.LogDebug($"[combat] Cast accepted={!comps.targeting.IsTargeting}");
                if (!comps.targeting.IsTargeting) NavigationCursor.Announce(Loc.T("nav.cast"));
                else NavigationCursor.Announce(BindingAvailability.NamedFailure(comps.targeting.AbilityHandle,
                    BindingAvailability.Failure(comps.targeting.AbilityHandle) ?? BindingPreview.TargetFailure()));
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
