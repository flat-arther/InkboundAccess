using System;
using FixedPointy;
using HarmonyLib;
using ShinyShoe.Ares;
using Data = ShinyShoe.Ares.SharedSOs;

namespace InkboundAccess.Combat
{
    // CollectDamage supplies only worldStateRo. The native direct-attack multiplier
    // unnecessarily requires worldState, so intent and description estimates lose
    // party/challenge scaling. Correct that stage before native rounding/reductions.
    [HarmonyPatch(typeof(DamageHelper), "CalculateDirectAttackMultiplier")]
    internal static class EnemyDirectAttackPreview
    {
        [HarmonyPostfix]
        private static void Postfix(DamageHelper.Params parameters, Data.GlobalGameData globalGameData,
            UnitCombatDB.IReadonly unitCombatDbRo, ref DamageBreakdown __result)
        {
            try { Correct(parameters, globalGameData, unitCombatDbRo, ref __result); }
            catch (Exception error) { Plugin.Log.LogError($"[incoming:direct-preview] {error}"); }
        }

        // This helper reads a copied struct; its fields are not Harmony injections.
#pragma warning disable Harmony003
        internal static void Correct(DamageHelper.Params parameters, Data.GlobalGameData globalGameData,
            UnitCombatDB.IReadonly unitCombatDbRo, ref DamageBreakdown result)
        {
            // Actual resolution/simulation already uses the native multiplier.
            if (parameters.worldState != null || parameters.worldStateRo == null || globalGameData == null
                || parameters.assetLibrary == null || !result.HasOwner || parameters.abilityData == null
                || !unitCombatDbRo.GetTeam(parameters.ownerEntityHandle).HasFlag(Team.Enemy)) return;
            var mode = parameters.abilityData.GetTargetInfo().GetRangeMode();
            if (mode != RangeMode.DirectUnit && mode != RangeMode.DirectUnitIgnoreRange) return;

            var generation = parameters.worldStateRo.GetWorldGenerationDBRo();
            int rank = generation.GetRunDifficultyLevel();
            int players = unitCombatDbRo.GetNumFriendlyPlayersInCombatZone(
                unitCombatDbRo.GetCombatZoneEntityHandle(parameters.ownerEntityHandle));
            int multiplier = (int)FixMath.Round(DifficultyHelper.GetEnemyDirectAttackMultiplier(
                parameters.assetLibrary, rank, generation.GetChallengeRunDataGuid(), players) * 100);
            result.RunDifficultyLevel = rank;
            result.IsRanked = generation.GetIsRankedRun();
            result.NumFriendlyPlayers = players;
            result.DirectAttackMultiplier = multiplier;
        }
#pragma warning restore Harmony003
    }
}
