using System.Collections.Generic;
using FixedPointy;
using ShinyShoe;
using ShinyShoe.Ares;
using UnityEngine;

namespace InkboundAccess.Exploration
{
    // Speech and Enter resolve the same fresh target on Unity's thread. Native code owns
    // eligibility, proximity distances (including overrides), and nearest separation.
    internal static class InteractionTarget
    {
        internal static bool Allowed
        {
            get
            {
                if (!NavigationCursor.Active || NavigationCursor.Aiming) return false;
                var app = WorldModel.Application;
                var player = app.UnityEntities.GetWorldUnitController(NavigationCursor.Player);
                return player != null && !player.CutsceneMode && app.Movement.IsMovementAllowed
                    && !app.RunSim.IsMovementInputLocked && !app.GamepadUIContextSystem.Mode.BlocksWorldInputs()
                    && !app.Screens.IsAnyScreenBlockingInput(app.Screens)
                    && WorldEngineHelper.EvalMovementAllowed(NavigationCursor.World, NavigationCursor.Player,
                        NavigationCursor.World.GetUnitCombatDBRo().GetMovementContext(NavigationCursor.Player));
            }
        }

        internal static ScanItem Resolve()
        {
            if (!Allowed) return null;
            var app = WorldModel.Application;
            // Own this context only for this call; never retain a pooled native callback context.
            var comps = new InteractableSystem.Components();
            int previousCount = app.Interactables.NumProximityInteractablesInRange;
            try
            {
                comps.Init(app, GameState.World);
                var candidates = new List<(EntityHandle entityHandle, EntityType entityType)>();
                var type = EntityType.None;
                var nearest = InteractableSystem.FindEntitiesWithinRange(comps, NavigationCursor.Player,
                    NavigationCursor.Player, Fix.MaxValue, EntityHandle.InvalidEntity, candidates, ref type);
                var items = WorldModel.Collect(out var unused);

                bool InRange(EntityHandle entity)
                {
                    int index = candidates.FindIndex(c => c.entityHandle == entity);
                    if (index < 0) return false;
                    var candidateType = candidates[index].entityType;
                    var world = candidateType == EntityType.Interactable ? comps.worldStateRoPredicted : comps.worldStateRo;
                    // Native cycling includes sibling voting choices outside reach. Review must
                    // not grant those the in-range preference requested for accessible interaction.
                    return WorldEngineHelper.AreEntitiesWithinProximityInteractRange(NavigationCursor.Player,
                        entity, candidateType, world, comps.assetLibrary, out var separation);
                }

                var contacts = new List<EntityHandle>();
                var camera = Camera.main;
                if (camera != null)
                {
                    var ray = camera.ScreenPointToRay(camera.WorldToScreenPoint(NavigationCursor.Position.FixVec2ToVector3()));
                    // Use the native mouse selection shapes at our world cursor, without moving
                    // the physical pointer or submitting input to the desktop.
                    ((WorldStatePhysics)comps.worldStateRo.GetPhysicsRo()).physicsSystemImpl.RayCast3D(
                        true, ray.origin, ray.direction, contacts);
                }
                contacts.RemoveAll(entity => !InRange(entity) || !items.Exists(item => item.Id == entity.Handle));
                contacts.Sort((a, b) => SelectionHelper.SortEntityMouseInteractionPriority(comps.entityDbRo, comps.pickupDbRo, a, b));
                if (contacts.Count > 0) return items.Find(item => item.Id == contacts[0].Handle);

                if (Scanner.SelectedId.HasValue)
                {
                    var selected = new EntityHandle(Scanner.SelectedId.Value);
                    if (InRange(selected))
                    {
                        var item = items.Find(i => i.Id == selected.Handle);
                        if (item != null) return item;
                    }
                }
                return nearest.IsValid ? items.Find(item => item.Id == nearest.Handle) : null;
            }
            finally
            {
                // FindEntitiesWithinRange also counts choices for native UI; this read must
                // not change that UI's state or keep any context references after the call.
                app.Interactables.NumProximityInteractablesInRange = previousCount;
                comps.Deinit();
            }
        }
    }
}
