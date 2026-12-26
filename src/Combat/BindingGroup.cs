using System.Collections.Generic;
using System.Linq;
using FixedPointy;
using InkboundAccess.Exploration;
using ShinyShoe;
using ShinyShoe.Ares;

namespace InkboundAccess.Combat
{
    internal sealed class BindingGroup
    {
        internal int[] Members;
        internal FixVec2 Pointer;

        internal static List<BindingGroup> Find()
        {
            var result = new List<BindingGroup>();
            var world = NavigationCursor.World;
            var player = NavigationCursor.Player;
            var units = world.GetUnitCombatDBRo();
            var board = world.GetWorldBoardDBRo();
            var zone = units.GetCombatZoneEntityHandle(player);
            var origin = NavigationCursor.CastingOrigin;
            var info = WorldModel.Application.Targeting.GetTargetInfo();
            var probe = new TargetingSystem.State { EntityHandle = player, TargetInfo = info };
            var eligible = new HashSet<int>();
            var discs = new List<GroupAim.Disc>();
            foreach (var unit in units.GetUnits().OrderBy(u => u.Handle))
            {
                if (units.GetCombatZoneEntityHandle(unit) != zone || !board.GetHasEntity(unit)
                    || units.GetIsDead(unit) || units.IsPreSpawned(unit) || units.GetIsDespawned(unit)
                    || units.GetIsUnitSuspended(unit) || !UnitCombatDBHelper.GetUnitIsVisible(unit, units)
                    || !BindingTargets.ActionReaches(unit)) continue;
                var delta = board.GetEntityPosition(unit) - origin;
                eligible.Add(unit.Handle);
                discs.Add(new GroupAim.Disc(delta.X.ToFloat(), delta.Y.ToFloat(), units.GetTargetingRadius(unit).ToFloat()));
            }
            if (eligible.Count == 0) return result;

            var visited = new HashSet<FixVec2>();
            void TryPoint(double x, double y)
            {
                if (result.Count == 1 && result[0].Members.Length == eligible.Count) return;
                var pointer = origin + new FixVec2(((float)x).ToFix(), ((float)y).ToFix());
                if (!visited.Add(pointer) || !BindingTargets.Probe(probe, pointer)) return;
                var hits = probe.TargetUnitHandles;
                hits.RemoveWhere(unit => !eligible.Contains(unit.Handle));
                if (hits.Count == 0) return;
                // Keep a lone target unless a larger group includes it.
                foreach (var group in result)
                    if (hits.Count <= group.Members.Length && hits.All(h => System.Array.BinarySearch(group.Members, h.Handle) >= 0)) return;
                result.RemoveAll(group => group.Members.All(id => hits.Contains(new EntityHandle(id))));
                result.Add(new BindingGroup { Pointer = pointer, Members = hits.Select(h => h.Handle).OrderBy(id => id).ToArray() });
            }

            foreach (var u in discs) TryPoint(u.X, u.Y);
            TryPoint(0, 0);
            double min = info.GetRangeRo().GetMinRange().ToFloat(), max = info.GetRangeRo().GetMaxRange().ToFloat();
            double width = info.GetWidth().ToFloat();
            switch (info.GetRangeMode())
            {
                case RangeMode.RadialDistance:
                case RangeMode.ScaledRadialDistance when max > 0:
                    GroupAim.Circles(discs, min, max, info.GetRangeMode() == RangeMode.RadialDistance ? width / 2 : width, TryPoint);
                    break;
                case RangeMode.Cone when width < 360:
                case RangeMode.StraightLine:
                case RangeMode.StraightLineVariableRange:
                case RangeMode.SkillShot:
                case RangeMode.RuhnstoneStraightLineTargetLimit:
                    GroupAim.Directions(discs, min, max, width, info.GetRangeMode() == RangeMode.Cone, TryPoint);
                    break;
            }
            return result.OrderByDescending(g => g.Members.Length).ThenBy(g => (g.Pointer - origin).GetMagnitude().ToFloat()).ToList();
        }
    }
}
