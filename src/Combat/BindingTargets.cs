using InkboundAccess.Exploration;
using ShinyShoe;
using ShinyShoe.Ares;

namespace InkboundAccess.Combat
{
    internal static class BindingTargets
    {
        // Test this unit at its own position, rather than confusing eligibility with the
        // units inside the current aim. Native selection includes status and team filters,
        // bounce/spread rules, targeting radii, and the selected mutation's geometry.
        internal static bool CanAimAt(EntityHandle unit)
        {
            if (!NavigationCursor.Aiming) return false;
            var app = WorldModel.Application;
            var world = NavigationCursor.World;
            var units = world.GetUnitCombatDBRo();
            if (!units.GetUnits().Contains(unit) || units.GetIsDead(unit) || units.IsPreSpawned(unit)
                || units.GetIsDespawned(unit) || units.GetIsUnitSuspended(unit)
                || !UnitCombatDBHelper.GetUnitIsVisible(unit, units)) return false;
            var player = NavigationCursor.Player;
            var targeting = app.Targeting;
            var info = targeting.GetTargetInfo();
            var totems = world.GetTotemDBRo();
            if (!TotemHelper.TryGetCasterOrTotemEntityHandle(info, player, totems, out var caster) || caster.IsInvalid)
                return false;
            if (info.GetRangeMode().IsTotemTypeSupported() && info.TryGetCastFromTotemType(out var unused)
                && !TotemHelper.CanUseTotem(player, caster, totems, units, world.GetCombatZoneDBRo())) return false;
            var board = world.GetWorldBoardDBRo();
            var pointer = board.GetEntityPosition(unit);
            var effective = TargetSelector.FindTargetPosition(player, info, pointer, world, board, totems);
            if (!TargetSelector.IsValid(player, info, pointer, world)
                || !TargetSelector.IsValid(player, info, effective, world)) return false;
            var command = new WorldCommandPlayAbility(player, targeting.AbilityHandle, effective,
                TargetingSystem.FindTargetRotation(board.GetEntityPosition(caster), effective));
            if (!command.CheckPlayValidity(app.GetWorldClientRo().GetNavigationRo(), world, app.AssetLibrary)) return false;
            // A separate native state lets the same helper include secondary areas and
            // auras without modifying the live aim or retaining pooled components.
            var probe = new TargetingSystem.State { EntityHandle = player, TargetInfo = info };
            TargetingSystem.FindAndAddTargets(probe, effective, world, board);
            return probe.GetTargetUnitHandles().Contains(unit) || probe.GetTargetUnitsAffectedByAurasHandles().Contains(unit);
        }
    }
}
