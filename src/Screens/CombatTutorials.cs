using InkboundAccess.Buffers;
using InkboundAccess.Combat;
using InkboundAccess.Exploration;
using ShinyShoe;
using ShinyShoe.Ares;
using Data = ShinyShoe.Ares.SharedSOs;

namespace InkboundAccess.Screens
{
    // Observe authoritative local combat state; never move the character or advance the simulation.
    internal static class CombatTutorials
    {
        private static float _nextPoll;

        internal static void Observe(WorldState.IReadonly world, EntityHandle player)
        {
            if (UnityEngine.Time.unscaledTime < _nextPoll) return;
            _nextPoll = UnityEngine.Time.unscaledTime + .1f;
            var units = world.GetUnitCombatDBRo();
            var arena = units.GetCombatZoneEntityHandle(player);
            if (!arena.IsValid || units.GetIsDead(player)
                || WorldEngineHelper.GetTurnPhase(world, player) != TurnPhase.PlayerTurn
                || units.GetHasEndedTurnState(player)) return;
            var app = WorldModel.Application;
            if (TutorialExplanations.Needs("cooprevival") && IsCooperativeCombat(world, player))
                TutorialExplanations.Queue("cooprevival");
            var library = app.AssetLibrary;
            var scripts = world.GetScriptableObjectDBRo();
            if (TutorialExplanations.Needs("creepingblight"))
                foreach (var unit in units.GetUnitsInCombatZone(arena))
                    if (!units.GetIsDead(unit) && !units.GetIsDespawned(unit) && !units.IsPreSpawned(unit)
                        && !units.GetIsUnitSuspended(unit) && scripts.TryGetGuid(unit, out var id)
                        && library.TryGetData<Data.UnitData>(id, out var data, false) && data.IsCombatZoneBlight)
                    { TutorialExplanations.Queue("creepingblight"); break; }

            if (TutorialExplanations.Needs("groundeffects") || TutorialExplanations.Needs("teamattacks"))
                foreach (var zone in ThreatZones.Collect(world, player))
                {
                    if (zone.Ground && !zone.Unit.IsCombatZoneBlight && ThreatZones.Covers(zone, world, player,
                        world.GetWorldBoardDBRo().GetEntityPosition(player))) TutorialExplanations.Queue("groundeffects");
                    if (zone.TeamWide && TeamThreats.Affects(zone, player, world, out var independent))
                        TutorialExplanations.Queue("teamattacks");
                }
            if (TutorialExplanations.Needs("reinforcements") && IncomingSpawns.Count(world, player) > 0)
                TutorialExplanations.Queue("reinforcements");
            if (TutorialExplanations.Needs("auras"))
                foreach (var aura in AuraZones.Collect(world, player))
                    if (AuraZones.Affects(aura, player, world)) { TutorialExplanations.Queue("auras"); break; }
            if (TutorialExplanations.Needs("shields")
                && UnitCombatDBHelper.GetHpEnergyShieldStats(player, units).energyShield > 0)
                TutorialExplanations.Queue("shields");
            if (TutorialExplanations.Needs("crit"))
                foreach (var ability in world.GetAbilityDBRo().GetAllAbilitiesInUse(player))
                    if (world.GetAbilityDBRo().TryGetAbilityInUseWillCrit(player, ability, out var ready) && ready)
                    { TutorialExplanations.Queue("crit"); break; }
            if (TutorialExplanations.Needs("consumables"))
                foreach (var slot in world.GetInventoryDBRo().GetInventoryStates(player, InventoryLocationType.Paperdoll))
                {
                    var item = world.GetInventoryDBRo().GetItemEntityHandle(player, slot);
                    if (item.IsValid && scripts.TryGetGuid(item, out var id)
                        && library.TryGetData<Data.EquipmentData>(id, out var data, false) && data.EquipmentType == EquipmentType.Usable)
                    { TutorialExplanations.Queue("consumables"); break; }
                }
            if (TutorialExplanations.Needs("statuseffects"))
            {
                if (HasVisibleStatus(player, player, world)) TutorialExplanations.Queue("statuseffects");
                else if (Scanner.SelectedId is int selected && selected >= 0)
                {
                    var target = new EntityHandle(selected);
                    if (units.GetHasEntity(target) && units.GetCombatZoneEntityHandle(target) == arena
                        && !units.GetIsDead(target) && !units.IsPreSpawned(target)
                        && !units.GetIsDespawned(target) && !units.GetIsUnitSuspended(target)
                        && app.AppViewersDB.TryGetViewer<IDataViewerEntityGeneral>(target, out var viewer)
                        && WorldModel.IsVisible(viewer) && HasVisibleStatus(target, player, world))
                        TutorialExplanations.Queue("statuseffects");
                }
            }
        }

        internal static bool IsCooperativeCombat(WorldState.IReadonly world, EntityHandle player)
        {
            var units = world.GetUnitCombatDBRo();
            var arena = units.GetCombatZoneEntityHandle(player);
            if (!arena.IsValid) return false;
            int players = 0;
            foreach (var unit in units.GetUnitsInCombatZoneIncludingDead(arena, Team.Friendly))
                if (!units.GetIsDespawned(unit) && world.GetPlayerPropertyDBRo().GetHasEntity(unit) && ++players > 1) return true;
            return false;
        }

        private static bool HasVisibleStatus(EntityHandle owner, EntityHandle player, WorldState.IReadonly world)
        {
            foreach (var state in world.GetStatusEffectDBRo().GetStatusEffects(owner))
                if (state.Stacks > 0 && WorldModel.Application.AssetLibrary.TryGetData<Data.StatusEffectData>(state.StatusDataId,
                    out var data, false) && data.GetVisualizeInUILocation() != VisualizeInUILocation.ClassPassiveHudIcon
                    && GameBufferSources.StatusVisible(data.GetVisualizeInUILocation(), owner == player, state.SourceUnitEntityHandle == player))
                    return true;
            return false;
        }
    }
}
