using InkboundAccess.Exploration;
using ShinyShoe;
using ShinyShoe.Ares;

namespace InkboundAccess.Combat
{
    internal static class BindingTargets
    {
        /// <summary>
        /// Whether any of the aimed binding's actions can apply to this unit. Native targeting selects
        /// the binding's whole team alignment, but CombatEngineHelper.AddToActionStack only runs an
        /// action whose unlock status the caster has, on units of the action's own alignment (or on
        /// the caster for self-only actions). Psychic Pulse targets everyone, while its ally actions
        /// stay locked until upgraded.
        /// </summary>
        internal static bool ActionReaches(EntityHandle unit)
        {
            var app = WorldModel.Application;
            var world = NavigationCursor.World;
            var player = NavigationCursor.Player;
            if (!AbilityDBHelper.TryGetAbilityInUse(player, app.Targeting.AbilityHandle, world.GetAbilityDBRo(), app.AssetLibrary, out var data))
                return true;
            var secondary = app.Targeting.GetTargetInfo()?.SecondaryTargetAbility;
            return Reaches(data.GetActionDataWrappers(), unit, world, player)
                || (secondary != null && Reaches(secondary.GetActionDataWrappers(), unit, world, player));
        }

        private static bool Reaches(System.Collections.Generic.IReadOnlyList<ShinyShoe.Ares.SharedSOs.ActionDataWrapper> wrappers,
            EntityHandle unit, WorldState.IReadonly world, EntityHandle caster)
        {
            // Bindings without action wrappers apply their effects another way; keep native targeting.
            if (wrappers == null || wrappers.Count == 0) return true;
            var units = world.GetUnitCombatDBRo();
            var statuses = world.GetStatusEffectDBRo();
            var alignment = TeamAlignmentHelper.GetTeamAlignment(units.GetTeam(caster), units.GetTeam(unit));
            foreach (var wrapper in wrappers)
            {
                var unlock = wrapper.GetUnlockedByStatusEffect();
                if (wrapper.GetAction() == null
                    || (unlock != null && !statuses.TryFindStatusEffectInstanceHandle(caster, unlock.Guid, out _))) continue;
                if (wrapper.GetSelfOnly() ? unit == caster : (wrapper.GetTeamAlignment() & alignment) != 0) return true;
            }
            return false;
        }

        internal enum Reach { None, Target, AuraOnly }

        // Test this unit at its own position, rather than confusing eligibility with the
        // units inside the current aim. Native selection includes status and team filters,
        // bounce/spread rules, targeting radii, and the selected mutation's geometry.
        // AuraOnly: the unit is only inside a moved totem's aura highlight, which the cast never
        // applies (see BindingPreview.TargetResults).
        internal static Reach CanAimAt(EntityHandle unit)
        {
            if (!NavigationCursor.Aiming) return Reach.None;
            var app = WorldModel.Application;
            var world = NavigationCursor.World;
            var units = world.GetUnitCombatDBRo();
            if (!units.GetUnits().Contains(unit) || units.GetIsDead(unit) || units.IsPreSpawned(unit)
                || units.GetIsDespawned(unit) || units.GetIsUnitSuspended(unit)
                || !UnitCombatDBHelper.GetUnitIsVisible(unit, units)) return Reach.None;
            var player = NavigationCursor.Player;
            var targeting = app.Targeting;
            var info = targeting.GetTargetInfo();
            var totems = world.GetTotemDBRo();
            if (!TotemHelper.TryGetCasterOrTotemEntityHandle(info, player, totems, out var caster) || caster.IsInvalid)
                return Reach.None;
            if (info.GetRangeMode().IsTotemTypeSupported() && info.TryGetCastFromTotemType(out var unused)
                && !TotemHelper.CanUseTotem(player, caster, totems, units, world.GetCombatZoneDBRo())) return Reach.None;
            var board = world.GetWorldBoardDBRo();
            var pointer = board.GetEntityPosition(unit);
            var effective = TargetSelector.FindTargetPosition(player, info, pointer, world, board, totems);
            if (!TargetSelector.IsValid(player, info, pointer, world)
                || !TargetSelector.IsValid(player, info, effective, world)) return Reach.None;
            var command = new WorldCommandPlayAbility(player, targeting.AbilityHandle, effective,
                TargetingSystem.FindTargetRotation(board.GetEntityPosition(caster), effective));
            if (!command.CheckPlayValidity(app.GetWorldClientRo().GetNavigationRo(), world, app.AssetLibrary)) return Reach.None;
            // A separate native state lets the same helper include secondary areas and
            // auras without modifying the live aim or retaining pooled components.
            var probe = new TargetingSystem.State { EntityHandle = player, TargetInfo = info };
            TargetingSystem.FindAndAddTargets(probe, effective, world, board);
            if (probe.GetTargetUnitHandles().Contains(unit)) return ActionReaches(unit) ? Reach.Target : Reach.None;
            return probe.GetTargetUnitsAffectedByAurasHandles().Contains(unit) ? Reach.AuraOnly : Reach.None;
        }
    }
}
