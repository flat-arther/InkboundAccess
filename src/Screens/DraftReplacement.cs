using System;
using System.Linq;
using HarmonyLib;
using ShinyShoe;

namespace InkboundAccess.Screens
{
    /// <summary>Live native eligibility for the binding selected for replacement.</summary>
    [HarmonyPatch]
    internal static class DraftReplacement
    {
        private static ShinyShoe.UpgradeDraftScreen _source;
        private static DraftReadContext _context;

        internal static bool CanReplace(int slot) => _source?.chosenAbilityForDraft != null && _context != null
            && Enumerable.Contains(_context.abilityDraftDbRo.GetAllowedLocationIndicesForAbilityUnlockDraft(
                _context.networkRo.LocalEntityHandleInWorld, _source.pendingChooseAbilityInteractable,
                _source.chosenAbilityForDraft.Guid), slot);

        [HarmonyPostfix, HarmonyPatch(typeof(ShinyShoe.UpgradeDraftScreen), "OnAbilitySelected")]
        private static void Selected(ShinyShoe.UpgradeDraftScreen __instance, ShinyShoe.UpgradeDraftScreen.Components comps)
        {
            try { _source = __instance; _context = DraftReadContext.Capture(comps); }
            catch (Exception error) { _source = null; _context = null; Plugin.Log.LogError($"[draft-replacement] {error}"); }
        }

        [HarmonyPostfix, HarmonyPatch(typeof(UpgradeDraftScreenVisual), nameof(UpgradeDraftScreenVisual.OnDestroyInternal))]
        private static void Destroyed(UpgradeDraftScreenVisual __instance)
        {
            try
            {
                if (_source?.GetVisualSpecific() != __instance) return;
                _source = null; _context = null;
            }
            catch (Exception error) { Plugin.Log.LogError($"[draft-replacement] {error}"); }
        }
    }
}
