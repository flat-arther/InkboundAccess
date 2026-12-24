using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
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
        internal static ConfigEntry<bool> PanelDetails { get; private set; }
        internal static ConfigEntry<bool> BufferDetails { get; private set; }
        internal static int SettingsRevision { get; private set; }
        internal static IEnumerable<ConfigEntry<EventOutput>> OutputSettings => Categories.Values.Concat(People.Values);
        private static float _lastEvent;
        private static readonly CurrencyBurst CurrencyClock = new CurrencyBurst();
        private static WorldState.IReadonly _world;
        private static AssetLibrary _library;
        private static EntityHandle _local;
        private static EntityHandle _chargeTurnStartZone = EntityHandle.InvalidEntity;
        private static readonly EventCausality Causes = new EventCausality();
        private static readonly Stack<int[]> ActionReads = new Stack<int[]>();
        private static int[] _actionReads = Array.Empty<int>();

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
                PanelDetails = config.Bind("Events log", "PanelDetails", true, "Include descriptions in the Events panel.");
                BufferDetails = config.Bind("Events log", "BufferDetails", true, "Include descriptions in the Events review buffer.");
                Categories.Clear(); People.Clear();
                foreach (var category in EventTypes.All)
                {
                    var entry = config.Bind("Events log categories", category.ToString(), EventOutput.LogAndSpeech,
                        "Disable this category, keep it in the log only, or log and speak it.");
                    Categories[category] = entry;
                }
                foreach (var person in EventTypes.Participants)
                {
                    var entry = config.Bind("Events log participants", person.ToString(), EventOutput.LogAndSpeech,
                        "Disable these participants, keep them in the log only, or log and speak their events.");
                    People[person] = entry;
                }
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
                bool details = BufferDetails.Value;
                var lines = Journal.Entries.Where(Visible).Select(e => e.Review(details)).ToArray();
                return lines.Length == 0 ? new[] { Loc.T("log.empty") } : lines;
            }, defaultPosition: -1, rememberPosition: true,
                getLineKeys: () => Journal.Entries.Where(Visible).Select(entry => entry.Id.ToString()).ToArray());
        }

        internal static void Tick()
        {
            if (Journal.HasCurrencyGains && CurrencyClock.Due(Time.unscaledTime)) FlushCurrency();
            if (Time.unscaledTime - _lastEvent >= .25f) Flush();
            EventLogScreen.Tick();
        }

        internal static void Flush()
        {
            if (!Journal.HasPending) return;
            var entries = Journal.FlushImmediate();
            foreach (var entry in entries)
            {
                var output = Delivery(entry);
                if (ModLog.Tracing) ModLog.Trace($"[events] {entry.Id} {entry.Category} {entry.People} -> {output}");
                if (output == EventOutput.LogAndSpeech) ScreenReader.Say(entry.Text);
            }
        }

        internal static void FlushCurrency()
        {
            Journal.ReleaseCurrency();
            Flush();
        }

        internal static void ClearTurnStartCharges()
        {
            _chargeTurnStartZone = EntityHandle.InvalidEntity;
            Journal.ClearTurnStartCharges();
        }

        internal static void Notification(string text, LogCategory category, LogPeople people = LogPeople.Self, string detail = null)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            // Preserve presentation order across combat batches and concurrent banner lanes.
            Flush();
            Add(new LogFact { Kind = "notification", Effect = text, Category = category, People = people, Detail = detail });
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
            // Copy the ordered queue before animation waits and parallel enemy queues
            // split one resolution across presentation callbacks and quiet-period flushes.
            [HarmonyPrefix, HarmonyPatch(typeof(EventOrchestrationSystem), "ScheduleWorldStateChanges")]
            private static void Prefix(EventOrchestrationSystem.Components comps,
                Queue<WorldStateChange> worldStateChanges, EntityHandle localPlayerUnitHandle,
                WorldState.IReadonly worldStateRo, AssetLibrary assetLibrary)
            {
                try
                {
                    var outcomes = new CombatChanges(worldStateRo, localPlayerUnitHandle, assetLibrary, false);
                    foreach (var change in worldStateChanges)
                        Capture(change, localPlayerUnitHandle, comps.localizationRo, worldStateRo, assetLibrary, outcomes);
                    Flush();
                }
                catch (Exception e) { Plugin.Log.LogError("[events:queue] " + e); }
            }
        }

        private static void Capture(WorldStateChange worldStateChange, EntityHandle localPlayerUnitHandle,
            LocalizationSystem.State.IReadonly localizationRo, WorldState.IReadonly worldStateRo, AssetLibrary assetLibrary,
            CombatChanges outcomes)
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
                else if (worldStateChange is WorldStateChangePredictionWrapper<WorldStateChangePickupRemoved> removed)
                {
                    if (removed.PredictionFlowType.IsRealAny()) RecordOutcome(outcomes, removed.WorldStateChange);
                }
                else
                {
                    Read(worldStateChange);
                    RecordOutcome(outcomes, worldStateChange);
                }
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

        // Blight pools and Creeping Blight are native units, but not combatants: actions that
        // reach them are not reported as damage or effects on them. Damage they deal still is.
        private static bool Ground(EntityHandle entity) => BlightHelper.IsGroundGunk(entity, _world, _library);

        private static string Name(EntityHandle entity)
            => Combat.UnitNames.Get(entity, _world, _library);

        private static void RecordOutcome(CombatChanges outcomes, WorldStateChange change)
        {
            var outcome = outcomes.Read(change, out var target);
            if (outcome == null || !GameplayMessagesAllowed || !_world.GetUnitCombatDBRo().GetHasEntity(target)
                || Ground(target) || outcome.Name != null && string.IsNullOrWhiteSpace(outcome.Name))
            {
                if (change is WorldStateChangeModifyStat silent && silent.NewValue != silent.OldValue)
                    Barrier(silent.UnitEntityHandle);
                return;
            }
            // Only suppress a modifier when the corresponding status actually
            // made it into this batch, including visible local aspect counters.
            if (Journal.ReportsStatus(target.Handle, outcome))
                return;
            var category = LogCategory.Combat;
            switch (outcome.Kind)
            {
                case "movement":
                case "will":
                case "ready":
                case "cooldown":
                case "charge": category = LogCategory.Resources; break;
                case "stat":
                    category = change is WorldStateChangeModifyStat stat && stat.SendNotification
                        ? LogCategory.Upgrades : LogCategory.Effects;
                    break;
                case "created":
                case "destroyed":
                case "expired":
                case "collected":
                    if (!(change is WorldStateChangeTotemAdded || change is WorldStateChangeTotemRemoved))
                        category = LogCategory.Items;
                    break;
            }
            var fact = Fact("outcome", category, target, target);
            if (category == LogCategory.Upgrades && target == _local && outcome.Duration == null && !outcome.Percent)
            {
                fact.Kind = "stat";
                fact.StatDelta = outcome.Amount;
                fact.Effect = outcome.Name;
                Add(fact);
                return;
            }
            fact.Outcome = outcome;
            if (fact.IsResource) fact.Resolution = Causes.ResourceResolution(target);
            else if (outcome.Kind == "stat") fact.Resolution = Causes.StatResolution;
            else if (outcome.Kind == "summoned" || fact.IsDisplacement)
                fact.Resolution = fact.Cause == null ? Causes.DirectCast : EventOrder.Root(fact.Cause);
            Add(fact);
        }

        private static LogFact Fact(string kind, LogCategory category, EntityHandle target, EntityHandle source)
            => new LogFact { Kind = kind, Category = category, TargetId = target.Handle, SourceId = source.Handle,
                Target = Name(target), Source = Name(source), People = Relation(target) | Relation(source),
                ReadUnits = ReadParticipants(source), Cause = Causes.Current };
        private static int[] ReadParticipants(EntityHandle source) => _actionReads == null ? null
            : _actionReads.Concat(source.IsValid ? new[] { source.Handle } : Array.Empty<int>()).Distinct().ToArray();
        private static void Add(LogFact fact)
        {
            if (ModLog.Tracing) ModLog.Trace($"[events] {fact.Kind} source={fact.SourceId} target={fact.TargetId}");
            fact.Pickup = Causes.Pickup;
            if (fact.Kind == "currency_gain") CurrencyClock.Gain(Time.unscaledTime, Journal.HasCurrencyGains);
            Journal.Add(fact); _lastEvent = Time.unscaledTime;
        }
        private static void Barrier(EntityHandle target)
            => Add(new LogFact { Kind = "order_barrier", TargetId = target.Handle,
                ReadUnits = Array.Empty<int>(), ScopedBarrier = true });
        // Native SendLocalGameplayMessage suppresses combat/resource/status chatter in the hub.
        // General notices and draft/equipment results use a separate native path and remain available.
        private static bool GameplayMessagesAllowed => !WorldGenerationHelper.IsCurrentWorldHub(_world.GetWorldGenerationDBRo());
        private static bool Report(Team team, bool combat) => GameplayMessagesAllowed && (combat || team == Team.Friendly);

        private static void Read(WorldStateChange change)
        {
            Causes.Observe(change);
            var units = _world.GetUnitCombatDBRo();
            switch (change)
            {
                case WorldStateChangeAiStateChanged ai:
                    Barrier(ai.UnitHandle);
                    break;
                case WorldStateChangeActionStackBegin _:
                    ActionReads.Clear(); _actionReads = Array.Empty<int>();
                    break;
                case WorldStateChangeActionBegin action:
                    ActionReads.Push(_actionReads);
                    _actionReads = EventActionContext.Read(action);
                    break;
                case WorldStateChangeActionEnd _:
                    _actionReads = ActionReads.Count > 0 ? ActionReads.Pop() : null;
                    break;
                case WorldStateChangeActionStackEnd _:
                    ActionReads.Clear(); _actionReads = Array.Empty<int>();
                    break;
                case WorldStateChangeChannelingStarted vote:
                    VotingChoices.Read(vote, _world, _local, _library, GameText.Localization);
                    break;
                case WorldStateChangeChannelingStopped stoppedVote:
                    VotingChoices.Stopped(stoppedVote, _local);
                    break;
                case WorldStateChangeStageChunkUnlocked opened:
                    PassageEvents.Read(opened);
                    break;
                case WorldStateChangeAddCurrencyToUnit currency:
                    if (currency.AmountAdded == 0 || !units.GetHasEntity(currency.UnitEntityHandle)
                        || units.GetTeam(currency.UnitEntityHandle) != Team.Friendly
                        || (currency.CurrencyType != CurrencyType.Run && currency.CurrencyType != CurrencyType.Gold)) break;
                    var money = Fact(currency.AmountAdded > 0 ? "currency_gain" : "currency_loss", LogCategory.Currency,
                        currency.UnitEntityHandle, currency.UnitEntityHandle);
                    money.CurrencyAmount = Math.Abs(currency.AmountAdded);
                    money.Balance = currency.NewCurrencyAmount;
                    money.EffectId = currency.CurrencyType.ToString();
                    money.Effect = Loc.T(currency.CurrencyType == CurrencyType.Run ? "icon.kwillings" : "icon.glyphs");
                    Add(money);
                    break;
                case WorldStateChangeUnitPlayAbility play:
                    if (ModLog.Debugging) Plugin.Log.LogDebug($"[combat] Binding played by {play.UnitEntityHandle.Handle}, team={play.Team}");
                    if (play.WasPlayedFromActionNode) break;
                    if (play.Team != Team.Friendly) break;
                    Flush();
                    if (!GameplayMessagesAllowed || !units.GetHasEntity(play.UnitEntityHandle)
                        || string.IsNullOrWhiteSpace(GameText.Key(play.AbilityData.NameKey))) break;
                    var use = Fact("use", LogCategory.Actions, play.UnitEntityHandle, play.UnitEntityHandle);
                    use.Effect = GameText.Key(play.AbilityData.NameKey);
                    use.Detail = AbilityDetails(play.AbilityData, play.UnitEntityHandle);
                    Add(use);
                    break;
                case WorldStateChangeUnitFinishPlayAbility finish:
                    if (!finish.WasPlayedFromActionNode && units.GetHasEntity(finish.UnitEntityHandle)
                        && units.GetTeam(finish.UnitEntityHandle) == Team.Friendly) Flush();
                    break;
                case WorldStateChangeUnitRolledCritForAbility critical:
                    var owner = critical.UnitHandle;
                    if (!GameplayMessagesAllowed || !units.GetHasEntity(owner)
                        || (owner != _local && (units.GetTeam(owner) != Team.Friendly || string.IsNullOrEmpty(units.GetPlayerId(owner))))) break;
                    var charge = Fact("critical_charge", LogCategory.Resources, owner, owner);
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
                        || !units.GetHasEntity(damage.SourceEntityHandle) || Ground(damage.UnitEntityHandle)) break;
                    var hit = Fact(damage.WasDodged ? "dodge" : "damage", LogCategory.Combat, damage.UnitEntityHandle, damage.SourceEntityHandle);
                    hit.Amount = damage.DamageAmount; hit.Critical = damage.IsCriticalHit;
                    hit.EffectId = damage.LootableData?.Guid ?? damage.StatusEffectData?.Guid ?? damage.AbilityData?.Guid ?? "";
                    Causes.DescribeDamage(hit, damage, GameText.Key((damage.LootableData as Data.EquipmentData)?.NameKey
                        ?? damage.StatusEffectData?.NameKey));
                    if (damage.ActionData != null && ActionHelper.TryGetDamageTagName(damage.ActionData.GetActionTags(), _library.GetOrLoadGlobalGameData(), out var tag))
                    {
                        hit.DamageType = GameText.Key(tag);
                        if (!string.IsNullOrEmpty(hit.Effect))
                        {
                            // The native action tag includes Binding. Effects use the bare damage school.
                            var school = damage.ActionData.GetActionTags().FirstOrDefault(t => t.NameKey == tag);
                            hit.DamageType = GameIcons.DamageSchool(school?.Guid) ?? hit.DamageType;
                        }
                    }
                    hit.Detail = EffectDetails(damage.StatusEffectData, damage.AbilityData, damage.LootableData as Data.EquipmentData, damage.SourceEntityHandle, damage.UnitEntityHandle);
                    int hp = Math.Max(0, damage.PreviousHpEnergyShield.hp - damage.HpEnergyShield.hp);
                    hit.HealthLoss = hp;
                    hit.ShieldLoss = Math.Max(0, damage.PreviousHpEnergyShield.energyShield - damage.HpEnergyShield.energyShield);
                    long percentFloor = (long)UnitCombatDBHelper.GetUnitMaxHealth(damage.UnitEntityHandle, units)
                        * units.GetFunctionalStat(damage.UnitEntityHandle, "UDoEpC6j") / 100;
                    long healthFloor = Math.Max(1L, Math.Max(percentFloor,
                        units.GetFunctionalStat(damage.UnitEntityHandle, "frNtAO1z")));
                    hit.AdditiveDamage = !damage.WasDodged && hit.ShieldLoss == 0 && damage.HpEnergyShield.hp > healthFloor;
                    Add(hit);
                    break;
                case WorldStateChangeHealUnit heal:
                    if (heal.HealAmount <= 0) break;
                    if (!Report(heal.UnitTeam, heal.IsInActiveCombat) || heal.SuppressNotification || Ground(heal.UnitEntityHandle)
                        || heal.AbilityData == null && heal.LootableData == null && heal.StatusEffectData == null && heal.InteractableData == null
                        && (heal.GameplayContext == GameplayChangeContext.Initialization || heal.GameplayContext == GameplayChangeContext.Respawn
                        || heal.GameplayContext == GameplayChangeContext.StartOfCombatTurn || heal.GameplayContext == GameplayChangeContext.StatusEffectAdded))
                    {
                        Barrier(heal.UnitEntityHandle);
                        break;
                    }
                    var healing = Fact("heal", LogCategory.Combat, heal.UnitEntityHandle, heal.UnitEntityHandle);
                    healing.Resolution = Causes.DirectCast;
                    healing.Amount = heal.HealAmount;
                    healing.SourceId = heal.SourceEntityHandle.Handle;
                    healing.ReadUnits = ReadParticipants(heal.SourceEntityHandle);
                    healing.People |= Relation(heal.SourceEntityHandle);
                    healing.EffectId = heal.LootableData?.Guid ?? heal.StatusEffectData?.Guid ?? heal.AbilityData?.Guid ?? "";
                    healing.Detail = EffectDetails(heal.StatusEffectData, heal.AbilityData, heal.LootableData as Data.EquipmentData, heal.SourceEntityHandle, heal.UnitEntityHandle);
                    Add(healing);
                    break;
                case WorldStateChangeAddEnergyShieldToUnit shield:
                    if (!Report(shield.UnitTeam, shield.IsInActiveCombat) || shield.AddEnergyShield <= 0
                        || Ground(shield.UnitEntityHandle)) break;
                    var shielding = Fact("shield", LogCategory.Combat, shield.UnitEntityHandle, shield.UnitEntityHandle);
                    shielding.Amount = shield.AddEnergyShield; Add(shielding); break;
                case WorldStateChangeUnitAddStatusEffectStacks gain:
                    Status(gain.StatusEffectData, gain.TargetUnitEntityHandle, gain.TargetUnitTeam, gain.IsInActiveCombat,
                        gain.CasterUnitEntityHandle, gain.StacksAdded, gain.NewStacksValue, false); break;
                case WorldStateChangeUnitRemoveStatusEffectStacks loss:
                    Status(loss.StatusEffectData, loss.TargetUnitEntityHandle, loss.TargetUnitTeam, loss.IsInActiveCombat,
                        loss.CasterUnitEntityHandle, loss.StacksRemoved, loss.NewStacksValue, true, loss.NewStacksValue == 0); break;
                case WorldStateChangeUnitInteractabilityStateChanged interactability:
                    Barrier(interactability.UnitHandle);
                    if (!ImmunityTransitions.TryRead(interactability, out var immune)
                        || !units.GetHasEntity(interactability.UnitHandle)
                        || units.GetIsDead(interactability.UnitHandle)
                        || !Report(units.GetTeam(interactability.UnitHandle),
                            CombatZoneDBHelper.IsInActiveCombat(interactability.UnitHandle, units, _world.GetCombatZoneDBRo()))) break;
                    var transition = Fact(immune ? "immune" : "no_longer_immune", LogCategory.Effects,
                        interactability.UnitHandle, interactability.UnitHandle);
                    transition.Resolution = Causes.DirectCast;
                    Add(transition);
                    break;
                case WorldStateChangeUnitDeath death:
                    if (death.IsCombatGunk || !Report(death.Team, death.IsInActiveCombat)) break;
                    Add(Fact("death", LogCategory.Combat, death.UnitEntityHandle, death.UnitEntityHandle)); break;
                case WorldStateChangeModifyResource resource:
                    if (!GameplayMessagesAllowed || !units.GetHasEntity(resource.UnitEntityHandle) || units.GetTeam(resource.UnitEntityHandle) != Team.Friendly
                        || resource.ResourceType != ResourceType.ManaPoints || resource.NewValue <= resource.PreviousValue) break;
                    var will = Fact("outcome", LogCategory.Resources, resource.UnitEntityHandle, resource.UnitEntityHandle);
                    will.Resolution = Causes.ResourceResolution(resource.UnitEntityHandle);
                    will.Outcome = new CombatOutcome { Kind = "will", Amount = resource.NewValue - resource.PreviousValue };
                    Add(will); break;
                case WorldStateChangeUnitConsumedEquipment consumed:
                    if (!GameplayMessagesAllowed) break;
                    Equipment("use", consumed.PlayerUnitHandle, consumed.EquipmentData, LogCategory.Actions); break;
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
                    if (_library.TryGetData<Data.EquipmentData>(pickup.ItemDataId, out var loot, false))
                    {
                        if (loot.EquipmentType == EquipmentType.Accessory)
                            Equipment(pickup.NotifyAsDraft ? "draft_vestige" : "pickup", pickup.PlayerEntHandle, loot, LogCategory.Items, pickup.LootEntHandle);
                        else if (IsConsumable(loot))
                            ConsumableTransfer("pickup_consumable", pickup.PlayerEntHandle, loot);
                    }
                    break;
                case WorldStateChangeLootDropped dropped:
                    if (dropped.LootData is Data.EquipmentData droppedEquipment)
                    {
                        if (droppedEquipment.EquipmentType == EquipmentType.Accessory)
                            Equipment("drop", dropped.DroppedByUnitHandle, droppedEquipment, LogCategory.Items, dropped.LootHandle);
                        else if (IsConsumable(droppedEquipment))
                            ConsumableTransfer("drop_consumable", dropped.DroppedByUnitHandle, droppedEquipment);
                    }
                    break;
                case WorldStateChangeEndTurnAction ended:
                    Flush(); TurnStatus.Completed(ended.UnitEntityHandle, false, _world, _local); break;
                case WorldStateChangeResumeTurnAction resumed:
                    Flush(); TurnStatus.Completed(resumed.UnitEntityHandle, true, _world, _local); break;
                case WorldStateChangeAdvanceTurnPhase phase:
                    Flush();
                    if (ModLog.Debugging) Plugin.Log.LogDebug($"[combat] Phase {phase.NewTurnPhase}, zone={phase.CombatZoneEntityHandle.Handle}");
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
                    ClearTurnStartCharges();
                    Flush(); break;
                case WorldStateChangeStageChanged _:
                    ClearTurnStartCharges();
                    FlushCurrency(); break;
                case WorldStateChangeQueuedCommandBegin _:
                case WorldStateChangeQueuedCommandEnd _:
                    Flush(); break;
            }
        }

        private static void Status(Data.StatusEffectData data, EntityHandle target, Team team, bool combat, EntityHandle caster, int amount, int newStacks, bool loss, bool removed = false)
        {
            var units = _world.GetUnitCombatDBRo();
            if (!Report(team, combat) || !units.GetHasEntity(target) || amount <= 0 || Ground(target)) return;
            bool counter = false;
            // The native local aspect icon exposes a hidden status's stack count.
            // Resolve the active icon through authoritative status data, including when the
            // counter itself has just been removed. Do not expose unrelated hidden effects.
            // Party inspection shows the icon, but does not expose its referenced numeral.
            if (target == _local) counter = GameBufferSources.AspectCounter(target, data, _world, _library);
            if (!counter && (data.HideNotification || !GameBufferSources.StatusVisible(data.GetVisualizeInUILocation(),
                team == Team.Friendly, caster == _local))) return;
            // Native combat cleanup removes statuses from dead enemies still in the DB.
            // These are bookkeeping changes, not useful status-loss announcements.
            if (loss && team.HasFlag(Team.Enemy) && units.GetIsDead(target)) return;
            var fact = Fact(loss ? "loss" : "gain", LogCategory.Effects, target, target);
            fact.StartsBossPhase = !loss && data.Guid == _library.GetOrLoadGlobalGameData().BossPhaseStatusEffectId;
            if (!counter) fact.Resolution = Causes.StatusResolution;
            fact.SourceId = caster.Handle;
            fact.ReadUnits = ReadParticipants(caster);
            fact.Counter = counter;
            fact.PreviousStacks = loss ? newStacks + amount : newStacks - amount;
            fact.NewStacks = newStacks;
            fact.Amount = loss && removed ? 0 : amount;
            fact.Effect = GameText.Key(data.NameKey); fact.EffectId = data.Guid;
            fact.Detail = StatusDetails(data, target); Add(fact);
        }

        private static LogFact Binding(string kind, EntityHandle owner, Data.AbilityData data, bool add = true)
        {
            var fact = Fact(kind, LogCategory.Upgrades, owner, owner);
            fact.Effect = GameText.Key(data.NameKey); fact.Detail = AbilityDetails(data, owner);
            if (add) Add(fact); return fact;
        }
        // Match InventoryDBHelper.NumConsumablesOwned: potions and fish occupy
        // WorldItem slots; CanConsume distinguishes them from keys and quest items.
        internal static bool IsConsumable(Data.EquipmentData data)
            => data.EquipmentType == EquipmentType.WorldItem && data.CanConsume;

        private static void ConsumableTransfer(string kind, EntityHandle owner, Data.EquipmentData data)
        {
            var units = _world.GetUnitCombatDBRo();
            if (!units.GetHasEntity(owner) || units.GetTeam(owner) != Team.Friendly) return;
            // Pickup completion follows removal of the ground entity. Consumables
            // use the same native unit context as consumed items for durable tooltips.
            Equipment(kind, owner, data, LogCategory.Items, EntityHandle.InvalidEntity);
        }

        private static void Equipment(string kind, EntityHandle owner, Data.EquipmentData data,
            LogCategory category = LogCategory.Items, EntityHandle item = default(EntityHandle))
        {
            var fact = Fact(kind, category, owner, owner);
            fact.Effect = GameText.Key(data.NameKey); fact.EffectId = data.Guid;
            fact.Detail = EquipmentDetails(data, owner, item);
            if (category == LogCategory.Actions && kind == "use") { Journal.AddConsumable(fact); _lastEvent = Time.unscaledTime; }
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
