using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using ShinyShoe;

namespace InkboundAccess.Screens
{
    /// <summary>Keep queued native submits usable while a prepared draft's intro plays.</summary>
    [HarmonyPatch]
    internal static class DraftInput
    {
        [HarmonyTranspiler, HarmonyPatch(typeof(UpgradeDraftScreenVisual), nameof(UpgradeDraftScreenVisual.ApplyScreenInput))]
        private static IEnumerable<CodeInstruction> Draft(IEnumerable<CodeInstruction> instructions) =>
            ReplaceVideoGate(instructions, typeof(UpgradeDraftScreenVisual));

        [HarmonyTranspiler, HarmonyPatch(typeof(SwapScreenVisual), nameof(SwapScreenVisual.ApplyScreenInput))]
        private static IEnumerable<CodeInstruction> Swap(IEnumerable<CodeInstruction> instructions) =>
            ReplaceVideoGate(instructions, typeof(SwapScreenVisual));

        private static IEnumerable<CodeInstruction> ReplaceVideoGate(IEnumerable<CodeInstruction> instructions, Type visual)
        {
            var code = instructions.ToList();
            MethodInfo playing = AccessTools.PropertyGetter(visual, nameof(UpgradeDraftScreenVisual.IsVideoPlaying));
            MethodInfo outro = AccessTools.PropertyGetter(visual, nameof(UpgradeDraftScreenVisual.IsOutroVideoPlaying));
            // Change only this method's playback check. The getters and video playback stay intact.
            // Native opening/timer checks are retired by Prepare; transaction and modal locks remain.
            if (playing == null || outro == null || code.Count(i => i.Calls(playing)) != 1)
            {
                Plugin.Log.LogError($"[DraftInput] Expected one video input gate on {visual.Name}; leaving native input unchanged");
                return code;
            }
            foreach (var instruction in code)
                if (instruction.Calls(playing)) instruction.operand = outro;
            return code;
        }
    }
}
