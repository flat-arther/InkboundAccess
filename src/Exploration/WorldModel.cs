using System;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using InkboundAccess.Localization;
using InkboundAccess.Screens;
using ShinyShoe;
using ShinyShoe.Ares;
using ShinyShoe.SharedDataLoader;
using UnityEngine;
using Data = ShinyShoe.Ares.SharedSOs;

namespace InkboundAccess.Exploration
{
    // The WotR WorldModel adapter rewritten against Inkbound's own registries and viewer visibility.
    // Rebuilt on scanner actions, rather than searching Unity objects or allocating per frame.
    internal static class WorldModel
    {
        internal static ClientApplicationState Application;
        private static readonly Dictionary<string, string> AuthoredCategories = new Dictionary<string, string>();
        private static AssetLibrary _npcLibrary;
        private static readonly HashSet<string> CharacterInteractables = new HashSet<string>();
        private static readonly HashSet<int> LoggedFailures = new HashSet<int>();
        public static bool Available => Application != null && Application.GetGameFsmRo().GetGameState() == GameState.World
            && Application.GetNetworkRo().LocalEntityHandleInWorld.IsValid
            && Application.GetWorldClientRo().GetPredictedWorldStateRo().GetWorldBoardDBRo()
                .GetHasEntity(Application.GetNetworkRo().LocalEntityHandleInWorld)
            && Application.GetWorldClientRo().GetPredictedWorldStateRo().GetUnitCombatDBRo()
                .GetHasEntity(Application.GetNetworkRo().LocalEntityHandleInWorld);

        public static void Initialize()
        {
            string path = Path.Combine(Plugin.PluginDir, "assets", "scanner-interactables.json");
            if (!File.Exists(path)) return;
            if (!(Json.Parse(File.ReadAllText(path)) is Dictionary<string, object> entries)) return;
            foreach (var entry in entries)
                if (entry.Value is string category) AuthoredCategories[entry.Key] = category;
        }

        public static void Clear() => LoggedFailures.Clear();

        public static List<ScanItem> Collect(out Vector3 origin)
        {
            var app = Application;
            var world = app.GetWorldClientRo().GetPredictedWorldStateRo();
            var local = app.GetNetworkRo().LocalEntityHandleInWorld;
            var board = world.GetWorldBoardDBRo();
            var viewers = app.GetAppViewersDBRo();
            var library = app.AssetLibrary;
            GameText.Localization = app.GetLocalizationRo();
            origin = Position(local, world, viewers);
            var items = new List<ScanItem>();
            foreach (var handle in board.GetEntityInWorlds())
            {
                if (handle == local) continue;
                try
                {
                    var type = world.GetEntityDBRo().GetEntityType(handle, false);
                    if (type != EntityType.Unit && type != EntityType.Interactable && type != EntityType.Loot
                        && type != EntityType.Pickup && type != EntityType.Totem && type != EntityType.CombatZone) continue;
                    // The viewer is the game's visibility authority. Ignore unloaded/hidden entities.
                    if (!viewers.TryGetViewer<IDataViewerEntityGeneral>(handle, out var visual) || !visual.GetEntityVisible()) continue;
                    var item = Build(handle, type, local, world, library);
                    if (item == null) continue;
                    item.Position = Position(handle, world, viewers);
                    if (string.IsNullOrWhiteSpace(item.Name)) item.Name = Loc.T("scanner.unnamed");
                    items.Add(item);
                }
                catch (Exception e)
                {
                    if (LoggedFailures.Add(handle.Handle)) Plugin.Log.LogError($"[scanner:entity {handle}] {e}");
                }
            }
            return items;
        }

        private static Vector3 Position(EntityHandle handle, WorldState.IReadonly world, AppViewersDB.IReadonly viewers)
        {
            if (viewers.TryGetViewer<IDataViewerEntityTransform>(handle, out var viewer) && viewer.GetGameObject != null)
                return viewer.GetEntityWorldPosition().ToVector3();
            return world.GetWorldBoardDBRo().GetEntityPosition(handle).FixVec2ToVector3();
        }

        private static T GetData<T>(EntityHandle handle, WorldState.IReadonly world, AssetLibrary library) where T : class
        {
            if (world.GetScriptableObjectDBRo().TryGetGuid(handle, out string id) && library.TryGetData<T>(id, out var data, false))
                return data;
            return null;
        }

        private static ScanItem Build(EntityHandle handle, EntityType type, EntityHandle local, WorldState.IReadonly world, AssetLibrary library)
        {
            var item = new ScanItem { Id = handle.Handle };
            switch (type)
            {
                case EntityType.Unit:
                    var units = world.GetUnitCombatDBRo();
                    if (units.GetIsDead(handle) || units.IsPreSpawned(handle) || units.GetIsDespawned(handle)
                        || units.GetIsUnitSuspended(handle) || !UnitCombatDBHelper.GetUnitIsVisible(handle, units)) return null;
                    var unit = GetData<Data.UnitData>(handle, world, library);
                    item.Name = units.GetDisplayName(handle);
                    if (string.IsNullOrWhiteSpace(item.Name)) item.Name = GameText.Key(unit?.NameKey);
                    if (world.GetRespawnOrbDBRo().GetHasEntity(handle)) item.Nodes.Add("items.revival");
                    else if (unit != null && unit.IsGroundGunk)
                        item.Nodes.Add(unit.IsCombatZoneBlight ? "combat.blight" : "combat.ground");
                    else
                    {
                        item.Nodes.Add(!string.IsNullOrEmpty(units.GetPlayerId(handle)) ? "units.players"
                            : units.GetTeam(handle).HasFlag(Team.Enemy) ? "units.enemies" : "units.characters");
                    }
                    break;
                case EntityType.Interactable:
                    if (!InteractableHelper.TryGetInteractableData(handle, world.GetInteractableDBRo(), library, out var interactable)) return null;
                    item.Name = GameText.Key(interactable.NameKey);
                    item.Description = GameText.Key(interactable.DescriptionKey);
                    Classify(interactable, library, item.Nodes);
                    if (!InteractableHelper.TryGetCanInteractInCurrentState(interactable, handle, local, world.GetInteractableDBRo(), out bool canInteract)
                        || !canInteract) item.State = Loc.T("scanner.unavailable");
                    break;
                case EntityType.Loot:
                    if (!LootFilterHelper.ShouldLootBeVisibleToPlayer(local, handle, Application.GetWorldClientRo().GetWorldEngineRo(), world, library)) return null;
                    if (library.TryGetData<Data.IItemable>(world.GetLootDBRo().GetItemDataId(handle), out var loot, false))
                    {
                        item.Name = GameText.Key(loot.NameKey);
                        item.Description = GameText.Key(loot.DescriptionKey);
                        item.Nodes.Add(loot.EntityType == EntityType.HealthPod ? "items.healing" : "items.loot");
                    }
                    else item.Nodes.Add("items.loot");
                    break;
                case EntityType.Pickup:
                    var pickups = world.GetPickupDBRo();
                    if (pickups.TryGetIsRemoved(handle, out bool removed) && removed) return null;
                    if (!pickups.TryGetPickupDataGuid(handle, out string pickupId)
                        || !library.TryGetData<Data.PickupData>(pickupId, out var pickup, false)) return null;
                    item.Name = GameText.Key(pickup.NameKey);
                    item.Description = GameText.Key(pickup.DescriptionKey);
                    item.Nodes.Add(pickup.IsPrimaryPickupOrb ? "items.orbs" : "items.pickups");
                    if (pickups.TryGetTurnCountUntilRemoved(handle, out int turns) && turns > 0)
                        item.State = Loc.T("scanner.turns_remaining", new { turns });
                    break;
                case EntityType.Totem:
                    var totem = GetData<Data.TotemData>(handle, world, library);
                    item.Name = GameText.Key(totem?.NameKey);
                    item.Description = GameText.Key(totem?.DescriptionKey);
                    item.Nodes.Add("combat.totems");
                    break;
                case EntityType.CombatZone:
                    // An area entry, not an interactable. Do not expose future enemy waves or rewards.
                    item.Name = Loc.T("scanner.combat_area");
                    item.Nodes.Add("combat.areas");
                    break;
            }
            return item;
        }

        private static void Classify(Data.InteractableData data, AssetLibrary library, List<string> nodes)
        {
            // IsNpcInteractable is also set on route markers (including Normal Battle).
            // NPC dialogue definitions explicitly link the interactables belonging to characters.
            if (!ReferenceEquals(_npcLibrary, library))
            {
                CharacterInteractables.Clear();
                foreach (var npc in library.GetDataList<Data.NpcDialogueData>())
                    if (npc.Interactable != null && !npc.UseNarratorDialogueDisplay)
                        CharacterInteractables.Add(npc.Interactable.Guid);
                _npcLibrary = library;
            }
            if (CharacterInteractables.Contains(data.Guid)) nodes.Add("units.characters");
            if (data.IsSegmentPortal || data.StageToTransitionTo != null) nodes.Add("travel.portals");
            if (data.TryGetMerchantData(out var merchant)) nodes.Add("items.merchants");
            if (data.EquipmentModificationActionWrappers.Count > 0) nodes.Add("items.modifications");
            if (data.ItemDraftData != null) nodes.Add("items.vestiges");
            if (data.PassiveUpgradeDraftData != null) nodes.Add("items.stats");
            if (data.AbilityDraftData != null || data.AbilityUpgradeDraftData != null || data.AbilityAscensionDraftData != null)
                nodes.Add("items.bindings");
            if (data.GetExclusiveLootTableData() != null || data.GetSharedLootTableData() != null) nodes.Add("items.chests");
            if (data.TryGetInteractionStateMachine(out var machine, false) && machine.IsVotingChoice()
                && !nodes.Contains("travel.portals")) nodes.Add("travel.choices");
            if (AuthoredCategories.TryGetValue(data.Guid, out string authored) && !nodes.Contains(authored)) nodes.Add(authored);
            if (nodes.Count == 0) nodes.Add("environment.other");
        }
    }

    [HarmonyPatch(typeof(InteractableSystem.Components), nameof(InteractableSystem.Components.Init))]
    internal static class ScannerWorldPatch
    {
        [HarmonyPostfix]
        private static void Postfix(ClientApplicationState appState)
        {
            try { WorldModel.Application = appState; }
            catch (Exception e) { Plugin.Log.LogError($"[scanner:world] {e}"); }
        }
    }
}
