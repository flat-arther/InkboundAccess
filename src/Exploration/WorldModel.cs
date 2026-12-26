using System;
using System.Collections.Generic;
using System.IO;
using FixedPointy;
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
        private static readonly Dictionary<string, string> AuthoredNames = new Dictionary<string, string>();
        private static AssetLibrary _npcLibrary;
        private static readonly HashSet<string> CharacterInteractables = new HashSet<string>();
        private static readonly HashSet<int> LoggedFailures = new HashSet<int>();
        private static readonly List<Renderer> InteractableRenderers = new List<Renderer>();
        public static bool Available => Application != null && Application.GetGameFsmRo().GetGameState() == GameState.World
            && Application.GetNetworkRo().LocalEntityHandleInWorld.IsValid
            && Application.GetWorldClientRo().GetPredictedWorldStateRo().GetWorldBoardDBRo()
                .GetHasEntity(Application.GetNetworkRo().LocalEntityHandleInWorld)
            && Application.GetWorldClientRo().GetPredictedWorldStateRo().GetUnitCombatDBRo()
                .GetHasEntity(Application.GetNetworkRo().LocalEntityHandleInWorld);

        public static void Initialize()
        {
            LoadMap("scanner-interactables.json", AuthoredCategories);
            LoadMap("scanner-names.json", AuthoredNames);
            WorldDescriptions.Initialize();
        }

        internal static void LoadMap(string file, Dictionary<string, string> target)
        {
            string path = Path.Combine(Plugin.PluginDir, "assets", file);
            if (!File.Exists(path)) return;
            if (!(Json.Parse(File.ReadAllText(path)) is Dictionary<string, object> entries)) return;
            foreach (var entry in entries)
                if (entry.Value is string value) target[entry.Key] = value;
        }

        public static void Clear() { LoggedFailures.Clear(); ScannerTelegraphs.Clear(); }

        public static List<ScanItem> Collect(out Vector3 origin, bool includeTelegraphs = false, bool includeLocal = false,
            Vector3? comparisonOrigin = null, bool includeZoneDetails = false, bool limitToArea = true)
        {
            var app = Application;
            var world = app.GetWorldClientRo().GetPredictedWorldStateRo();
            var local = app.GetNetworkRo().LocalEntityHandleInWorld;
            var board = world.GetWorldBoardDBRo();
            var area = limitToArea ? CombatArea.ForPlayer(world, local) : default;
            var viewers = app.GetAppViewersDBRo();
            var library = app.AssetLibrary;
            var narrative = limitToArea ? NarrativeArea.ForPlayer(world, local, library) : default;
            var cursorRoom = RoomPassages.FollowedRoom(world);
            GameText.Localization = app.GetLocalizationRo();
            origin = comparisonOrigin ?? Position(local, world, viewers);
            var contacts = new List<EntityHandle>();
            if (includeTelegraphs) world.GetPhysicsRo().OverlapPointCollision2D(
                comparisonOrigin.HasValue ? new FixVec2(origin.x.ToFix(), origin.z.ToFix()) : board.GetEntityPosition(local), contacts);
            var items = new List<ScanItem>();
            var markers = QuestMarkers.Collect(app, world);
            foreach (var handle in board.GetEntityInWorlds())
            {
                if (handle == local && !includeLocal) continue;
                try
                {
                    var type = world.GetEntityDBRo().GetEntityType(handle, false);
                    bool markerDecoration = type == EntityType.Decoration && markers.ContainsKey(handle.Handle);
                    if (!markerDecoration && type != EntityType.Unit && type != EntityType.Interactable && type != EntityType.Loot
                        && type != EntityType.Pickup && type != EntityType.Totem && type != EntityType.CombatZone) continue;
                    if (area.Active && (type == EntityType.CombatZone ? handle != area.Zone
                        : !area.Allows(board.GetEntityPosition(handle)))) continue;
                    if (!narrative.Allows(board.GetEntityPosition(handle))) continue;
                    if (!viewers.TryGetViewer<IDataViewerEntityGeneral>(handle, out var visual) || !IsVisible(visual)) continue;
                    var item = markerDecoration ? new ScanItem { Id = handle.Handle } : Build(handle, type, local, world, library, cursorRoom);
                    if (item == null) continue;
                    item.Position = Position(handle, world, viewers);
                    if (markers.TryGetValue(handle.Handle, out var marker)) QuestMarkers.Apply(item, marker);
                    // Cursor hits need the center and radius. Scanner entries point to the nearest edge.
                    if (includeTelegraphs && item.IsPickup) item.IsZone = true;
                    if (!item.IsZone) item.Footprint = Footprint(handle, type, world);
                    // Match object inspection: native point contacts, then the copied footprint.
                    if (includeTelegraphs && !item.IsZone) item.IsHere = contacts.Contains(handle) || item.Contains(origin);
                    if (includeTelegraphs && (item.IsPickup || type == EntityType.CombatZone))
                    {
                        var center = board.GetEntityPosition(handle);
                        var radius = item.PickupRadius ?? world.GetCombatZoneDBRo().GetFenceRadius(handle);
                        var edge = ZoneBoundary.Circle(new ZoneBoundary.Point(origin.x, origin.z),
                            new ZoneBoundary.Point(center.X.ToFloat(), center.Y.ToFloat()), radius.ToFloat());
                        item.IsHere = (new FixVec2(origin.x.ToFix(), origin.z.ToFix()) - center).GetMagnitude() <= radius;
                        item.Position = new Vector3((float)edge.X, item.Position.y, (float)edge.Z);
                        // Rounding a diagonal edge to cursor coordinates can put Home just outside.
                        if (item.IsPickup && (new FixVec2(item.Position.x.ToFix(), item.Position.z.ToFix()) - center).GetMagnitude() > radius)
                        {
                            var inset = ZoneBoundary.Circle(new ZoneBoundary.Point(origin.x, origin.z),
                                new ZoneBoundary.Point(center.X.ToFloat(), center.Y.ToFloat()), radius.ToFloat() - .001f);
                            item.Position = new Vector3((float)inset.X, item.Position.y, (float)inset.Z);
                        }
                    }
                    if (string.IsNullOrWhiteSpace(item.Name)) item.Name = Loc.T("scanner.unnamed");
                    // Units are numbered by UnitNames; other objects free their numbers once gone.
                    if (type != EntityType.Unit)
                        item.Name = Combat.IdentityNames.Object(handle, item.Name, world,
                            other => StillPresent(other, world, local, library));
                    if (type == EntityType.Interactable)
                        item.Name = VotingChoices.Annotate(item.Name, handle,
                            app.GetWorldClientRo().GetWorldStateRo(), local, library);
                    items.Add(item);
                }
                catch (Exception e)
                {
                    if (LoggedFailures.Add(handle.Handle)) Plugin.Log.LogError($"[scanner:entity {handle}] {e}");
                }
            }
            RoomZones.Add(items, world, local, origin, cursorRoom, compareAtOrigin: comparisonOrigin.HasValue);
            // Exits can lie inside the fence. Exclude them from scanner and sonar alike.
            if (limitToArea && NavigationCursor.InCombat) items.RemoveAll(item => item.In("travel"));
            MovementAnchor.Add(items, world, local, origin);
            if (includeTelegraphs) ScannerTelegraphs.Add(items, world, local, comparisonOrigin, includeZoneDetails);
            return items;
        }

        internal static bool IsVisible(IDataViewerEntityGeneral visual)
        {
            if (!visual.GetEntityVisible()) return false;
            if (visual is WorldInteractableController interactable)
            {
                // NPC hiding animations disable only the body; the entity root stays active.
                if (interactable.IsHiddenForCombat || interactable.IsDismissedAndHiding
                    || interactable.InteractableControllerExtension?.IsHiding == true) return false;
                if (interactable.BodyVisual != null && !interactable.BodyVisual.gameObject.activeInHierarchy) return false;
                // Interaction FX can hide arbitrary child objects without setting BodyVisual or NPC hiding flags
                // (including the prologue's Nib & Bin copies and future battle markers).
                interactable.GetComponentsInChildren(true, InteractableRenderers);
                if (InteractableRenderers.Count > 0)
                {
                    bool hasVisibleRenderer = false;
                    foreach (var renderer in InteractableRenderers)
                        if (renderer.enabled && renderer.gameObject.activeInHierarchy)
                        {
                            hasVisibleRenderer = true;
                            break;
                        }
                    InteractableRenderers.Clear();
                    if (!hasVisibleRenderer) return false;
                }
            }
            return true;
        }

        // Units use the targeting radius their hit and range tests use; other objects their blocking collider.
        internal static ScanFootprint Footprint(EntityHandle handle, EntityType type, WorldState.IReadonly world)
            => type == EntityType.Unit
                ? ScanFootprint.Circle(world.GetUnitCombatDBRo().GetTargetingRadius(handle).ToFloat())
                : ScanFootprint.Collider(world, handle);

        private static Vector3 Position(EntityHandle handle, WorldState.IReadonly world, AppViewersDB.IReadonly viewers)
        {
            if (viewers.TryGetViewer<IDataViewerEntityTransform>(handle, out var viewer) && viewer.GetGameObject != null)
                return viewer.GetEntityWorldPosition().ToVector3();
            return world.GetWorldBoardDBRo().GetEntityPosition(handle).FixVec2ToVector3();
        }

        internal static T GetData<T>(EntityHandle handle, WorldState.IReadonly world, AssetLibrary library) where T : class
        {
            if (world.GetScriptableObjectDBRo().TryGetGuid(handle, out string id) && library.TryGetData<T>(id, out var data, false))
                return data;
            return null;
        }

        private static ScanItem Build(EntityHandle handle, EntityType type, EntityHandle local, WorldState.IReadonly world,
            AssetLibrary library, EntityHandle cursorRoom)
        {
            var item = new ScanItem { Id = handle.Handle };
            switch (type)
            {
                case EntityType.Unit:
                    var units = world.GetUnitCombatDBRo();
                    bool player = !string.IsNullOrEmpty(units.GetPlayerId(handle));
                    if (units.GetIsDead(handle) || units.IsPreSpawned(handle) || units.GetIsDespawned(handle)
                        || (!player && units.GetIsUnitSuspended(handle)) || !UnitCombatDBHelper.GetUnitIsVisible(handle, units)) return null;
                    var unit = GetData<Data.UnitData>(handle, world, library);
                    item.Name = Combat.UnitNames.Get(handle, world, library, "scanner.unnamed");
                    if (player)
                    {
                        // Match native overhead priority. Keep visible suspended players
                        // reviewable so their disconnected state can be read.
                        var properties = world.GetPlayerPropertyDBRo();
                        item.PlayerActivity = units.GetIsUnitSuspended(handle) ? Loc.T("player.activity.disconnected")
                            : properties.GetIsChatting(handle) ? Loc.T("player.activity.typing")
                            : properties.GetIsSubmittingFeedback(handle) ? Loc.T("player.activity.feedback") : null;
                    }
                    if (world.GetRespawnOrbDBRo().GetHasEntity(handle)) item.Nodes.Add("items.revival");
                    else if (unit != null && unit.IsGroundGunk)
                        item.Nodes.Add(unit.IsCombatZoneBlight ? "combat.blight" : "combat.ground");
                    else
                    {
                        item.Nodes.Add(player ? "units.allies"
                            : units.GetTeam(handle).HasFlag(Team.Enemy) ? "units.enemies" : "units.characters");
                    }
                    break;
                case EntityType.Interactable:
                    if (!InteractableHelper.TryGetInteractableData(handle, world.GetInteractableDBRo(), library, out var interactable)) return null;
                    if (InteractableUsedUp(handle, interactable, world, local)) return null;
                    if (!RoomPassages.AvailableHere(handle, interactable, world, library, local, cursorRoom)) return null;
                    bool hasState = InteractableHelper.TryGetCurrentInteractionStateHandle(interactable, handle, local,
                        world.GetInteractableDBRo(), out var machine, out var state);
                    ReadInteractableText(handle, interactable, world, library, Application.GetLocalizationRo(), item);
                    if (hasState && interactable.HasCurrencyCost() && machine.ShouldShowCost(state))
                        item.Description = Message.Join("\n", Message.Raw(InteractableCost(interactable)),
                            Message.Raw(item.Description)).Resolve();
                    // Authored data IDs identify unnamed entrances and hub scenery. Game wording wins.
                    if (string.IsNullOrWhiteSpace(item.Name) && AuthoredNames.TryGetValue(interactable.Guid, out string nameKey))
                        item.Name = Loc.T(nameKey);
                    Classify(interactable, library, item);
                    if (!InteractableHelper.TryGetCanInteractInCurrentState(interactable, handle, local, world.GetInteractableDBRo(), out bool canInteract)
                        || !canInteract) item.State = Loc.T("scanner.unavailable");
                    break;
                case EntityType.Loot:
                    if (!LootFilterHelper.ShouldLootBeVisibleToPlayer(local, handle, Application.GetWorldClientRo().GetWorldEngineRo(), world, library)) return null;
                    if (library.TryGetData<Data.IItemable>(world.GetLootDBRo().GetItemDataId(handle), out var loot, false))
                    {
                        item.Name = GameText.Key(loot.NameKey);
                        item.Description = DescribeItem(handle, loot, local, world, library);
                        if (loot is Data.EquipmentData equipment)
                            item.LootCue = IsFish(library, loot.Guid) ? "LootFish" : EquipmentCue(equipment);
                        item.Nodes.Add(loot.EntityType == EntityType.HealthPod ? "items.healing" : "items.loot");
                    }
                    else item.Nodes.Add("items.loot");
                    break;
                case EntityType.Pickup:
                    var pickups = world.GetPickupDBRo();
                    if (pickups.TryGetIsRemoved(handle, out bool removed) && removed) return null;
                    if (!pickups.TryGetPickupDataGuid(handle, out string pickupId)
                        || !library.TryGetData<Data.PickupData>(pickupId, out var pickup, false)) return null;
                    item.PickupRadius = InteractableHelper.GetInteractionDistance(handle, type, true, world, library);
                    item.Name = GameText.Key(pickup.NameKey);
                    using (PickupLocalizationContext.GetFromPool(local, handle, library, world, out var pickupContext))
                        item.Description = GameText.Format(pickup.DescriptionKey, pickupContext);
                    item.Nodes.Add(pickup.IsPrimaryPickupOrb ? "items.orbs" : "items.pickups");
                    if (pickups.TryGetTurnCountUntilRemoved(handle, out int turns) && turns > 0)
                        item.State = Loc.T(turns == 1 ? "scanner.turn_remaining" : "scanner.turns_remaining", new { turns });
                    break;
                case EntityType.Totem:
                    if (!world.GetTotemDBRo().TryGetTotemDataGuid(handle, out var totemId)
                        || !library.TryGetData<Data.TotemData>(totemId, out var totem, false)) return null;
                {
                    item.Name = WorldObjectNames.Totem(totem);
                    string native;
                    using (UnitEntityLocalizationContext.GetFromPool(local, local, DamagePreviewType.TotemState, library, world, out var totemContext))
                        native = GameText.Format(totem?.DescriptionKey, totemContext);
                    // Totems sit with their creator's side: the shared aura range first, then each
                    // active aura and who it currently affects.
                    var combatUnits = world.GetUnitCombatDBRo();
                    bool owned = world.GetTotemDBRo().TryGetCreatorUnitHandle(handle, out var creator) && combatUnits.GetHasEntity(creator);
                    var parts = new List<Message>();
                    if (owned)
                    {
                        var auras = new List<Combat.AuraZones.Zone>(Combat.AuraZones.Active(world, handle, creator, totem));
                        if (auras.Count > 0) parts.Add(Message.Raw(Loc.T("scanner.totem_aura_range", new { radius = totem.AuraRange.ToFloat().ToString("0.#", System.Globalization.CultureInfo.CurrentCulture) })));
                        foreach (var aura in auras)
                        {
                            parts.Add(Message.Raw(GameText.Key(aura.Aura.NameKey)));
                            parts.Add(Message.Raw(Combat.ZoneDetails.Affecting(world, target => Combat.AuraZones.Affects(aura, target, world))));
                        }
                    }
                    parts.Add(Message.MaybeRaw(native));
                    item.Description = Message.Join("\n", parts.ToArray()).Resolve();
                    bool enemy = owned && TeamAlignmentHelper.GetTeamAlignment(combatUnits.GetTeam(creator), combatUnits.GetTeam(local)) == TeamAlignment.Opponent;
                    item.Nodes.Add(enemy ? "units.enemies" : "units.allies");
                    break;
                }
                case EntityType.CombatZone:
                    // An area entry, not an interactable. Do not expose future enemy waves or rewards.
                    // Finished zones can retain their viewer/root. Keep initial and active zones,
                    // but let the native FINAL phase remove resolved encounter boundaries.
                    if (CombatZoneDBHelper.IsCombatFinished(handle, world.GetCombatZoneDBRo())) return null;
                    item.IsZone = true;
                    item.Name = Loc.T("scanner.combat_area");
                    item.Nodes.Add("combat.areas");
                    break;
            }
            return item;
        }

        // Whether an object still exists for numbering. Mirrors Build's removal rules only;
        // temporary hiding (combat area, hidden for combat, out of view) keeps its number.
        internal static bool StillPresent(EntityHandle handle, WorldState.IReadonly world, EntityHandle local, AssetLibrary library)
        {
            try
            {
                if (!world.GetWorldBoardDBRo().GetHasEntity(handle)) return false;
                switch (world.GetEntityDBRo().GetEntityType(handle, false))
                {
                    case EntityType.Interactable:
                        return InteractableHelper.TryGetInteractableData(handle, world.GetInteractableDBRo(), library, out var data)
                            && !InteractableUsedUp(handle, data, world, local);
                    case EntityType.Loot:
                        return Application != null && LootFilterHelper.ShouldLootBeVisibleToPlayer(local, handle,
                            Application.GetWorldClientRo().GetWorldEngineRo(), world, library);
                    case EntityType.Pickup:
                        return !(world.GetPickupDBRo().TryGetIsRemoved(handle, out bool removed) && removed);
                    case EntityType.CombatZone:
                        return !CombatZoneDBHelper.IsCombatFinished(handle, world.GetCombatZoneDBRo());
                    default:
                        return true;
                }
            }
            catch (Exception e)
            {
                if (LoggedFailures.Add(handle.Handle)) Plugin.Log.LogError($"[scanner:present {handle}] {e}");
                return true;
            }
        }

        private static bool InteractableUsedUp(EntityHandle handle, Data.InteractableData interactable,
            WorldState.IReadonly world, EntityHandle local)
        {
            // Check all authored states so a Sea Breach choice stays hidden after it is used.
            if (interactable.TryGetInteractionStateMachine(out var interaction, false)
                && interaction.GetStates().Exists(entry => entry.IsAvailableForEventChoice())
                && !interaction.GetStates().Exists(entry => entry.CanInteract())) return true;
            // Resolve native per-player state, rather than treating a retained mesh as
            // an available interaction. Open passages are handled separately.
            return InteractableHelper.TryGetCurrentInteractionStateHandle(interactable, handle, local,
                    world.GetInteractableDBRo(), out var machine, out var state)
                && machine.TryGetStateWrapper(state, out var wrapper, false)
                && (InteractableLifecycle.IsSpent(machine.name, wrapper.GetState().GetStateName(), wrapper.CanInteract())
                    || IsFinalState(machine, wrapper));
        }

        // A non-interactable state the machine enters through a transition and never leaves,
        // such as an opened Stylish Treasure or a used healing fountain. States without incoming
        // transitions (portal, run entrance and purchase states) are set directly by the game
        // and may be temporary, so they are not treated as used up.
        private static bool IsFinalState(Data.InteractionStateMachine machine, Data.InteractionStateWrapper wrapper)
        {
            if (wrapper.CanInteract()) return false;
            var state = wrapper.GetHandle();
            bool entered = false;
            foreach (var transition in machine.transitions)
            {
                if (transition.GetStateHandleFrom().Equals(state)) return false;
                if (transition.GetStateHandleTo().Equals(state)) entered = true;
            }
            return entered;
        }

        internal static string DescribeItem(EntityHandle handle, Data.IItemable item, EntityHandle local,
            WorldState.IReadonly world, AssetLibrary library)
        {
            if (item is Data.EquipmentData equipment)
            {
                using (EquipmentDataLocalizationContext.GetFromPool(local, equipment, handle, DamagePreviewType.EquipmentData,
                    world, library, out var context))
                    return GameText.Format(equipment.DescriptionKey, context);
            }
            using (UnitEntityLocalizationContext.GetFromPool(local, local, DamagePreviewType.None, library, world, out var context))
                return GameText.Format(item.DescriptionKey, context);
        }

        private static string InteractableCost(Data.InteractableData data)
        {
            var costs = new Dictionary<CurrencyType, long>();
            CurrencyHelper.GetCurrencyTypeToCostMap(data.CurrencyCost, costs);
            var amounts = new List<Message>();
            foreach (var cost in costs)
            {
                if (cost.Value <= 0) continue;
                string currency = cost.Key switch
                {
                    CurrencyType.Run => GameIcons.CurrencyName("RunCurrency", cost.Value),
                    CurrencyType.Gold => GameIcons.CurrencyName("GoldCurrency", cost.Value),
                    CurrencyType.Trinket => Loc.T("conversation.currency.TrinketCurrency"),
                    CurrencyType.PremiumCurrency => Loc.T("icon.vault_dust"),
                    _ => null,
                };
                if (currency != null)
                    amounts.Add(Message.Raw(Loc.T("format.resource_cost", new { amount = cost.Value, resource = currency })));
            }
            return amounts.Count == 0 ? null : Loc.T("scanner.cost", new { cost = Message.Join("\n", amounts.ToArray()) });
        }

        internal static string InteractableName(EntityHandle handle, WorldState.IReadonly world,
            AssetLibrary library, LocalizationSystem.State.IReadonly localization, WorldStateChangeChannelingStarted vote = null)
        {
            if (!InteractableHelper.TryGetInteractableData(handle, world.GetInteractableDBRo(), library, out var data))
            {
                string fallback = GameText.Key(vote?.VillainData?.NameKey);
                if (string.IsNullOrWhiteSpace(fallback)) fallback = GameText.Key(vote?.Chunk?.interactableNameLeadingToChunkOverride);
                return string.IsNullOrWhiteSpace(fallback) ? GameText.Key(vote?.Stage?.NameKey) : fallback;
            }
            var item = new ScanItem();
            ReadInteractableText(handle, data, world, library, localization, item, vote);
            if (string.IsNullOrWhiteSpace(item.Name) && AuthoredNames.TryGetValue(data.Guid, out var key))
                item.Name = Loc.T(key);
            if (string.IsNullOrWhiteSpace(item.Name)) item.Name = GameText.Key(vote?.Stage?.NameKey);
            var local = Application?.GetNetworkRo().LocalEntityHandleInWorld ?? default;
            return Combat.IdentityNames.Object(handle, item.Name, world,
                other => StillPresent(other, world, local, library));
        }

        private static void ReadInteractableText(EntityHandle handle, Data.InteractableData data,
            WorldState.IReadonly world, AssetLibrary library, LocalizationSystem.State.IReadonly localization,
            ScanItem item, WorldStateChangeChannelingStarted vote = null)
        {
            // Daily Challenge selectors use OverheadClassSelectDisplay instead of hover text.
            var aspect = data.DailyChallengeClass;
            if (aspect != null)
            {
                item.Name = GameText.Key(aspect.NameKey);
                var id = world.GetInteractableDBRo().GetAuxDataGuid(handle);
                if (!string.IsNullOrEmpty(id) && library.TryGetData<Data.TrinketData>(id, out var trinket, false))
                {
                    using (TrinketDataLocalizationContext.GetFromPool(handle, trinket,
                        DamagePreviewType.TrinketData, world, library, out var context))
                        item.Description = Loc.T("daily_challenge.trinket", new
                        {
                            name = GameText.Key(trinket.NameKey),
                            description = GameText.Prepared(localization.LocalizeSafe(trinket.DescriptionKey), context)
                        });
                }
                return;
            }

            // Boss choices intentionally have empty hover labels. The native overhead UI
            // replaces those labels with a separate pending-boss preview panel.
            var villain = data.VillainData;
            if (villain != null && (vote?.VillainData != null
                || world.GetWorldGenerationDBRo().TryFindPendingVillain(villain.Guid, out var pendingVillain)))
            {
                item.Name = GameText.Key(villain.NameKey);
                if (DifficultyHelper.TryGetBossChallengeBuffAffix(villain.VillainUnit, world, library, out var buff)
                    && buff?.StatusEffectData != null)
                {
                    var effect = buff.StatusEffectData;
                    using (StatusEffectDataLocalizationContext.GetFromPool(effect, handle, handle, world, library, out var context))
                        item.Description = Message.Join("\n", Message.Raw(GameText.Key(effect.NameKey)),
                            Message.Raw(GameText.Format(effect.DescriptionKey, context))).Resolve();
                }
                else item.Description = GameText.Key(villain.DescriptionKey);
                return;
            }
            item.Name = GameText.Key(OverheadScreen.GetInteractableHoverTextKey(
                handle, data, world, localization, library));
            item.Description = GameText.Key(data.DescriptionKey);
            if (string.IsNullOrWhiteSpace(item.Name) && data.StageToTransitionTo != null)
            {
                item.Name = GameText.Key(data.StageToTransitionTo.NameKey);
                item.Description = GameText.Key(data.StageToTransitionTo.DescriptionKey);
            }

            if (string.IsNullOrEmpty(data.GameplayTagForChunkSelection)) return;
            world.GetWorldGenerationDBRo().TryGetPendingChunkChoiceForInteractable(handle, out var choice);
            var chunk = vote?.Chunk;
            if (chunk == null && (choice == null
                || !library.TryGetData<Data.WorldGen.Chunk>(choice.GetChunkGuid(), out chunk, false))) return;

            // Match OverheadScreen.TryUpdateNodeDisplay: an override keeps the base description;
            // otherwise combat rewards replace the description, never the entrance title.
            string titleKey = data.NameKey;
            string overrideKey = chunk.interactableNameLeadingToChunkOverride;
            if (!string.IsNullOrEmpty(overrideKey)
                && overrideKey != "EmptyString-00000000-00000000000000000000000000000000")
                titleKey = overrideKey;
            else if (choice != null && choice.GetCombatRewardInteractables().Count > 0)
            {
                var descriptor = ShinyShoe.Ares.WorldGenRuntime.StageGeneratorConnectionDescriptorHelper
                    .ConnectionDescriptorWithGuid(choice.GetGameplayTag(), library);
                if (descriptor?.StageGameplayTagData != null && string.IsNullOrWhiteSpace(GameText.Key(titleKey)))
                    titleKey = descriptor.StageGameplayTagData.DisplayNameKey;
                // Same table and count template as OverheadUI.prefab's multipleRewardsFormat.
                var format = new UnityEngine.Localization.LocalizedString
                {
                    TableReference = new Guid("57086d23673b5c048ae74bbf460b3a8a"),
                    TableEntryReference = "UI_OverheadScreen_MultipleRewards",
                };
                item.Description = TextUtil.StripRichText(OverheadScreen.GetCondensedLocalizedRewards(
                    choice, format, localization, library));
            }
            item.Name = GameText.Key(titleKey);
        }

        internal static bool IsFish(AssetLibrary library, string itemId) =>
            library.TryGetData<Data.LootListData>("BhXuVmxK", out var fish, false)
            && LootHelper.DoesLootListContainLoot(fish, itemId);

        private static string EquipmentCue(Data.EquipmentData equipment)
        {
            if (equipment.EquipmentType == EquipmentType.Accessory) return "LootVestige";
            // Plot items also occupy consumable slots. SmallHealthPotion
            // is the one potion outside the standard Potion_ asset family.
            if (equipment.EquipmentType == EquipmentType.WorldItem && equipment.CanConsume
                && (equipment.name == "SmallHealthPotion" || equipment.name.StartsWith("Potion_", StringComparison.Ordinal)))
                return "LootPotion";
            return null;
        }

        // Currency containers share the ordinary chest loot-table path. Only the
        // interactable has this identity, never the currency it drops.
        private static string ContainerCue(string id, string machine)
        {
            switch (id)
            {
                case "85XMqpeF": case "6EyXKDCv": case "vk8eg0sh": case "WKw0v7Pf": return "LootFishingSpot";
                case "YLTF4N73": case "LEAbLA7L": return "LootGlyphs";
                case "24MjE8pY": case "o4lOBBD8": case "x4a2jsN5": case "wdvOMdFJ": return "LootKwillings";
                default: return machine == "Potion_Interactable_FSM" ? "LootPotionStand" : null;
            }
        }

        private static void Classify(Data.InteractableData data, AssetLibrary library, ScanItem item)
        {
            var nodes = item.Nodes;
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
            bool hasMachine = data.TryGetInteractionStateMachine(out var machine, false);
            // Narrative area exits (Leave) return to the previous stage without a stage reference.
            if (data.IsSegmentPortal || data.StageToTransitionTo != null
                || (hasMachine && HasCommand(machine, SequencingEventCommand.ForInstigatorClient_ExitNarrativeStage)))
                nodes.Add("travel.portals");
            item.LootCue = ContainerCue(data.Guid, hasMachine ? machine.name : null);
            if (data.TryGetMerchantData(out var merchant)) nodes.Add("items.merchants");
            if (data.EquipmentModificationActionWrappers.Count > 0) nodes.Add("items.modifications");
            if (data.ItemDraftData != null) nodes.Add("items.vestiges");
            if (data.PassiveUpgradeDraftData != null) nodes.Add("items.stats");
            if (data.AbilityDraftData != null || data.AbilityUpgradeDraftData != null || data.AbilityAscensionDraftData != null)
                nodes.Add("items.bindings");
            // The Stylish Treasure grants a cosmetic vault reward instead of rolling a loot table.
            if (data.GetExclusiveLootTableData() != null || data.GetSharedLootTableData() != null
                || (hasMachine && HasCommand(machine, SequencingEventCommand.ForInstigatorClient_GrantCosmeticVaultReward)))
                nodes.Add("items.chests");
            if (hasMachine && machine.IsVotingChoice()
                && !nodes.Contains("travel.portals")) nodes.Add("travel.choices");
            if (AuthoredCategories.TryGetValue(data.Guid, out string authored) && !nodes.Contains(authored)) nodes.Add(authored);
            if (nodes.Count > 0) return;
            // Environment holds only objects the player cannot interact with (hub scenery,
            // cinematics). Remaining interactables are NPCs or services.
            if (!hasMachine || !IsPlayerInteractable(machine)) nodes.Add("environment.other");
            else nodes.Add(data.IsNpcInteractable ? "units.characters" : "items.services");
        }

        // Whether the player can trigger the machine: a player input or collision transition
        // leaving a state the authored machine marks interactable.
        private static bool IsPlayerInteractable(Data.InteractionStateMachine machine)
        {
            foreach (var transition in machine.transitions)
            {
                var trigger = transition.GetTriggerSource();
                if ((trigger == InteractionStateTransitionTrigger.PlayerInput || trigger == InteractionStateTransitionTrigger.PlayerCollision)
                    && machine.CanInteractInState(transition.GetStateHandleFrom())) return true;
            }
            return false;
        }

        private static bool HasCommand(Data.InteractionStateMachine machine, SequencingEventCommand command)
        {
            foreach (var transition in machine.transitions)
                foreach (var sequencing in transition.GetSequencingEvents())
                    if (sequencing != null && sequencing.GetCommand() == command) return true;
            return false;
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
