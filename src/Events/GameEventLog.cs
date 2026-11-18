using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using FixedPointy;
using HarmonyLib;
using InkboundAccess.Buffers;
using InkboundAccess.Combat;
using InkboundAccess.Exploration;
using InkboundAccess.Localization;
using InkboundAccess.Screens;
using InkboundAccess.Speech;
using ShinyShoe;
using ShinyShoe.Ares;
using ShinyShoe.Ares.WorldHandle;
using ShinyShoe.SharedDataLoader;
using UnityEngine;
using Data = ShinyShoe.Ares.SharedSOs;

namespace InkboundAccess.Events
{
    internal static class GameEventLog
    {
        internal static readonly EventJournal Journal = new EventJournal();
        private static readonly Dictionary<LogCategory, ConfigEntry<EventOutput>> Categories = new Dictionary<LogCategory, ConfigEntry<EventOutput>>();
        private static readonly Dictionary<LogPeople, ConfigEntry<EventOutput>> People = new Dictionary<LogPeople, ConfigEntry<EventOutput>>();
        internal static int SettingsRevision { get; private set; }
        internal static IEnumerable<ConfigEntry<EventOutput>> OutputSettings => Categories.Values.Concat(People.Values);
        private static float _lastEvent;
        private static WorldState.IReadonly _world;
        private static AssetLibrary _library;
        private static EntityHandle _local;
        private static EntityHandle _chargeTurnStartZone = EntityHandle.InvalidEntity;
        private static readonly HashSet<int> SpawnAnnouncements = new HashSet<int>();
        private static string _spawnContext;

        internal static void Initialize(ConfigFile config)
        {
            InitializeSettings(config);
            EventLogScreen.Initialize();
        }

        internal static void InitializeSettings(ConfigFile config)
        {
            bool save = config.SaveOnConfigSet;
            try
            {
                config.SaveOnConfigSet = false;
                var migrated = config.Bind("Events log migration", "OutputModes", false, "Internal migration of legacy event filters.");
                bool speech = migrated.Value || config.Bind("Events log", "AutomaticSpeech", true, "Legacy preference.").Value;
                foreach (LogCategory category in Enum.GetValues(typeof(LogCategory)))
                {
                    bool enabled = migrated.Value || config.Bind("Events log", category.ToString(), true, "Legacy preference.").Value;
                    var entry = config.Bind("Events log categories", category.ToString(), EventOutput.LogAndSpeech,
                        "Disable this category, keep it in the log only, or log and speak it.");
                    if (!migrated.Value) entry.Value = !enabled ? EventOutput.Disabled : speech ? EventOutput.LogAndSpeech : EventOutput.LogOnly;
                    Categories[category] = entry;
                }
                foreach (var person in new[] { LogPeople.Self, LogPeople.Allies, LogPeople.Enemies })
                {
                    bool enabled = migrated.Value || config.Bind("Events log", person.ToString(), true, "Legacy preference.").Value;
                    var entry = config.Bind("Events log participants", person.ToString(), EventOutput.LogAndSpeech,
                        "Disable these participants, keep them in the log only, or log and speak their events.");
                    if (!migrated.Value) entry.Value = enabled ? EventOutput.LogAndSpeech : EventOutput.Disabled;
                    People[person] = entry;
                }
                config.Remove(new ConfigDefinition("Events log", "AutomaticSpeech"));
                foreach (var entry in OutputSettings) config.Remove(new ConfigDefinition("Events log", entry.Definition.Key));
                migrated.Value = true;
                foreach (var entry in OutputSettings) entry.SettingChanged += (s, e) => { SettingsRevision++; Screens.ScreenLifecycle.Schedule(Screens.EventLogScreen.Tick); };
                SettingsRevision++;
            }
            finally { config.SaveOnConfigSet = save; config.Save(); }
        }

        internal static EventOutput Delivery(LogEntry entry) => EventDelivery.Resolve(
            Categories.TryGetValue(entry.Category, out var category) ? category.Value : EventOutput.LogAndSpeech,
            entry.People, person => People.TryGetValue(person, out var value) ? value.Value : EventOutput.LogAndSpeech);
        internal static bool Visible(LogEntry entry) => Delivery(entry) != EventOutput.Disabled;
        internal static bool Spoken(LogEntry entry) => Delivery(entry) == EventOutput.LogAndSpeech;
        internal static IEnumerable<ReviewBuffer> Buffers()
        {
            yield return new ReviewBuffer("events", Loc.T("log.title"), () =>
            {
                var lines = Journal.Entries.Where(Visible).Select(e => e.Text).ToArray();
                return lines.Length == 0 ? new[] { Loc.T("log.empty") } : lines;
            });
        }

        internal static void Tick()
        {
            if (Time.unscaledTime - _lastEvent >= .25f) Flush();
            EventLogScreen.Tick();
        }

        internal static void Flush()
        {
            var entries = Journal.Flush();
            foreach (var entry in entries.Where(Spoken)) ScreenReader.Say(entry.Text);
        }

        internal static void ClearTurnStartCharges()
        {
            _chargeTurnStartZone = EntityHandle.InvalidEntity;
            Journal.ClearTurnStartCharges();
        }

        internal static void Notification(string text, LogCategory category, LogPeople people = LogPeople.Self)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            // Preserve presentation order across combat batches and concurrent banner lanes.
            Flush();
            Add(new LogFact { Kind = "notification", Effect = text, Category = category, People = people });
            Flush();
        }

        // Objectives use the same chronological log and speech preferences as other progression events.
        internal static void Instruction(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            Flush();
            Add(new LogFact { Kind = "instruction", Effect = text,
                Category = LogCategory.Progression, People = LogPeople.Self });
            Flush();
        }

        // The native presentation stream excludes hover/end-turn simulations. Prediction wrappers
        // for healing/pickups are accepted only once the result is real, never on prediction or rollback.
        [HarmonyPatch]
        private static class CapturePatch
        {
            [HarmonyPostfix, HarmonyPatch(typeof(EventOrchestrationSystem), "ExecuteWorldStateChange")]
            private static void Postfix(WorldStateChange worldStateChange, EntityHandle localPlayerUnitHandle,
                LocalizationSystem.State.IReadonly localizationRo, WorldState.IReadonly worldStateRo, AssetLibrary assetLibrary)
                => Capture(worldStateChange, localPlayerUnitHandle, localizationRo, worldStateRo, assetLibrary);
        }

        private static void Capture(WorldStateChange worldStateChange, EntityHandle localPlayerUnitHandle,
            LocalizationSystem.State.IReadonly localizationRo, WorldState.IReadonly worldStateRo, AssetLibrary assetLibrary)
        {
            try
            {
                _world = worldStateRo; _library = assetLibrary; _local = localPlayerUnitHandle;
                GameText.Localization = localizationRo;
                if (worldStateChange is WorldStateChangePredictionWrapper<WorldStateChangeHealUnit> heal)
                {
                    if (heal.PredictionFlowType.IsRealAny()) Read(heal.WorldStateChange);
                }
                else if (worldStateChange is WorldStateChangePredictionWrapper<WorldStateChangePickUpLootComplete> pickup)
                {
                    if (pickup.PredictionFlowType.IsRealAny()) Read(pickup.WorldStateChange);
                }
                else if (worldStateChange is WorldStateChangePredictionWrapper<WorldStateChangeAddCurrencyToUnit> currency)
                {
                    if (currency.PredictionFlowType.IsRealAny()) Read(currency.WorldStateChange);
                }
                else Read(worldStateChange);
            }
            catch (Exception e) { Plugin.Log.LogError("[events:capture] " + e); }
            finally { _world = null; _library = null; }
        }

        private static LogPeople Relation(EntityHandle entity)
        {
            if (!entity.IsValid) return 0;
            if (entity == _local) return LogPeople.Self;
            return _world.GetUnitCombatDBRo().GetHasEntity(entity) && _world.GetUnitCombatDBRo().GetTeam(entity) == Team.Friendly
                ? LogPeople.Allies : LogPeople.Enemies;
        }

        private static string Name(EntityHandle entity)
            => Combat.UnitNames.Get(entity, _world, _library);

        private static LogFact Fact(string kind, LogCategory category, EntityHandle target, EntityHandle source)
            => new LogFact { Kind = kind, Category = category, TargetId = target.Handle, SourceId = source.Handle,
                Target = Name(target), Source = Name(source), People = Relation(target) | Relation(source) };
        private static void Add(LogFact fact)
        {
            Journal.Add(fact); _lastEvent = Time.unscaledTime;
        }
        // Native SendLocalGameplayMessage suppresses combat/resource/status chatter in the hub.
        // General notices and draft/equipment results use a separate native path and remain available.
        private static bool GameplayMessagesAllowed => !WorldGenerationHelper.IsCurrentWorldHub(_world.GetWorldGenerationDBRo());
        private static bool Report(Team team, bool combat) => GameplayMessagesAllowed && (combat || team == Team.Friendly);

        private static void Read(WorldStateChange change)
        {
            var units = _world.GetUnitCombatDBRo();
            switch (change)
            {
                case WorldStateChangeChannelingStarted vote:
                    VotingChoices.Read(vote, _world, _local, _library, GameText.Localization);
                    break;
                case WorldStateChangeChannelingStopped stoppedVote:
                    VotingChoices.Stopped(stoppedVote, _local);
                    break;
                case WorldStateChangeStageChunkUnlocked opened:
                    PassageEvents.Read(opened);
                    break;
                case WorldStateChangeUnitAdded added:
                    if (!IncomingSpawns.IsAnnouncement(added, _world, _local)) break;
                    string spawnContext = _world.GetWorldGenerationDBRo().GetStageGuid() + ":" + _local.Handle + ":" + added.CombatZoneHandle.Handle;
                    if (_spawnContext != spawnContext) { SpawnAnnouncements.Clear(); _spawnContext = spawnContext; }
                    if (!SpawnAnnouncements.Add(added.UnitHandle.Handle)) break;
                    var offset = added.WorldPosition - _world.GetWorldBoardDBRo().GetEntityPosition(_local);
                    Add(new LogFact { Kind = "incoming_spawn", Category = LogCategory.Combat, People = LogPeople.Enemies,
                        TargetId = added.UnitHandle.Handle,
                        Detail = Loc.T("spawns.event_detail", new { name = IncomingSpawns.Name(added.UnitHandle, _world, _local),
                            position = PositionReadout.Describe(offset) }) });
                    break;
                case WorldStateChangeAddCurrencyToUnit currency:
                    if (currency.AmountAdded == 0 || !units.GetHasEntity(currency.UnitEntityHandle)
                        || units.GetTeam(currency.UnitEntityHandle) != Team.Friendly
                        || (currency.CurrencyType != CurrencyType.Run && currency.CurrencyType != CurrencyType.Gold)) break;
                    var money = Fact(currency.AmountAdded > 0 ? "currency_gain" : "currency_loss", LogCategory.Resources,
                        currency.UnitEntityHandle, currency.UnitEntityHandle);
                    money.CurrencyAmount = Math.Abs(currency.AmountAdded);
                    money.Balance = currency.NewCurrencyAmount;
                    money.EffectId = currency.CurrencyType.ToString();
                    money.Effect = Loc.T(currency.CurrencyType == CurrencyType.Run ? "icon.kwillings" : "icon.glyphs");
                    Add(money);
                    break;
                case WorldStateChangeUnitPlayAbility play:
                    if (play.WasPlayedFromActionNode) break;
                    Flush();
                    if (!GameplayMessagesAllowed || play.Team != Team.Friendly || !units.GetHasEntity(play.UnitEntityHandle)
                        || string.IsNullOrWhiteSpace(GameText.Key(play.AbilityData.NameKey))) break;
                    var use = Fact("use", LogCategory.Binding, play.UnitEntityHandle, play.UnitEntityHandle);
                    use.Effect = GameText.Key(play.AbilityData.NameKey);
                    use.Detail = AbilityDetails(play.AbilityData, play.UnitEntityHandle);
                    Add(use);
                    break;
                case WorldStateChangeUnitFinishPlayAbility finish:
                    if (!finish.WasPlayedFromActionNode) Flush();
                    break;
                case WorldStateChangeUnitRolledCritForAbility critical:
                    var owner = critical.UnitHandle;
                    if (!GameplayMessagesAllowed || !units.GetHasEntity(owner)
                        || (owner != _local && (units.GetTeam(owner) != Team.Friendly || string.IsNullOrEmpty(units.GetPlayerId(owner))))) break;
                    var charge = Fact("critical_charge", LogCategory.Binding, owner, owner);
                    if (owner == _local)
                    {
                        charge.Effect = GameText.Key(critical.AbilityData.NameKey);
                        charge.Detail = AbilityDetails(critical.AbilityData, owner);
                    }
                    if (_chargeTurnStartZone.IsValid && units.GetCombatZoneEntityHandle(owner) == _chargeTurnStartZone)
                        Journal.HoldTurnStartCharge(charge);
                    else Add(charge);
                    break;
                case WorldStateChangeDamageUnit damage:
                    if (!Report(damage.UnitTeam, damage.IsInActiveCombat) || !units.GetHasEntity(damage.UnitEntityHandle)
                        || !units.GetHasEntity(damage.SourceEntityHandle)) break;
                    var hit = Fact(damage.WasDodged ? "dodge" : "damage", LogCategory.Combat, damage.UnitEntityHandle, damage.SourceEntityHandle);
                    hit.Amount = damage.DamageAmount; hit.Critical = damage.IsCriticalHit;
                    hit.EffectId = damage.LootableData?.Guid ?? damage.StatusEffectData?.Guid ?? damage.AbilityData?.Guid ?? "";
                    string statusName = damage.LootableData == null ? GameText.Key(damage.StatusEffectData?.NameKey) : null;
                    if (!string.IsNullOrWhiteSpace(statusName)) hit.Source = statusName;
                    if (damage.ActionData != null && ActionHelper.TryGetDamageTagName(damage.ActionData.GetActionTags(), _library.GetOrLoadGlobalGameData(), out var tag))
                        hit.DamageType = GameText.Key(tag);
                    hit.Detail = EffectDetails(damage.StatusEffectData, damage.AbilityData, damage.LootableData as Data.EquipmentData, damage.SourceEntityHandle, damage.UnitEntityHandle);
                    int hp = Math.Max(0, damage.PreviousHpEnergyShield.hp - damage.HpEnergyShield.hp);
                    hit.HealthLoss = hp;
                    hit.ShieldLoss = Math.Max(0, damage.PreviousHpEnergyShield.energyShield - damage.HpEnergyShield.energyShield);
                    Add(hit);
                    break;
                case WorldStateChangeHealUnit heal:
                    if (!Report(heal.UnitTeam, heal.IsInActiveCombat) || heal.SuppressNotification || heal.HealAmount <= 0) break;
                    if (heal.AbilityData == null && heal.LootableData == null && heal.StatusEffectData == null && heal.InteractableData == null
                        && (heal.GameplayContext == GameplayChangeContext.Initialization || heal.GameplayContext == GameplayChangeContext.Respawn
                        || heal.GameplayContext == GameplayChangeContext.StartOfCombatTurn || heal.GameplayContext == GameplayChangeContext.StatusEffectAdded)) break;
                    var healing = Fact("heal", LogCategory.Combat, heal.UnitEntityHandle, heal.UnitEntityHandle);
                    healing.Amount = heal.HealAmount;
                    healing.SourceId = heal.SourceEntityHandle.Handle;
                    healing.People |= Relation(heal.SourceEntityHandle);
                    healing.EffectId = heal.LootableData?.Guid ?? heal.StatusEffectData?.Guid ?? heal.AbilityData?.Guid ?? "";
                    healing.Detail = EffectDetails(heal.StatusEffectData, heal.AbilityData, heal.LootableData as Data.EquipmentData, heal.SourceEntityHandle, heal.UnitEntityHandle);
                    Add(healing);
                    break;
                case WorldStateChangeAddEnergyShieldToUnit shield:
                    if (!Report(shield.UnitTeam, shield.IsInActiveCombat) || shield.AddEnergyShield <= 0) break;
                    var shielding = Fact("shield", LogCategory.Combat, shield.UnitEntityHandle, shield.UnitEntityHandle);
                    shielding.Amount = shield.AddEnergyShield; Add(shielding); break;
                case WorldStateChangeUnitAddStatusEffectStacks gain:
                    Status(gain.StatusEffectData, gain.TargetUnitEntityHandle, gain.TargetUnitTeam, gain.IsInActiveCombat,
                        gain.CasterUnitEntityHandle, gain.StacksAdded, false); break;
                case WorldStateChangeUnitRemoveStatusEffectStacks loss:
                    Status(loss.StatusEffectData, loss.TargetUnitEntityHandle, loss.TargetUnitTeam, loss.IsInActiveCombat,
                        loss.CasterUnitEntityHandle, loss.StacksRemoved, true, loss.NewStacksValue == 0); break;
                case WorldStateChangeUnitDeath death:
                    if (death.IsCombatGunk || !Report(death.Team, death.IsInActiveCombat)) break;
                    Add(Fact("death", LogCategory.Combat, death.UnitEntityHandle, death.UnitEntityHandle)); break;
                case WorldStateChangeModifyResource resource:
                    if (!GameplayMessagesAllowed || !units.GetHasEntity(resource.UnitEntityHandle) || units.GetTeam(resource.UnitEntityHandle) != Team.Friendly
                        || resource.ResourceType != ResourceType.ManaPoints || resource.NewValue <= resource.PreviousValue) break;
                    var will = Fact("will", LogCategory.Combat, resource.UnitEntityHandle, resource.UnitEntityHandle);
                    will.Amount = resource.NewValue - resource.PreviousValue; Add(will); break;
                case WorldStateChangeModifyStat stat:
                    var player = stat.UnitEntityHandle;
                    if (!stat.SendNotification || stat.NewValue == stat.OldValue || !player.IsValid || player != _local
                        || !_library.TryGetData<Data.StatData>(stat.StatDataGuid, out var statData, false)) break;
                    string statName = GameText.Key(statData.NameKey);
                    if (string.IsNullOrWhiteSpace(statName)) break;
                    Add(new LogFact { Kind = "stat", Category = LogCategory.Stats, People = LogPeople.Self,
                        StatDelta = (long)stat.NewValue - stat.OldValue, Effect = statName }); break;
                case WorldStateChangeUnitConsumedEquipment consumed:
                    if (!GameplayMessagesAllowed) break;
                    Equipment("use", consumed.PlayerUnitHandle, consumed.EquipmentData, LogCategory.Consumable); break;
                case WorldStateChangeAbilityDrafted drafted:
                    Binding("draft_binding", drafted.PlayerUnitHandle, drafted.AbilityData); break;
                case WorldStateChangeAbilityUpgraded upgraded:
                    var upgrade = Binding("upgrade", upgraded.SourceEntityHandle, upgraded.AbilityData, false);
                    var effect = upgraded.AbilityUpgradeData.StatusEffect;
                    upgrade.OtherEffect = GameText.Key(effect.NameKey);
                    upgrade.Detail = Message.Join("\n", Message.Raw(upgrade.Detail), Message.Raw(StatusDetails(effect, upgraded.SourceEntityHandle))).Resolve();
                    Add(upgrade); break;
                case WorldStateChangeAbilityAscended ascended:
                    if (!_library.TryGetData<Data.AbilityData>(ascended.FromAbilityDataId, out var from, false)
                        || !_library.TryGetData<Data.AbilityData>(ascended.ToAbilityDataId, out var to, false)) break;
                    var ascend = Binding("ascend", ascended.SourceEntityHandle, to, false);
                    ascend.Effect = GameText.Key(from.NameKey);
                    ascend.OtherEffect = GameText.Key(to.NameKey);
                    Add(ascend); break;
                case WorldStateChangeItemDrafted item:
                    if (item.ItemData is Data.EquipmentData eq && eq.EquipmentType == EquipmentType.Accessory)
                        Equipment("draft_vestige", item.PlayerUnitHandle, eq); break;
                case WorldStateChangePickUpLootComplete pickup:
                    if (_library.TryGetData<Data.EquipmentData>(pickup.ItemDataId, out var loot, false) && loot.EquipmentType == EquipmentType.Accessory)
                        Equipment(pickup.NotifyAsDraft ? "draft_vestige" : "pickup", pickup.PlayerEntHandle, loot, LogCategory.Equipment, pickup.LootEntHandle); break;
                case WorldStateChangeLootDropped dropped:
                    if (dropped.LootData is Data.EquipmentData vestige && vestige.EquipmentType == EquipmentType.Accessory)
                        Equipment("drop", dropped.DroppedByUnitHandle, vestige, LogCategory.Equipment, dropped.LootHandle); break;
                case WorldStateChangeEndTurnAction ended:
                    Flush(); TurnStatus.Completed(ended.UnitEntityHandle, false, _world, _local); break;
                case WorldStateChangeResumeTurnAction resumed:
                    Flush(); TurnStatus.Completed(resumed.UnitEntityHandle, true, _world, _local); break;
                case WorldStateChangeAdvanceTurnPhase phase:
                    Flush();
                    TurnStatus.Phase(phase, _world, _local);
                    if (phase.CombatZoneEntityHandle != units.GetCombatZoneEntityHandle(_local)) break;
                    // The native setup phase can span separate presentation batches.
                    if (phase.NewTurnPhase == TurnPhase.StartPlayerTurn)
                    {
                        if (_chargeTurnStartZone != phase.CombatZoneEntityHandle) ClearTurnStartCharges();
                        _chargeTurnStartZone = phase.CombatZoneEntityHandle;
                    }
                    else
                    {
                        if (phase.NewTurnPhase == TurnPhase.PlayerTurn && _chargeTurnStartZone == phase.CombatZoneEntityHandle)
                        {
                            Journal.ReleaseTurnStartCharges();
                            Flush();
                        }
                        ClearTurnStartCharges();
                    }
                    break;
                case WorldStateChangeUnitExitCombat exited when exited.UnitEntityHandle == _local:
                    ClearTurnStartCharges(); break;
                case WorldStateChangeCombatFinishedStartSequence _:
                case WorldStateChangeStageChanged _:
                    ClearTurnStartCharges();
                    Flush(); break;
                case WorldStateChangeQueuedCommandBegin _:
                case WorldStateChangeQueuedCommandEnd _:
                    Flush(); break;
            }
        }

        private static void Status(Data.StatusEffectData data, EntityHandle target, Team team, bool combat, EntityHandle caster, int amount, bool loss, bool removed = false)
        {
            var units = _world.GetUnitCombatDBRo();
            if (!Report(team, combat) || !units.GetHasEntity(target) || amount <= 0) return;
            bool counter = false;
            // The native local aspect icon exposes a hidden status's stack count.
            // Resolve the active icon through authoritative status data, including when the
            // counter itself has just been removed. Do not expose unrelated hidden effects.
            // Party inspection shows the icon, but does not expose its referenced numeral.
            if (target == _local)
            {
                var statuses = _world.GetStatusEffectDBRo();
                foreach (var state in statuses.GetStatusEffects(target))
                {
                    if (state.Stacks <= 0 || !statuses.TryFindStatusEffectDataId(target, state.InstanceHandle, out var id)
                        || !_library.TryGetData<Data.StatusEffectData>(id, out var icon, false)
                        || icon.GetVisualizeInUILocation() != VisualizeInUILocation.ClassPassiveHudIcon
                        || icon.ClassPassiveStatusEffectNumeralReferenceGuid != data.Guid) continue;
                    counter = true;
                    break;
                }
            }
            if (!counter && (data.HideNotification || !GameBufferSources.StatusVisible(data.GetVisualizeInUILocation(),
                team == Team.Friendly, caster == _local))) return;
            // Native combat cleanup removes statuses from dead enemies still in the DB.
            // These are bookkeeping changes, not useful status-loss announcements.
            if (loss && team.HasFlag(Team.Enemy) && units.GetIsDead(target)) return;
            var fact = Fact(loss ? "loss" : "gain", LogCategory.Status, target, target);
            fact.SourceId = caster.Handle;
            fact.Amount = loss && removed ? 0 : amount;
            fact.Effect = GameText.Key(data.NameKey); fact.EffectId = data.Guid;
            fact.Detail = StatusDetails(data, target); Add(fact);
        }

        private static LogFact Binding(string kind, EntityHandle owner, Data.AbilityData data, bool add = true)
        {
            var fact = Fact(kind, LogCategory.Equipment, owner, owner);
            fact.Effect = GameText.Key(data.NameKey); fact.Detail = AbilityDetails(data, owner);
            if (add) Add(fact); return fact;
        }
        private static void Equipment(string kind, EntityHandle owner, Data.EquipmentData data,
            LogCategory category = LogCategory.Equipment, EntityHandle item = default(EntityHandle))
        {
            var fact = Fact(kind, category, owner, owner);
            fact.Effect = GameText.Key(data.NameKey); fact.EffectId = data.Guid;
            fact.Detail = EquipmentDetails(data, owner, item);
            if (category == LogCategory.Consumable) { Journal.AddConsumable(fact); _lastEvent = Time.unscaledTime; }
            else Add(fact);
        }

        // Contexts are released inside the callback; history retains only the resulting text.
        private static string AbilityDetails(Data.AbilityData data, EntityHandle owner) => SafeDetails(() => ReadAbilityDetails(data, owner));
        private static string ReadAbilityDetails(Data.AbilityData data, EntityHandle owner)
        {
            var handle = _world.GetAbilityDBRo().FindAbilityInUseByDataId(owner, data.Guid, false);
            using (AbilityDataLocalizationContext.GetFromPool(data, handle, _local, owner,
                handle.IsValid ? DamagePreviewType.AbilityState : DamagePreviewType.AbilityData, _world, GameText.Localization, _library, out var context))
            {
                var helpers = new List<Data.HelperData>();
                StatusEffectHelper.PopulateAdditionalHelperDatasFromAbilityData(data, owner, _world.GetStatusEffectDBRo(), helpers);
                return Describe(data.NameKey, data.DescriptionKey, helpers, context);
            }
        }
        private static string StatusDetails(Data.StatusEffectData data, EntityHandle target) => SafeDetails(() => ReadStatusDetails(data, target));
        private static string ReadStatusDetails(Data.StatusEffectData data, EntityHandle target)
        {
            using (StatusEffectDataLocalizationContext.GetFromPool(data, _local, target, _world, _library, out var context))
                return Describe(data.NameKey, data.DescriptionKey, data.GetAdditionalHelperDatas(), context);
        }
        private static string EquipmentDetails(Data.EquipmentData data, EntityHandle owner, EntityHandle item) => SafeDetails(() => ReadEquipmentDetails(data, owner, item));
        private static string ReadEquipmentDetails(Data.EquipmentData data, EntityHandle owner, EntityHandle item)
        {
            // Consumed/drafted equipment may no longer have an entity. Native unit context
            // resolves the same action, damage, proc and equipment-stat parameters without it.
            if (!item.IsValid)
            {
                using (UnitEntityLocalizationContext.GetFromPool(owner, owner, DamagePreviewType.EquipmentData, _library, _world, out var unitContext))
                    return Describe(data.NameKey, data.DescriptionKey, data.AdditionalHelperDatas, unitContext);
            }
            using (EquipmentDataLocalizationContext.GetFromPool(owner, data, item, DamagePreviewType.EquipmentData, _world, _library, out var context))
                return Describe(data.NameKey, data.DescriptionKey, data.AdditionalHelperDatas, context);
        }
        private static string EffectDetails(Data.StatusEffectData status, Data.AbilityData binding, Data.EquipmentData equipment, EntityHandle owner, EntityHandle target)
        {
            if (!_world.GetUnitCombatDBRo().GetHasEntity(owner)) owner = target;
            return equipment != null ? EquipmentDetails(equipment, owner, EntityHandle.InvalidEntity) : status != null ? StatusDetails(status, target)
                : binding != null ? AbilityDetails(binding, owner) : "";
        }
        private static string SafeDetails(Func<string> read)
        {
            try { return read(); }
            catch (Exception e) { Plugin.Log.LogWarning("[events:description] " + e.Message); return Loc.T("log.description_unavailable"); }
        }
        private static string Describe(string name, string description, IEnumerable<Data.HelperData> helpers, ILocalizationParameterContext context)
        {
            var parts = new List<Message> { Message.Raw(GameText.Key(name)), Message.Raw(GameText.Format(description, context)) };
            foreach (var helper in helpers)
                parts.Add(Message.Join("\n", Message.Raw(GameText.Key(helper.NameKey)), Message.Raw(GameText.Format(helper.DescriptionKey, context))));
            return Message.Join("\n", parts.ToArray()).Resolve();
        }
    }
}
