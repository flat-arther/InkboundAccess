using System;
using HarmonyLib;
using InkboundAccess.Localization;
using InkboundAccess.Screens;
using ShinyShoe;
using ShinyShoe.Ares;
using ShinyShoe.SharedDataLoader;
using Data = ShinyShoe.Ares.SharedSOs;

namespace InkboundAccess.Combat
{
    // Shared by actual event capture and predicted-world readouts. Retain only IDs
    // and counters, never native world objects or pooled callback components.
    internal static class UnitNames
    {
        private static readonly EnemyIdentityNumbers Numbers = new EnemyIdentityNumbers();
        private static string _stage;

        internal static string Get(EntityHandle entity, WorldState.IReadonly world, AssetLibrary library,
            string unknownKey = "log.unknown")
        {
            var units = world.GetUnitCombatDBRo();
            if (!units.GetHasEntity(entity)) return Loc.T(unknownKey);
            string stage = world.GetWorldGenerationDBRo().GetStageGuid();
            if (_stage != stage) { Reset(); _stage = stage; }
            Data.UnitData data = null;
            if (world.GetScriptableObjectDBRo().TryGetGuid(entity, out string guid))
                library.TryGetData<Data.UnitData>(guid, out data, false);
            string name = units.GetDisplayName(entity);
            if (string.IsNullOrWhiteSpace(name)) name = GameText.Key(data?.NameKey);
            if (string.IsNullOrWhiteSpace(name)) name = Loc.T(unknownKey);
            if (units.GetTeam(entity).HasFlag(Team.Enemy) && data?.IsGroundGunk != true
                && !world.GetRespawnOrbDBRo().GetHasEntity(entity))
                return Loc.T("unit.enemy_identity", new { name, id = Numbers.Get(entity.Handle, TextUtil.StripRichText(name)) });
            return name;
        }

        internal static void Reset() => Numbers.Clear();

        [HarmonyPatch(typeof(EventOrchestrationSystem), "ExecuteWorldStateChange")]
        private static class LifecyclePatch
        {
            [HarmonyPostfix]
            private static void Postfix(WorldStateChange worldStateChange)
            {
                try
                {
                    // Keep identities through final damage/death and victory cleanup.
                    if (worldStateChange is WorldStateChangeCombatFinishedEndSequence
                        || worldStateChange is WorldStateChangeCombatFinishedDefeatUIStart
                        || worldStateChange is WorldStateChangeStageChanged) Reset();
                }
                catch (Exception e) { Plugin.Log.LogError("[unit-names:lifecycle] " + e); }
            }
        }
    }
}
