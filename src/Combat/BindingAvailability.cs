using InkboundAccess.Exploration;
using InkboundAccess.Localization;
using InkboundAccess.Screens;
using ShinyShoe;
using ShinyShoe.SharedDataLoader;
using ShinyShoe.Ares;
using ShinyShoe.Ares.WorldHandle;

namespace InkboundAccess.Combat
{
    internal static class BindingAvailability
    {
        // Null means playable. Keep resource decisions in the native helper (discounts and god mode included).
        internal static string ResourceFailure(WorldState.IReadonly world, EntityHandle player,
            Handle<AbilityInUse> ability, AssetLibrary assets)
        {
            var abilities = world.GetAbilityDBRo();
            if (!AbilityDBHelper.TryGetAbilityInUse(player, ability, abilities, assets, out var data))
                return Loc.T("nav.no_ability");
            var units = world.GetUnitCombatDBRo();
            var resources = world.GetUnitResourceDBRo();
            if (UnitResourceDBHelper.CanPlayAbility(data, ability, abilities, resources, units, player, out var costs))
                return null;
            int turns = abilities.GetAbilityCooldownTurnCount(player, ability);
            if (turns != 0)
                return Loc.T(turns == 1 ? "binding.cooldown_one" : "binding.cooldown", new { turns });
            foreach (var cost in costs)
            {
                if (resources.CanPayResourceCost(player, cost.ResourceType, cost.Amount)) continue;
                if (cost.ResourceType == ResourceType.ManaPoints)
                    return Loc.T("binding.not_enough_will", new
                    {
                        needed = cost.Amount, available = resources.GetResourceCount(player, cost.ResourceType),
                    });
            }
            return Loc.T("binding.resources_missing");
        }

        internal static string Failure(Handle<AbilityInUse> ability)
        {
            var world = NavigationCursor.World;
            var player = NavigationCursor.Player;
            var app = WorldModel.Application;
            var units = world.GetUnitCombatDBRo();
            if (!NavigationCursor.InCombat) return Loc.T("binding.not_in_combat");
            if (units.GetIsDead(player)) return Loc.T("binding.dead");
            if (units.GetHasEndedTurnState(player)) return Loc.T("binding.turn_ended");
            if (WorldEngineHelper.GetTurnPhase(world, player) != TurnPhase.PlayerTurn)
                return Loc.T("binding.not_your_turn");
            if (app.Targeting.CinematicIsPlaying) return Loc.T("binding.cinematic");
            if (!NavigationCursor.Active || app.GamepadUIContextSystem.Mode.BlocksWorldInputs())
                return Loc.T("binding.input_blocked");
            // Finalize locks also cover teammates resolving bindings. Native controls still
            // allow selection/aiming then; only execution and simulation must wait.
            if (app.Targeting.IsTargetingBeginLocked)
                return Loc.T("binding.action_locked");
            return ResourceFailure(world, player, ability, app.AssetLibrary);
        }

        internal static string NamedFailure(Handle<AbilityInUse> ability, string reason)
        {
            var app = WorldModel.Application;
            if (!AbilityDBHelper.TryGetAbilityInUse(NavigationCursor.Player, ability,
                NavigationCursor.World.GetAbilityDBRo(), app.AssetLibrary, out var data)) return reason;
            GameText.Localization = app.GetLocalizationRo();
            return Loc.T("binding.unavailable", new { name = GameText.Key(data.NameKey), reason });
        }
    }
}
