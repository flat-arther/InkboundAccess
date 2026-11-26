using FixedPointy;
using InkboundAccess.Exploration;
using InkboundAccess.Localization;
using ShinyShoe.Ares;

namespace InkboundAccess.Combat
{
    /// <summary>
    /// Whether the aim cursor lies within the active binding's area. Shapes that follow the aim
    /// direction (lines, projectiles, cones) and units around the caster report reach; caster- or
    /// totem-centered auras report their aura; these still cast when the cursor is outside. Placed
    /// circles fail outside their range, so they play a distinct cue and leave speech to the native
    /// validity readout. Unit selection has no edge: the cursor is the aim point.
    /// </summary>
    internal static class BindingEdge
    {
        private enum State { None, Within, PastReach, TooClose, InsideAura, OutsideAura, InsideTotemAura, OutsideTotemAura, Placeable, TooFarToCast, TooCloseToCast }

        private static string _aim;
        private static State _sounded, _spoken;

        private static State Current()
        {
            var info = WorldModel.Application.Targeting.GetTargetInfo();
            if (info == null) return State.None;
            double min = info.GetRangeRo().GetMinRange().ToFloat(), max = info.GetRangeRo().GetMaxRange().ToFloat();
            double width = info.GetWidth().ToFloat();
            double distance = (NavigationCursor.Position - NavigationCursor.CastingOrigin).GetMagnitude().ToFloat();
            switch (info.GetRangeMode())
            {
                case RangeMode.Cone when width >= 360:
                    // A full circle around the caster; a minimum range leaves a gap in the middle.
                    return distance > max || distance < min ? State.OutsideAura : State.InsideAura;
                case RangeMode.Cone:
                case RangeMode.DirectUnit:
                case RangeMode.StraightLine:
                case RangeMode.StraightLineVariableRange:
                case RangeMode.RuhnstoneStraightLineTargetLimit:
                case RangeMode.SkillShot:
                case RangeMode.Bounce_PlayerOnly:
                case RangeMode.Spread_PlayerOnly:
                    return distance > max ? State.PastReach : distance < min ? State.TooClose : State.Within;
                case RangeMode.RadialDistance:
                    // Native validity rejects the raw cursor outside min..max of the casting origin.
                    return distance > max ? State.TooFarToCast : distance < min ? State.TooCloseToCast : State.Placeable;
                case RangeMode.ScaledRadialDistance when max <= 0:
                    return distance > width ? State.OutsideAura : State.InsideAura;
                case RangeMode.TotemRadialDistance:
                    return distance > width / 2 ? State.OutsideTotemAura : State.InsideTotemAura;
                default: return State.None;
            }
        }

        private static bool Outside(State state) => state == State.PastReach || state == State.TooClose
            || state == State.OutsideAura || state == State.OutsideTotemAura || CannotCast(state);

        private static bool CannotCast(State state) => state == State.TooFarToCast || state == State.TooCloseToCast;

        private static string Key(State state)
        {
            switch (state)
            {
                case State.Within: return "binding.edge.within_reach";
                case State.PastReach: return "binding.edge.past_reach";
                case State.TooClose: return "binding.edge.too_close";
                case State.InsideAura: return "binding.edge.inside_aura";
                case State.OutsideAura: return "binding.edge.outside_aura";
                case State.InsideTotemAura: return "binding.edge.inside_totem_aura";
                case State.OutsideTotemAura: return "binding.edge.outside_totem_aura";
                default: return null;
            }
        }

        // A new binding (or dynamic stage) silently takes the current state as its baseline.
        private static State Sync()
        {
            if (!NavigationCursor.Aiming) { _aim = null; _sounded = _spoken = State.None; return State.None; }
            var targeting = WorldModel.Application.Targeting;
            string aim = targeting.AbilityHandle + ":" + targeting.AbilityId + ":" + targeting.CurrentTargetInfoIsMutated + ":"
                + NavigationCursor.World.GetUnitCombatDBRo().GetDynamicTargetingIndex(NavigationCursor.Player);
            var state = Current();
            if (aim != _aim) { _aim = aim; _sounded = _spoken = state; }
            return state;
        }

        /// <summary>Plays the edge cue as soon as the cursor (or its casting origin) crosses an edge.</summary>
        internal static void UpdateSound()
        {
            var state = Sync();
            if (state == _sounded) return;
            bool wasOutside = Outside(_sounded), outside = Outside(state);
            _sounded = state;
            if (state == State.None || wasOutside == outside) return;
            Plugin.Audio?.Play(!outside ? "InBinding" : CannotCast(state) ? "OutOfBindingRange" : "OutOfBinding");
        }

        /// <summary>
        /// Speech for the settled cursor: announced once per change. A position repeat restates
        /// an outside state so the player can check it on demand.
        /// </summary>
        internal static string Readout(bool repeat)
        {
            var state = Sync();
            bool changed = state != _spoken && (Outside(state) || Outside(_spoken));
            _spoken = state;
            string key = changed || (repeat && Outside(state)) ? Key(state) : null;
            return key == null ? null : Loc.T(key);
        }
    }
}
