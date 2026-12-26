using System;
using System.Collections.Generic;
using FixedPointy;
using HarmonyLib;
using InkboundAccess.Localization;
using ShinyShoe;
using ShinyShoe.Ares;
using ShinyShoe.Ares.Networking;
using ShinyShoe.EcsEventSystem;
using UnityEngine;

namespace InkboundAccess.Exploration
{
    // Follow navmesh waypoints through predicted/networked input. The game simulation still owns
    // collision, movement costs and locks; never set the player's position or resources directly.
    [HarmonyPatch]
    internal static class ScannerMovement
    {
        private static RunSimSystem.Components _scope;
        private static readonly List<FixVec2> Path = new List<FixVec2>();
        private static readonly List<FixVec2> Goals = new List<FixVec2>();
        private static float _nextPlan, _blockedSince;
        private static int _replans;
        private static double _maxPlanMs;
        private static float _maxProgressGap;
        private static int _waypoint;
        private static bool _requested, _travelling;
        private static ScanItem _target;
        private static FixVec2 _destination, _targetPosition, _anchor;
        private static float _bestDistance;
        private static EntityHandle _combatZone;
        private static byte _movementContext;
        private static float _lastProgressTime;
        private static float _nextVisibilityCheck;
        private static Func<bool> _castCurrent;
        internal static bool MovingToCast => _castCurrent != null;
        internal static bool Travelling => _requested || _travelling;

        internal static void Clear()
        {
            _castCurrent = null;
            bool owned = _requested || _travelling;
            _requested = _travelling = false;
            _target = null; Path.Clear(); Goals.Clear();
            if (owned && ModLog.Tracing)
                ModLog.Trace($"[movement] Replans={_replans}, longest plan={_maxPlanMs:F2}ms, longest progress gap={_maxProgressGap:F3}s");
            if (owned && WorldModel.Application != null) WorldModel.Application.Interactables.pendingInteraction.Reset();
        }

        internal static void Request(FixVec2 destination, ScanItem target)
        {
            Clear();
            WorldModel.Application.Interactables.pendingInteraction.Reset();
            if (ModLog.Debugging) Plugin.Log.LogDebug($"[movement] Requested route, target={target?.Id}");
            _destination = destination; _target = target; _requested = true;
        }

        internal static void ApproachForCast(FixVec2 destination, Func<bool> current)
        {
            Request(destination, null);
            _castCurrent = current;
        }

        private static bool CanMove(RunSimSystem.Components comps) => comps != null
            && NavigationCursor.Active && comps.input.AppHasFocus && !comps.input.IsInSkippableCutscene
            && !comps.runSim.IsMovementInputLocked && comps.movementState.IsMovementAllowed
            && !comps.gamepadUIContextSystem.Mode.BlocksWorldInputs()
            && WorldEngineHelper.EvalMovementAllowed(comps.worldStateRo, comps.network.LocalEntityHandleInWorld,
                comps.unitCombatDbRo.GetMovementContext(comps.network.LocalEntityHandleInWorld));

        internal static void InteractHere()
        {
            Clear();
            if (!InteractionTarget.Allowed)
            { NavigationCursor.Announce(Loc.T("nav.cannot_move")); return; }
            var item = InteractionTarget.Resolve();
            if (item == null) { NavigationCursor.Announce(Loc.T("nav.nothing_nearby")); return; }
            var entity = new EntityHandle(item.Id);
            WorldModel.Application.EventSystemState.AddEvent(EventInputSelectEntity.Create(NavigationCursor.Player, entity, false, true));
        }

        private static bool AllowedPoint(FixVec2 point, RunSimSystem.Components comps)
        {
            var player = comps.network.LocalEntityHandleInWorld;
            var zone = comps.unitCombatDbRo.GetCombatZoneEntityHandle(player);
            if (zone.IsInvalid || WorldEngineHelper.GetTurnPhase(comps.worldStateRo, player) == TurnPhase.INITIAL) return true;
            WorldEngineHelper.CalculateMaxMovementRadiusForPlayer(player, comps.unitCombatDbRo, out var radius, out var unused);
            var anchor = comps.unitCombatDbRo.GetLastWorldPositionInCombat(player);
            var centre = comps.worldBoardDbRo.GetEntityPosition(zone);
            return (point - anchor).GetMagnitude() < radius
                && (point - centre).GetMagnitude() < comps.combatZoneDbRo.GetFenceRadius(zone);
        }

        private static void BeginRoute(RunSimSystem.Components comps)
        {
            _requested = false;
            if (!CanMove(comps)) { Fail("nav.cannot_move"); return; }
            var player = comps.network.LocalEntityHandleInWorld;
            var start = comps.worldBoardDbRo.GetEntityPosition(player);
            _combatZone = comps.unitCombatDbRo.GetCombatZoneEntityHandle(player);
            _anchor = comps.unitCombatDbRo.GetLastWorldPositionInCombat(player);
            _movementContext = comps.unitCombatDbRo.GetMovementContext(player);
            _replans = 0; _maxPlanMs = 0; _maxProgressGap = 0; _nextPlan = 0; _blockedSince = -1;
            using (var navigation = new TravelNavigation(comps.worldStateRo, player, comps.worldClient.GetNavigationRo()))
            {
                if (_target != null)
                {
                    var entity = new EntityHandle(_target.Id);
                    if (!WorldModel.Collect(out var unused).Exists(i => i.Id == _target.Id)) { Fail("nav.target_gone"); return; }
                    _targetPosition = comps.worldBoardDbRo.GetEntityPosition(entity);
                    if (_target.IsZone) navigation.ZonePoints(entity, _destination, Goals);
                    else
                    {
                        navigation.Approaches(entity, start, Goals);
                        if (Goals.Count == 0) Goals.Add(_targetPosition);
                        navigation.ProjectApproaches(Goals, InteractableHelper.GetInteractionDistance(entity,
                            comps.entityDbRo.GetEntityType(entity), true, comps.worldStateRo, comps.assetLibrary));
                        Goals.RemoveAll(p => !ObjectRange(comps, entity, p));
                    }
                }
                else if (MovingToCast) Goals.Add(_destination);
                else navigation.GroundGoals(_destination, Goals);
                if (Goals.Count == 0) { Fail("nav.no_path"); return; }
                bool hasAllowed = Goals.Exists(p => AllowedPoint(p, comps));
                Goals.RemoveAll(p => !AllowedPoint(p, comps) || !navigation.Free(p));
                if (Goals.Count == 0) { Fail(hasAllowed ? "nav.no_path" : "nav.out_of_movement"); return; }
                _travelling = true;
                if (!Plan(comps, navigation, start)) { Fail("nav.no_path"); return; }
            }
            _nextVisibilityCheck = Time.unscaledTime + .2f;
            WorldModel.Application.Interactables.pendingInteraction.Reset();
            if (!MovingToCast) NavigationCursor.Announce(Loc.T(_target == null ? "nav.moving_cursor" : "scanner.moving", new { name = _target?.Name }));
        }

        private static bool ObjectRange(RunSimSystem.Components comps, EntityHandle target, FixVec2 p)
        {
            var type = comps.entityDbRo.GetEntityType(target);
            return type != EntityType.Interactable && type != EntityType.Loot
                || WorldEngineHelper.CanEntitiesInteractFromPosition(comps.network.LocalEntityHandleInWorld,
                    target, type, p, true, comps.worldStateRo, comps.assetLibrary);
        }

        private static bool Plan(RunSimSystem.Components comps, TravelNavigation navigation, FixVec2 start)
        {
            var timer = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                // Keep the safe prefix of the active route until a replacement is ready.
                var goals = Goals.FindAll(p => AllowedPoint(p, comps) && navigation.Free(p));
                goals.Sort((a, b) => (a - start).GetMagnitude().Raw.CompareTo((b - start).GetMagnitude().Raw));
                if (goals.Count == 0) return false;
                var candidate = new List<FixVec2>();
                var direct = goals.FindIndex(p => navigation.Link(start, p));
                if (direct >= 0) { candidate.Add(start); candidate.Add(goals[direct]); }
                else if (MovingToCast) return false; // Never detour away from the announced approach.
                else if (!TravelMesh.Plan(comps.worldClient.GetNavigationRo() as ShinyShoe.Ares.Navigation.WorldStateNavigation,
                    start, goals, p => AllowedPoint(p, comps), navigation.Link, candidate, navigation)
                    && !navigation.AcrossBridge(start, goals, p => AllowedPoint(p, comps), candidate))
                {
                    if (_waypoint < Path.Count && goals.Contains(Path[Path.Count - 1])
                        && navigation.Bypass(start, Path[_waypoint], p => AllowedPoint(p, comps), candidate))
                    {
                        for (int i = _waypoint + 1; i < Path.Count; i++)
                        {
                            if (!AllowedPoint(Path[i], comps) || !navigation.Link(Path[i - 1], Path[i])) return false;
                            candidate.Add(Path[i]);
                        }
                    }
                    else if (!goals.Exists(p => navigation.Bypass(start, p, q => AllowedPoint(q, comps), candidate)))
                        return false;
                }
                Path.Clear(); Path.AddRange(candidate);
                RouteReady(start);
                return true;
            }
            finally { _maxPlanMs = Math.Max(_maxPlanMs, timer.Elapsed.TotalMilliseconds); }
        }

        private static void RouteReady(FixVec2 start)
        {
            if (ModLog.Tracing) ModLog.Trace($"[movement] Route ready, points={Path.Count}");
            _waypoint = 1;
            _bestDistance = (Path[_waypoint] - start).GetMagnitude().ToFloat();
            _lastProgressTime = Time.unscaledTime;
        }

        private static void Fail(string key)
        {
            if (ModLog.Debugging) Plugin.Log.LogDebug($"[movement] Failed: {key}");
            Clear();
            NavigationCursor.Announce(Loc.T(key));
        }

        private static void Complete()
        {
            if (!MovingToCast) NavigationCursor.RefreshInteractionOnNextTick();
            Clear();
            if (ModLog.Debugging) Plugin.Log.LogDebug("[movement] Arrived");
            NavigationCursor.Announce(Loc.T("nav.arrived"));
        }

        private static bool ReachedTarget(RunSimSystem.Components comps, TravelNavigation navigation, FixVec2 current)
            => _target == null || (_target.IsZone
                ? navigation.InZone(new EntityHandle(_target.Id), current)
                : ObjectRange(comps, new EntityHandle(_target.Id), current));

        private static FixVec2? RouteGoal(RunSimSystem.Components comps)
        {
            var player = comps.network.LocalEntityHandleInWorld;
            var current = comps.worldBoardDbRo.GetEntityPosition(player);
            if (comps.unitCombatDbRo.GetMovementContext(player) != _movementContext
                || comps.unitCombatDbRo.GetCombatZoneEntityHandle(player) != _combatZone
                || (_combatZone.IsValid && comps.unitCombatDbRo.GetLastWorldPositionInCombat(player) != _anchor))
            { Fail("nav.route_changed"); return null; }
            if (_target != null)
            {
                var entity = new EntityHandle(_target.Id);
                if (!comps.entityDbRo.GetHasEntity(entity)) { Fail("nav.target_gone"); return null; }
                if (Time.unscaledTime >= _nextVisibilityCheck)
                {
                    _nextVisibilityCheck = Time.unscaledTime + .2f;
                    if (!WorldModel.Collect(out var unused).Exists(i => i.Id == _target.Id))
                    { Fail("nav.target_gone"); return null; }
                }
                if ((comps.worldBoardDbRo.GetEntityPosition(entity) - _targetPosition).GetMagnitude() > .15f.ToFix())
                { Fail("nav.route_changed"); return null; }
            }
            using (var navigation = new TravelNavigation(comps.worldStateRo, player, comps.worldClient.GetNavigationRo()))
            {
                for (int i = _waypoint; i < Path.Count; i++)
                    if (!AllowedPoint(Path[i], comps)) { Fail("nav.out_of_movement"); return null; }
                var global = comps.assetLibrary.GetOrLoadGlobalGameData();
                var speed = _combatZone.IsValid ? global.GetPlayerCombatSpeed() : global.GetPlayerNonCombatSpeed();
                if (speed <= Fix.Zero) { Fail("nav.cannot_move"); return null; }
                int before = _waypoint;
                // Skip corners only when the full character corridor is actually clear.
                for (int i = _waypoint + 1; i < Path.Count; i++)
                {
                    if ((Path[i] - current).GetMagnitude() > 2f.ToFix()) break;
                    if (navigation.Link(current, Path[i])) _waypoint = i;
                }
                // The next leg may be much longer than the shortcut search radius.
                // Turn now if this step would reach the corner and the whole leg is clear.
                while (_waypoint < Path.Count)
                {
                    var remaining = (Path[_waypoint] - current).GetMagnitude();
                    if (_waypoint + 1 < Path.Count)
                    {
                        if (remaining > speed * SimUpdateRate.UpdateRateFixed
                            || (current != Path[_waypoint] && !navigation.Link(current, Path[_waypoint + 1]))) break;
                        _waypoint++;
                        continue;
                    }
                    if (remaining > .035f.ToFix()) break;
                    if (remaining > Fix.Zero && comps.worldBoardDbRo.GetEntityGoalPosition(player, out _)) break;
                    // A nearby approach can lie just across an interaction/zone boundary.
                    // Keep moving to it instead of declaring a blocked route while outside.
                    if (!ReachedTarget(comps, navigation, current)) break;
                    _waypoint++;
                }
                if (_waypoint == Path.Count)
                {
                    Complete(); return null;
                }
                float distance = (Path[_waypoint] - current).GetMagnitude().ToFloat();
                _maxProgressGap = Math.Max(_maxProgressGap, Time.unscaledTime - _lastProgressTime);
                if (_waypoint != before) _bestDistance = distance;
                if (distance < _bestDistance - .005f)
                { _bestDistance = distance; _lastProgressTime = Time.unscaledTime; }

                float now = Time.unscaledTime;
                bool safe = navigation.SafeStep(current, Path[_waypoint], speed);
                bool stalled = now - _lastProgressTime > .4f;
                if (now >= _nextPlan)
                {
                    bool blocked = !safe || stalled;
                    var from = current;
                    var remaining = 2f.ToFix();
                    for (int i = _waypoint; !blocked && i < Path.Count && remaining > Fix.Zero; i++)
                    {
                        var leg = Path[i] - from;
                        var length = leg.GetMagnitude();
                        var end = length <= remaining ? Path[i] : from + leg.Normalize() * remaining;
                        // A truncated lookahead may end between adjacent chunk floors.
                        if (length > remaining && !navigation.OnMesh(end)) end = Path[i];
                        blocked = !navigation.Link(from, end);
                        remaining -= length;
                        from = end;
                    }
                    if (blocked)
                    {
                        _nextPlan = now + .15f;
                        _replans++;
                        float progress = _lastProgressTime;
                        if (Plan(comps, navigation, current))
                        {
                            // Replacing a route is not evidence that the player moved.
                            _lastProgressTime = progress;
                            safe = navigation.SafeStep(current, Path[_waypoint], speed);
                        }
                    }
                }
                if (safe && !stalled) _blockedSince = -1;
                else if (_blockedSince < 0) _blockedSince = now;
                else if (now - _blockedSince >= .75f) { Fail("nav.blocked"); return null; }
                return safe ? Path[_waypoint] : (FixVec2?)null;
            }
        }

        [HarmonyPrefix, HarmonyPatch(typeof(RunSimSystem), "UpdateInWorld")]
        private static void Begin(RunSimSystem.Components comps, GameState gameState) { _scope = gameState == GameState.World ? comps : null; }

        [HarmonyFinalizer, HarmonyPatch(typeof(RunSimSystem), "UpdateInWorld")]
        private static void End() { _scope = null; }

        // Rendering can advance without a simulation tick. A replacement waypoint may
        // still be pending when cancellation needs to stop the previous active goal.
        private static FixVec2? _issuedGoal, _previousGoal;
        private static EntityHandle _goalOwner;

        private static bool OwnsGoal(EntityHandle player, FixVec2 active)
            => player == _goalOwner && _issuedGoal.HasValue && (active == _issuedGoal || active == _previousGoal);

        private static InputState WaypointInput(InputState source, FixVec2 point)
            => new InputState(source)
            {
                moveDir = FixVec2.Zero, isPointerMoveDir = false, pointerDown = true,
                pointerHasWorldPos = true, pointerPos = point, pointerIsOverUI = false,
                pointerOverEntity = EntityHandle.InvalidEntity, pointerEntityPos = FixVec2.Zero, isActivity = true,
            };

        [HarmonyPrefix, HarmonyPatch(typeof(WorldClient), nameof(WorldClient.Update))]
        private static void ClientInputPrefix(WorldClient __instance, ref InputState currentInputState)
        {
            try
            {
                var comps = _scope;
                if (comps == null || !ReferenceEquals(__instance, comps.worldClient) || currentInputState == null) return;
                var walk = NavigationCursor.WalkDirection;
                if (comps.input.HasInput(GameInputName.WorldClickDown))
                {
                    _issuedGoal = _previousGoal = null;
                    Clear();
                    return;
                }
                if (!Travelling && !_issuedGoal.HasValue && walk == Vector2.zero) return;
                var player = comps.network.LocalEntityHandleInWorld;
                FixVec2? goal = null;
                if (!CanMove(comps))
                {
                    if (Travelling) Fail("nav.cannot_move");
                }
                else if (walk != Vector2.zero)
                {
                    Clear();
                    _issuedGoal = _previousGoal = null;
                    currentInputState = new InputState(currentInputState)
                    {
                        moveDir = new FixVec2(walk.x.ToFix(), walk.y.ToFix()), movementAccelerationModifier = Fix.One,
                        isPointerMoveDir = false, pointerDown = false, pointerHasWorldPos = false,
                        pointerOverEntity = EntityHandle.InvalidEntity, isActivity = true,
                    };
                }
                else
                {
                    if (MovingToCast && !_castCurrent()) Fail("nav.route_changed");
                    if (_requested) BeginRoute(comps);
                    if (_travelling) goal = RouteGoal(comps);
                }
                if (goal.HasValue)
                {
                    _previousGoal = comps.worldBoardDbRo.GetEntityGoalPosition(player, out var active)
                        && OwnsGoal(player, active) ? active : (FixVec2?)null;
                    _issuedGoal = goal;
                    _goalOwner = player;
                    currentInputState = WaypointInput(currentInputState, goal.Value);
                }
                else if (_issuedGoal.HasValue)
                {
                    var board = comps.worldBoardDbRo;
                    if (!board.GetHasEntity(player)
                        || !board.GetEntityGoalPosition(player, out var active) || !OwnsGoal(player, active)
                        || currentInputState.GetPointerDown() || currentInputState.GetMoveDir() != FixVec2.Zero)
                    {
                        _issuedGoal = _previousGoal = null;
                        return;
                    }
                    // Retry until a simulation frame consumes the stop, even at high render rates.
                    currentInputState = WaypointInput(currentInputState, board.GetEntityPosition(player));
                }
                else if (walk == Vector2.zero) return;
                comps.runSim.IsCapturingMouseDownState = false;
                comps.runSim.SelectedEntity = EntityHandle.InvalidEntity;
                comps.runSim.SelectedEntityMoveToPosition = FixVec2.Zero;
            }
            catch (Exception e)
            {
                Clear(); Plugin.Log.LogError($"[navigation:movement] {e}");
                NavigationCursor.Announce(Loc.T("nav.error"));
            }
        }
    }
}
