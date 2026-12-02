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
        internal static string Get(EntityHandle entity, WorldState.IReadonly world, AssetLibrary library,
            string unknownKey = "log.unknown")
        {
            var units = world.GetUnitCombatDBRo();
            if (!units.GetHasEntity(entity)) return Loc.T(unknownKey);
            Data.UnitData data = null;
            if (world.GetScriptableObjectDBRo().TryGetGuid(entity, out string guid))
                library.TryGetData<Data.UnitData>(guid, out data, false);
            string name = units.GetDisplayName(entity);
            if (string.IsNullOrWhiteSpace(name)) name = GameText.Key(data?.NameKey);
            if (string.IsNullOrWhiteSpace(name)) name = Loc.T(unknownKey);
            // Revival orbs carry their player's name and identity, not a second object.
            if (world.GetRespawnOrbDBRo().GetHasEntity(entity)) return name;
            return IdentityNames.Unit(entity, name, world);
        }

        internal static void Reset() => IdentityNames.ResetUnits();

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
