using System;
using System.Linq;
using FixedPointy;
using InkboundAccess.Exploration;
using InkboundAccess.Localization;
using InkboundAccess.Screens;
using ShinyShoe;
using ShinyShoe.Ares;
using Point = InkboundAccess.Exploration.ZoneBoundary.Point;
using Cursor = InkboundAccess.Exploration.NavigationCursor;

namespace InkboundAccess.Combat
{
    // An accepted offer owns only the walk. Casting always requires separate input.
    internal sealed class AssistedCast
    {
        private static AssistedCast _offer;
        private readonly BindingAim _aim = new BindingAim(WorldModel.Application.Targeting, Cursor.World);
        private readonly int _revision = Cursor.CursorRevision;
        private readonly int? _target = Cursor.AimTargetId;
        private readonly FixVec2 _pointer = Cursor.Position;
        private readonly FixVec2 _anchor = Cursor.World.GetUnitCombatDBRo().GetLastWorldPositionInCombat(Cursor.Player);
        private readonly FixVec2 _destination;
        private readonly Fix _reach;
        private readonly Fix _radius;
        private readonly string _speech;

        private AssistedCast(FixVec2 destination, Fix reach, Fix radius, string speech)
        {
            _destination = destination;
            _reach = reach;
            _radius = radius;
            _speech = speech;
        }

        internal static void Cancel()
        {
            _offer = null;
            if (ScannerMovement.MovingToCast) ScannerMovement.Clear();
        }

        private bool Current(bool moving)
        {
            if (!Cursor.Active || !Cursor.Aiming || Cursor.CursorRevision != _revision
                || Cursor.Position != _pointer || Cursor.AimTargetId != _target) return false;
            var app = WorldModel.Application;
            var world = Cursor.World;
            var player = Cursor.Player;
            WorldEngineHelper.CalculateMaxMovementRadiusForPlayer(player, world.GetUnitCombatDBRo(), out var radius, out _);
            if (radius != _radius || !_aim.Matches(app.Targeting, world, moving: moving)
                || _anchor != world.GetUnitCombatDBRo().GetLastWorldPositionInCombat(player)
                || WorldEngineHelper.GetTurnPhase(world, player) != TurnPhase.PlayerTurn
                || world.GetUnitCombatDBRo().GetHasEndedTurnState(player)) return false;
            if (!_target.HasValue) return true;
            var handle = new EntityHandle(_target.Value);
            var board = world.GetWorldBoardDBRo();
            var units = world.GetUnitCombatDBRo();
            return board.GetHasEntity(handle) && units.GetHasEntity(handle) && !units.GetIsDead(handle)
                && !units.GetIsDespawned(handle) && board.GetEntityPosition(handle) == _pointer;
        }

        private static Point PointAt(FixVec2 p) => new Point(p.X.ToFloat(), p.Y.ToFloat());

        private static string Risk(FixVec2 position, WorldState copy, HazardField field, HazardNavigation nav)
        {
            var world = Cursor.World;
            var player = Cursor.Player;
            var origin = PointAt(position);
            // Use all threats for escape guidance, but only damaging ground for cast warnings.
            bool trapped = field.Contains(origin) && !field.TryClosestClear(origin, 15,
                p => nav.AllowedAfterCommit(p, origin) && nav.Link(origin, p), out _);
            copy.GetWorldBoardDB().SetEntityPosition(player, position);
            var warnings = new System.Collections.Generic.List<Message>();
            foreach (var zone in ThreatZones.Collect(world, player))
            {
                if (!zone.Ground || !ThreatZones.Covers(zone, world, player, position)) continue;
                int amount = CursorZones.EstimateDamage(zone.Intent, copy, player);
                if (amount > 0) warnings.Add(Message.Localized(Loc.Table, "assist.damage", new {
                    name = IncomingThreats.SourceName(zone.Owner, world), amount }));
            }
            if (trapped) warnings.Add(Message.Raw(Loc.T("assist.trapped")));
            return Message.Join("\n", warnings.ToArray()).Resolve();
        }

        private static Message MoveHint() =>
            Message.Raw(Loc.T("assist.confirm", new { move = TutorialText.Binding("WorldConfirm") }));

        private static Message CastHereHint(bool valid, bool hasTargets) =>
            Message.Raw(valid && hasTargets ? Loc.T("assist.here", new { here = TutorialText.Binding("CastFromHere") }) : null);

        private static TargetingSystem.State NewProbe() => new TargetingSystem.State
        {
            EntityHandle = Cursor.Player, TargetInfo = WorldModel.Application.Targeting.GetTargetInfo()
        };

        // Native selection includes secondary hits. Aura-only highlights are a separate collection.
        private static bool HasTargets(TargetingSystem.State probe)
        {
            var world = Cursor.World;
            var units = world.GetUnitCombatDBRo();
            var assets = WorldModel.Application.AssetLibrary;
            return probe.TargetUnitHandles.Any(unit => units.GetHasEntity(unit) && !units.GetIsDead(unit)
                && !units.IsPreSpawned(unit) && !units.GetIsDespawned(unit) && !units.GetIsUnitSuspended(unit)
                && UnitCombatDBHelper.GetUnitIsVisible(unit, units)
                && !BlightHelper.IsGroundGunk(unit, world, assets) && BindingTargets.ActionReaches(unit));
        }

        private static Message TargetReadout(bool hasTargets) =>
            Message.Raw(hasTargets ? null : Loc.T("assist.empty"));

        private static Fix Reach()
        {
            var targeting = WorldModel.Application.Targeting;
            var info = targeting.GetTargetInfo();
            if (info == null || !TotemHelper.TryGetCasterOrTotemEntityHandle(info, Cursor.Player,
                Cursor.World.GetTotemDBRo(), out var caster) || caster != Cursor.Player) return Fix.Zero;
            var max = info.GetRangeRo().GetMaxRange();
            switch (info.GetRangeMode())
            {
                case RangeMode.SelectUnit:
                    return info.GetDoesIgnoreRange() || targeting.TargetIsValid ? Fix.Zero : max;
                case RangeMode.RadialDistance:
                case RangeMode.Cone:
                case RangeMode.DirectUnit:
                case RangeMode.StraightLine:
                case RangeMode.StraightLineVariableRange:
                case RangeMode.RuhnstoneStraightLineTargetLimit:
                case RangeMode.SkillShot:
                case RangeMode.Bounce_PlayerOnly:
                case RangeMode.Spread_PlayerOnly:
                    return max;
                case RangeMode.ScaledRadialDistance when max <= Fix.Zero: return info.GetWidth();
                default: return Fix.Zero;
            }
        }

        internal static FixVec2? Approach(FixVec2 start, FixVec2 pointer, Fix reach, FixVec2 anchor,
            Fix radius, HazardField field, Func<FixVec2, bool> valid, out bool withinBudget, out int bestRank)
        {
            var offset = start - pointer;
            FixVec2? best = null;
            bestRank = 3;
            withinBudget = false;
            if (reach <= Fix.Zero || offset.GetMagnitude() <= reach) return null;
            // Sample the near edge first, then either side. Leave room for the follower's arrival tolerance.
            var radial = offset.Normalize() * FixMath.Max(Fix.Zero, reach - .05f.ToFix());
            for (int i = 0; i <= 71; i++)
            {
                double angle = ((i + 1) / 2) * (i % 2 == 0 ? 1 : -1) * Math.PI / 36;
                var c = ((float)Math.Cos(angle)).ToFix();
                var s = ((float)Math.Sin(angle)).ToFix();
                var p = pointer + new FixVec2(radial.X * c - radial.Y * s, radial.X * s + radial.Y * c);
                if ((p - anchor).GetMagnitude() > radius - .11f.ToFix()) continue;
                withinBudget = true;
                var point = PointAt(p);
                int rank = field.Contains(point) ? 2 : field.ClearSegment(PointAt(start), point) ? 0 : 1;
                if (rank >= bestRank || !valid(p)) continue;
                best = p;
                bestRank = rank;
                if (rank == 0) break;
            }

            return best;
        }

        internal static bool TryOffer()
        {
            var previous = _offer;
            _offer = null;
            var app = WorldModel.Application;
            var targeting = app.Targeting;
            var start = Cursor.PlayerPosition;
            var pointer = Cursor.Position;
            var reach = Reach();
            var offset = start - pointer;
            if (reach <= Fix.Zero || offset.GetMagnitude() <= reach) return false;
            if (!Cursor.CursorSettled || targeting.GetPointerPos() != pointer || ScannerMovement.Travelling || Cursor.WalkDirection != UnityEngine.Vector2.zero)
            {
                Cursor.Announce(Loc.T("binding.cast_updating"));
                return true;
            }

            var world = Cursor.World;
            var player = Cursor.Player;
            var units = world.GetUnitCombatDBRo();
            var anchor = units.GetLastWorldPositionInCombat(player);
            WorldEngineHelper.CalculateMaxMovementRadiusForPlayer(player, units, out var radius, out _);
            var field = new HazardField();
            HazardAudioSystem.CollectField(world, player, start, field, null);
            using var nav = new HazardNavigation(world, player, units.GetCombatZoneEntityHandle(player));
            using var travel = new TravelNavigation(world, player, app.GetWorldClientRo().GetNavigationRo());
            var copy = world.CopyTo(new WorldState());
            var probe = NewProbe();
            bool hasTargets = false;
            bool ValidAt(FixVec2 p)
            {
                if (!nav.Allowed(PointAt(p)) || !travel.Free(p) || !travel.Link(start, p)) return false;
                copy.GetWorldBoardDB().SetEntityPosition(player, p);
                if (!BindingTargets.Probe(probe, pointer, copy)) return false;
                // Approach accepts every successful candidate as the new best.
                hasTargets = HasTargets(probe);
                return true;
            }
            var best = Approach(start, pointer, reach, anchor, radius, field, ValidAt,
                out bool withinBudget, out _);

            var reason = Message.Raw(Loc.T(targeting.TargetIsValid ? "binding.edge.past_reach" : "binding.too_far"));
            var here = CastHereHint(targeting.TargetIsValid, targeting.TargetIsValid && HasTargets(targeting));
            if (!best.HasValue)
            {
                Cursor.Announce(Message.Join("\n", reason,
                    Message.Raw(Loc.T(withinBudget ? "assist.no_route" : "nav.out_of_movement")), here).Resolve());
                return true;
            }

            var destination = best.Value;
            string risk = Risk(destination, copy, field, nav);
            string speech = Message.Join("\n", reason, Message.Raw(Loc.T("assist.move", new {
                position = PositionReadout.Describe(destination - start) })),
                Message.Raw(risk), TargetReadout(hasTargets),
                MoveHint(), here).Resolve();
            if (previous != null && previous.Current(false) && previous._destination == destination
                && previous._speech == speech && previous._reach == reach)
            {
                ScannerMovement.ApproachForCast(destination, () => previous.Current(true));
                return true;
            }
            _offer = new AssistedCast(destination, reach, radius, speech);
            Cursor.Announce(speech);
            return true;
        }
    }
}
