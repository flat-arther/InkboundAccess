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
        private static int _waypoint;
        private static bool _requested, _travelling;
        private static ScanItem _target;
        private static FixVec2 _destination, _lastProgress, _anchor;
        private static EntityHandle _combatZone;
        private static byte _movementContext;
        private static float _lastProgressTime;
        private static float _nextVisibilityCheck;

        internal static void Clear()
        {
            bool owned = _requested || _travelling;
            _requested = _travelling = false;
            _target = null; Path.Clear();
            if (owned && WorldModel.Application != null) WorldModel.Application.Interactables.pendingInteraction.Reset();
        }

        internal static void Request(FixVec2 destination, ScanItem target)
        {
            Clear();
            WorldModel.Application.Interactables.pendingInteraction.Reset();
            _destination = destination; _target = target; _requested = true;
        }

        private static bool CanMove(RunSimSystem.Components comps) => comps != null
            && NavigationCursor.Active && comps.input.AppHasFocus && !comps.input.IsInSkippableCutscene
            && !comps.runSim.IsMovementInputLocked && comps.movementState.IsMovementAllowed
            && !comps.gamepadUIContextSystem.Mode.BlocksWorldInputs()
            && WorldEngineHelper.EvalMovementAllowed(comps.worldStateRo, comps.network.LocalEntityHandleInWorld,
                comps.unitCombatDbRo.GetMovementContext(comps.network.LocalEntityHandleInWorld));

        private static bool InRange(EntityHandle entity)
        {
            var world = NavigationCursor.World;
            var type = world.GetEntityDBRo().GetEntityType(entity);
            return type == EntityType.Pickup
                ? WorldEngineHelper.AreEntitiesWithinPickupRange(NavigationCursor.Player, entity, false, world, WorldModel.Application.AssetLibrary, out var unused)
                : WorldEngineHelper.AreEntitiesWithinInteractionRange(NavigationCursor.Player, entity, type, false, world, world.GetPhysicsRo(), WorldModel.Application.AssetLibrary);
        }

        private static bool CanInteract(EntityHandle entity)
        {
            var world = NavigationCursor.World;
            var type = world.GetEntityDBRo().GetEntityType(entity, false);
            if (type == EntityType.Interactable)
                return InteractableHelper.TryGetCanInteractInCurrentState(entity, NavigationCursor.Player,
                    world.GetInteractableDBRo(), WorldModel.Application.AssetLibrary, out bool can) && can;
            if (type == EntityType.Pickup)
                return PickupHelper.CanActivatePickup(NavigationCursor.Player, entity, world.GetPickupDBRo(), world.GetUnitCombatDBRo(), world.GetCombatZoneDBRo());
            return type == EntityType.Loot;
        }

        internal static bool IsAvailableInRange(EntityHandle entity) =>
            NavigationCursor.World.GetEntityDBRo().GetHasEntity(entity) && CanInteract(entity) && InRange(entity);

        internal static void InteractHere()
        {
            Clear();
            var app = WorldModel.Application;
            if (!NavigationCursor.Active || !app.Movement.IsMovementAllowed || app.RunSim.IsMovementInputLocked
                || app.Targeting.GetIsTargeting() || app.GamepadUIContextSystem.Mode.BlocksWorldInputs()
                || !WorldEngineHelper.EvalMovementAllowed(NavigationCursor.World, NavigationCursor.Player,
                    NavigationCursor.World.GetUnitCombatDBRo().GetMovementContext(NavigationCursor.Player)))
            { NavigationCursor.Announce(Loc.T("nav.cannot_move")); return; }
            var items = WorldModel.Collect(out var origin);
            ScanItem best = null;
            foreach (var item in items)
            {
                var entity = new EntityHandle(item.Id);
                if (!IsAvailableInRange(entity)) continue;
                if (best == null || item.DistanceTo(origin) < best.DistanceTo(origin)) best = item;
            }
            if (best == null) { NavigationCursor.Announce(Loc.T("nav.nothing_nearby")); return; }
            Interact(best);
        }

        private static void Interact(ScanItem item)
        {
            var entity = new EntityHandle(item.Id);
            // Recheck visibility, availability and actual range at the moment of interaction.
            if (!WorldModel.Collect(out var unused).Exists(i => i.Id == item.Id) || !CanInteract(entity) || !InRange(entity))
            { NavigationCursor.Announce(Loc.T("nav.cannot_interact")); return; }
            WorldModel.Application.EventSystemState.AddEvent(EventInputSelectEntity.Create(NavigationCursor.Player, entity, false, false));
            NavigationCursor.Announce(Loc.T("nav.interacting", new { name = item.Name }));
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
            if (_target != null)
            {
                var entity = new EntityHandle(_target.Id);
                if (!WorldModel.Collect(out var unused).Exists(i => i.Id == _target.Id)) { Fail("nav.target_gone"); return; }
                var type = comps.entityDbRo.GetEntityType(entity);
                var separation = WorldEngineHelper.GetClickMoveSeparationDistance(entity, type, comps.worldStateRo, comps.assetLibrary);
                _destination = comps.worldStatePhysicsRo.GetPositionToMoveEntityToOtherEntity(player, entity, separation, false);
                if (InRange(entity)) { Complete(); return; }
            }
            var navigation = comps.worldClient.GetNavigationRo();
            if (!navigation.GetClosestPointOnNavMesh(_destination, .75f.ToFix(), out var end)
                || (end - _destination).GetMagnitude() > .75f.ToFix()) { Fail("nav.no_path"); return; }
            if (!AllowedPoint(end, comps)) { Fail("nav.out_of_movement"); return; }
            Path.Clear();
            if ((start - end).GetMagnitude() <= .12f.ToFix()) { Complete(); return; }
            if (!navigation.TryFindPath(start, end, Path) || Path.Count < 2
                || (Path[Path.Count - 1] - end).GetMagnitude() > .25f.ToFix())
            { Fail("nav.no_path"); return; }
            // Legal regions are circles. Validating all vertices also keeps connecting segments
            // inside them, so an obstacle detour cannot escape the player's movement radius.
            // The initial point is already the player's actual position; it can sit on the
            // native boundary slightly beyond our conservative planning margin.
            for (int i = 1; i < Path.Count; i++)
                if (!AllowedPoint(Path[i], comps)) { Fail("nav.out_of_movement"); return; }
            _waypoint = 1; _travelling = true;
            _lastProgress = start; _lastProgressTime = Time.unscaledTime;
            _nextVisibilityCheck = Time.unscaledTime + .2f;
            _combatZone = comps.unitCombatDbRo.GetCombatZoneEntityHandle(player);
            _anchor = comps.unitCombatDbRo.GetLastWorldPositionInCombat(player);
            _movementContext = comps.unitCombatDbRo.GetMovementContext(player);
            WorldModel.Application.Interactables.pendingInteraction.Reset();
            NavigationCursor.Announce(Loc.T(_target == null ? "nav.moving_cursor" : "scanner.moving", new { name = _target?.Name }));
        }

        private static void Fail(string key) { Clear(); NavigationCursor.Announce(Loc.T(key)); }

        private static void Complete()
        {
            Clear();
            NavigationCursor.Announce(Loc.T("nav.arrived"), interrupt: false);
        }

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
                var original = new FixVec2(_target.Position.x.ToFix(), _target.Position.z.ToFix());
                if ((comps.worldBoardDbRo.GetEntityPosition(entity) - original).GetMagnitude() > .75f.ToFix())
                { Fail("nav.route_changed"); return FixVec2.Zero; }
                if (InRange(entity)) { Complete(); return FixVec2.Zero; }
            }
            for (int i = _waypoint; i < Path.Count; i++)
                if (!AllowedPoint(Path[i], comps)) { Fail("nav.out_of_movement"); return FixVec2.Zero; }
            while (_waypoint < Path.Count && (Path[_waypoint] - current).GetMagnitude() <= .12f.ToFix()) _waypoint++;
            if (_waypoint == Path.Count) { Complete(); return FixVec2.Zero; }
            if ((current - _lastProgress).GetMagnitude() > .15f.ToFix())
            { _lastProgress = current; _lastProgressTime = Time.unscaledTime; }
            else if (Time.unscaledTime - _lastProgressTime > 1.5f) { Fail("nav.blocked"); return FixVec2.Zero; }
            var delta = Path[_waypoint] - current;
            var global = comps.assetLibrary.GetOrLoadGlobalGameData();
            var speed = _combatZone.IsValid ? global.GetPlayerCombatSpeed() : global.GetPlayerNonCombatSpeed();
            return delta.Normalize() * FixMath.Min(Fix.One, delta.GetMagnitude() / (speed * .1f.ToFix()));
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
                    // WalkDirection is already normalized in the same world compass as
                    // the cursor, scanner and wall tones: +X east, +Y (world +Z) north.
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
