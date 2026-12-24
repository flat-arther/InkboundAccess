using System;
using System.Collections.Generic;
using FixedPointy;
using HarmonyLib;
using InkboundAccess.Combat;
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
        private static TravelSearch _search;
        private static int _replans;
        private static int _waypoint;
        private static bool _requested, _travelling;
        private static bool _requireClearArrival;
        private static ScanItem _target;
        private static FixVec2 _destination, _targetPosition, _anchor;
        private static float _bestDistance;
        private static EntityHandle _combatZone;
        private static byte _movementContext;
        private static float _lastProgressTime;
        private static float _nextVisibilityCheck;
        internal static bool Travelling => _requested || _travelling;

        internal static void Clear()
        {
            bool owned = _requested || _travelling;
            _requested = _travelling = false;
            _requireClearArrival = false;
            _target = null; _search = null; Path.Clear(); Goals.Clear();
            if (owned && WorldModel.Application != null) WorldModel.Application.Interactables.pendingInteraction.Reset();
        }

        internal static void Request(FixVec2 destination, ScanItem target)
        {
            Clear();
            WorldModel.Application.Interactables.pendingInteraction.Reset();
            if (ModLog.Debugging) Plugin.Log.LogDebug($"[movement] Requested route, target={target?.Id}");
            _destination = destination; _target = target; _requested = true;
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
            return (point - anchor).GetMagnitude() <= FixMath.Max(Fix.Zero, radius - .11f.ToFix())
                && (point - centre).GetMagnitude() < comps.combatZoneDbRo.GetFenceRadius(zone) - .11f.ToFix();
        }

        private static void BeginRoute(RunSimSystem.Components comps)
        {
            _requested = false;
            if (!CanMove(comps) || comps.targeting.GetIsTargeting()) { Fail("nav.cannot_move"); return; }
            var player = comps.network.LocalEntityHandleInWorld;
            var start = comps.worldBoardDbRo.GetEntityPosition(player);
            _requireClearArrival = comps.unitCombatDbRo.GetCombatZoneEntityHandle(player).IsValid
                && !ThreatZones.DangerAt(comps.worldStateRo, player, _destination);
            _combatZone = comps.unitCombatDbRo.GetCombatZoneEntityHandle(player);
            _anchor = comps.unitCombatDbRo.GetLastWorldPositionInCombat(player);
            _movementContext = comps.unitCombatDbRo.GetMovementContext(player);
            _replans = 0;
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
                else
                {
                    // Small projection tolerance only; a wall/object interior is not a substitute
                    // destination. Physical object requests use surface approaches above.
                    var end = _destination;
                    if (!navigation.Free(end) && (!comps.worldClient.GetNavigationRo().GetClosestPointOnNavMesh(_destination, .1f.ToFix(), out end)
                        || (end - _destination).GetMagnitude() > .1f.ToFix())) { Fail("nav.no_path"); return; }
                    Goals.Add(end);
                }
                if (Goals.Count == 0) { Fail("nav.no_path"); return; }
                bool hasAllowed = Goals.Exists(p => AllowedPoint(p, comps));
                Goals.RemoveAll(p => !AllowedPoint(p, comps) || !navigation.Free(p));
                if (Goals.Count == 0) { Fail(hasAllowed ? "nav.no_path" : "nav.out_of_movement"); return; }
                Goals.RemoveAll(p => !CanArrive(comps, p));
                if (Goals.Count == 0) { Fail("nav.destination_danger"); return; }
                _travelling = true;
                Plan(comps, navigation, start);
            }
            _nextVisibilityCheck = Time.unscaledTime + .2f;
            WorldModel.Application.Interactables.pendingInteraction.Reset();
            NavigationCursor.Announce(Loc.T(_target == null ? "nav.moving_cursor" : "scanner.moving", new { name = _target?.Name }));
        }

        private static bool ObjectRange(RunSimSystem.Components comps, EntityHandle target, FixVec2 p)
        {
            var type = comps.entityDbRo.GetEntityType(target);
            if (type == EntityType.Pickup)
                // Enter's collector uses the pickup's own radius, including overrides, rather
                // than CanActivatePickupFromPosition's wider generic proximity allowance.
                return (p - comps.worldStatePhysicsRo.GetEntityCollisionPosition(target)).GetMagnitude()
                    <= InteractableHelper.GetInteractionDistance(target, type, true, comps.worldStateRo, comps.assetLibrary);
            return type != EntityType.Interactable && type != EntityType.Loot
                || WorldEngineHelper.CanEntitiesInteractFromPosition(comps.network.LocalEntityHandleInWorld,
                    target, type, p, true, comps.worldStateRo, comps.assetLibrary);
        }

        private static void Plan(RunSimSystem.Components comps, TravelNavigation navigation, FixVec2 start)
        {
            Path.Clear(); _search = null;
            Goals.Sort((a, b) => (a - start).GetMagnitude().Raw.CompareTo((b - start).GetMagnitude().Raw));
            foreach (var goal in Goals)
                if (navigation.Free(goal) && navigation.Link(start, goal))
                { Path.Add(start); Path.Add(goal); RouteReady(start); return; }
            // Keep native detours when they have full collider clearance. Native paths alone
            // cannot connect rooms, and their corners sometimes need the fallback search.
            var candidate = new List<FixVec2>();
            for (int g = 0; g < Math.Min(Goals.Count, 4); g++)
            {
                if (!navigation.NativePath(start, Goals[g], candidate) || candidate.Count < 2
                    || (candidate[candidate.Count - 1] - Goals[g]).GetMagnitude() > .02f.ToFix()) continue;
                bool valid = true;
                var previous = start;
                for (int i = 1; i < candidate.Count; i++)
                {
                    if (!AllowedPoint(candidate[i], comps) || !navigation.Link(previous, candidate[i])) { valid = false; break; }
                    previous = candidate[i];
                }
                if (!valid) continue;
                Path.Add(start); Path.AddRange(candidate.GetRange(1, candidate.Count - 1)); RouteReady(start); return;
            }
            _search = new TravelSearch(start, Goals);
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
            Clear();
            if (ModLog.Debugging) Plugin.Log.LogDebug("[movement] Arrived");
            NavigationCursor.Announce(Loc.T("nav.arrived"));
        }

        private static bool CanArrive(RunSimSystem.Components comps, FixVec2 position)
            => !_requireClearArrival || !ThreatZones.DangerAt(comps.worldStateRo,
                comps.network.LocalEntityHandleInWorld, position);

        private static bool ReachedTarget(RunSimSystem.Components comps, TravelNavigation navigation, FixVec2 current)
            => _target == null || (_target.IsZone
                ? navigation.InZone(new EntityHandle(_target.Id), current)
                : ObjectRange(comps, new EntityHandle(_target.Id), current));

        private static FixVec2 RouteDirection(RunSimSystem.Components comps)
        {
            var player = comps.network.LocalEntityHandleInWorld;
            var current = comps.worldBoardDbRo.GetEntityPosition(player);
            if (comps.targeting.GetIsTargeting() || comps.unitCombatDbRo.GetMovementContext(player) != _movementContext
                || comps.unitCombatDbRo.GetCombatZoneEntityHandle(player) != _combatZone
                || (_combatZone.IsValid && comps.unitCombatDbRo.GetLastWorldPositionInCombat(player) != _anchor))
            { Fail("nav.route_changed"); return FixVec2.Zero; }
            if (_target != null)
            {
                var entity = new EntityHandle(_target.Id);
                if (!comps.entityDbRo.GetHasEntity(entity)) { Fail("nav.target_gone"); return FixVec2.Zero; }
                if (Time.unscaledTime >= _nextVisibilityCheck)
                {
                    _nextVisibilityCheck = Time.unscaledTime + .2f;
                    if (!WorldModel.Collect(out var unused).Exists(i => i.Id == _target.Id))
                    { Fail("nav.target_gone"); return FixVec2.Zero; }
                }
                if ((comps.worldBoardDbRo.GetEntityPosition(entity) - _targetPosition).GetMagnitude() > .15f.ToFix())
                { Fail("nav.route_changed"); return FixVec2.Zero; }
            }
            using (var navigation = new TravelNavigation(comps.worldStateRo, player, comps.worldClient.GetNavigationRo()))
            {
                if (_search != null)
                {
                    _search.Advance(p => AllowedPoint(p, comps) && navigation.Free(p), navigation.Link);
                    if (!_search.Done) return FixVec2.Zero;
                    if (_search.Result.Count < 2) { Fail("nav.no_path"); return FixVec2.Zero; }
                    Path.AddRange(_search.Result); _search = null; RouteReady(current);
                }
                for (int i = _waypoint; i < Path.Count; i++)
                    if (!AllowedPoint(Path[i], comps)) { Fail("nav.out_of_movement"); return FixVec2.Zero; }
                if (_requireClearArrival && !CanArrive(comps, Path[Path.Count - 1]))
                { Fail("nav.destination_danger"); return FixVec2.Zero; }
                int before = _waypoint;
                // Skip corners only when the full character corridor is actually clear.
                for (int i = _waypoint + 1; i < Path.Count; i++)
                {
                    if ((Path[i] - current).GetMagnitude() > 2f.ToFix()) break;
                    if (navigation.Link(current, Path[i])) _waypoint = i;
                }
                while (_waypoint < Path.Count && (Path[_waypoint] - current).GetMagnitude() <= .035f.ToFix())
                {
                    // A nearby approach can lie just across an interaction/zone boundary.
                    // Keep moving to it instead of declaring a blocked route while outside.
                    if (_waypoint == Path.Count - 1 && !ReachedTarget(comps, navigation, current)) break;
                    if (_waypoint == Path.Count - 1 && !CanArrive(comps, current))
                    {
                        // Finish the last centimeters instead of stopping inside an overlapping danger zone.
                        if ((Path[_waypoint] - current).GetMagnitude() <= .01f.ToFix())
                        { Fail("nav.destination_danger"); return FixVec2.Zero; }
                        break;
                    }
                    if (_waypoint < Path.Count - 1 && !navigation.Link(current, Path[_waypoint + 1])) break;
                    _waypoint++;
                }
                if (_waypoint == Path.Count)
                {
                    Complete(); return FixVec2.Zero;
                }
                float distance = (Path[_waypoint] - current).GetMagnitude().ToFloat();
                if (_waypoint != before || distance < _bestDistance - .005f)
                { _bestDistance = distance; _lastProgressTime = Time.unscaledTime; }
                var forward = Path[_waypoint] - current;
                var probe = current + forward.Normalize() * FixMath.Min(forward.GetMagnitude(), 2f.ToFix());
                if (!navigation.Link(current, probe) || Time.unscaledTime - _lastProgressTime > 1f)
                {
                    if (++_replans > 2) { Fail("nav.blocked"); return FixVec2.Zero; }
                    Goals.RemoveAll(p => !AllowedPoint(p, comps) || !CanArrive(comps, p) || !navigation.Free(p));
                    if (Goals.Count == 0) { Fail("nav.blocked"); return FixVec2.Zero; }
                    Plan(comps, navigation, current);
                    return FixVec2.Zero;
                }
                var delta = Path[_waypoint] - current;
                var global = comps.assetLibrary.GetOrLoadGlobalGameData();
                var speed = _combatZone.IsValid ? global.GetPlayerCombatSpeed() : global.GetPlayerNonCombatSpeed();
                return delta.Normalize() * FixMath.Min(Fix.One, delta.GetMagnitude() / (speed * .1f.ToFix()));
            }
        }

        [HarmonyPrefix, HarmonyPatch(typeof(RunSimSystem), "UpdateInWorld")]
        private static void Begin(RunSimSystem.Components comps, GameState gameState) { _scope = gameState == GameState.World ? comps : null; }

        [HarmonyFinalizer, HarmonyPatch(typeof(RunSimSystem), "UpdateInWorld")]
        private static void End() { _scope = null; }

        [HarmonyPrefix, HarmonyPatch(typeof(WorldClient), nameof(WorldClient.Update))]
        private static void ClientInputPrefix(WorldClient __instance, ref InputState currentInputState)
        {
            try
            {
                var comps = _scope;
                if (comps == null || !ReferenceEquals(__instance, comps.worldClient) || currentInputState == null) return;
                var walk = NavigationCursor.WalkDirection;
                if (comps.input.HasInput(GameInputName.WorldClickDown)) Clear();
                if (!_requested && !_travelling && walk == Vector2.zero) return;
                if (!CanMove(comps)) { if (_requested || _travelling) Fail("nav.cannot_move"); return; }
                FixVec2 direction;
                if (walk != Vector2.zero)
                {
                    Clear();
                    // Navigation resolves compass or polar aim-relative input to world space.
                    direction = new FixVec2(walk.x.ToFix(), walk.y.ToFix());
                }
                else
                {
                    if (_requested) BeginRoute(comps);
                    direction = _travelling ? RouteDirection(comps) : FixVec2.Zero;
                }
                comps.runSim.IsCapturingMouseDownState = false;
                comps.runSim.SelectedEntity = EntityHandle.InvalidEntity;
                comps.runSim.SelectedEntityMoveToPosition = FixVec2.Zero;
                currentInputState = new InputState(currentInputState)
                {
                    moveDir = direction, movementAccelerationModifier = Fix.One,
                    isPointerMoveDir = false, pointerDown = false, pointerHasWorldPos = false,
                    pointerOverEntity = EntityHandle.InvalidEntity, isActivity = true,
                };
            }
            catch (Exception e)
            {
                Clear(); Plugin.Log.LogError($"[navigation:movement] {e}");
                NavigationCursor.Announce(Loc.T("nav.error"));
            }
        }
    }
}
