using InkboundAccess.Exploration;
using ShinyShoe;
using ShinyShoe.Ares;

namespace InkboundAccess.Combat
{
    internal static class BindingTargets
    {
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
            if (probe.GetTargetUnitHandles().Contains(unit)) return Reach.Target;
            return probe.GetTargetUnitsAffectedByAurasHandles().Contains(unit) ? Reach.AuraOnly : Reach.None;
        }
    }
}
