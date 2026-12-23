using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using InkboundAccess;
using InkboundAccess.Input;
using InkboundAccess.Screens;
using InkboundAccess.Speech;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using ShinyShoe.Ares;
using ShinyShoe.Ares.WorldHandle;
using ShinyShoe.SharedDataLoader;
using UnityEngine.InputSystem;
using Data = ShinyShoe.Ares.SharedSOs;

// Isolated native changes and widget fixtures only. No desktop input or world commands.
public static class InkboundProbe
{
    const BindingFlags S = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    const BindingFlags I = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static readonly Type Log = typeof(Plugin).Assembly.GetType("InkboundAccess.Events.GameEventLog");
    static readonly Type Screen = typeof(Plugin).Assembly.GetType("InkboundAccess.Screens.EventLogScreen");
    static readonly List<string> Spoken = new List<string>();
    static int checks, stops;
    static object journal, outcomes;
    static IList entries;
    static WorldState world;
    static AssetLibrary library;
    static readonly EntityHandle Alex = new EntityHandle(87001), Sam = new EntityHandle(87002), Enemy = new EntityHandle(87003);

    public static string Run()
    {
        var oldManager = UIManager.Instance;
        var oldLocalization = GameText.Localization;
        var harmonyType = typeof(Plugin).GetField("Harmony", S).FieldType;
        var harmony = Activator.CreateInstance(harmonyType, new object[] { "InkboundAccess.Probe.Events." + Guid.NewGuid() });
        journal = Log.GetField("Journal", S).GetValue(null);
        entries = (IList)journal.GetType().GetField("Entries", I).GetValue(journal);
        var savedEntries = entries.Cast<object>().ToArray();
        var savedPending = ((IList)journal.GetType().GetField("_pending", I).GetValue(journal)).Cast<object>().ToArray();
        var currencyPending = (IList)journal.GetType().GetField("_currencyPending", I).GetValue(journal);
        var savedCurrency = currencyPending.Cast<object>().ToArray();
        var currencyClock = Log.GetField("CurrencyClock", S).GetValue(null);
        var savedClock = currencyClock.GetType().GetFields(I).ToDictionary(f => f, f => f.GetValue(currencyClock));
        var savedJournal = journal.GetType().GetFields(I).Where(f => !f.IsInitOnly).ToDictionary(f => f, f => f.GetValue(journal));
        var savedFilters = new Dictionary<object, object>();
        var view = Screen.GetField("ViewFilters", S).GetValue(null);
        var viewFlags = new List<object[]>();
        foreach (string typeName in new[] { "LogCategory", "LogPeople" })
        {
            var type = typeof(Plugin).Assembly.GetType("InkboundAccess.Events." + typeName);
            foreach (var value in Enum.GetValues(type))
                viewFlags.Add(new[] { value, view.GetType().GetMethod("Shows", I, null, new[] { type }, null).Invoke(view, new[] { value }) });
        }
        foreach (string field in new[] { "Categories", "People" })
            foreach (DictionaryEntry entry in (IDictionary)Log.GetField(field, S).GetValue(null))
                savedFilters[entry.Value] = entry.Value.GetType().GetProperty("Value").GetValue(entry.Value, null);
        UIManager manager = null;
        try
        {
            Patch(harmony, typeof(ScreenReader).GetMethod("Say"), "Mute");
            Patch(harmony, typeof(ScreenReader).GetMethod("Silence"), "Silence");
            Patch(harmony, typeof(GameText).GetMethod("Key"), "Name");
            Patch(harmony, typeof(GameText).GetMethod("Format"), "Description");
            Patch(harmony, typeof(LocalizationSystem.State).GetMethods().Single(m => m.Name == "TryLocalize" && m.GetParameters().Length == 6), "Translate");
            GameText.Localization = new LocalizationSystem.State();
            entries.Clear(); ((IList)journal.GetType().GetField("_pending", I).GetValue(journal)).Clear();
            currencyPending.Clear();
            foreach (var flag in viewFlags)
                view.GetType().GetMethod("Set", I, null, new[] { flag[0].GetType(), typeof(bool) }, null).Invoke(view, new[] { flag[0], (object)true });
            SetOutputs("LogOnly");
            var patchInfo = harmonyType.GetMethod("GetPatchInfo", S).Invoke(null, new object[] { typeof(EventOrchestrationSystem).GetMethod("ScheduleWorldStateChanges", S) });
            Check(patchInfo != null, "Native orchestrator patch installed");
            world = new WorldState(); library = new FixtureLibrary(); library.Initialize();
            outcomes = Log.Assembly.GetType("InkboundAccess.Combat.CombatChanges").GetConstructors(I).Single()
                .Invoke(new object[] { world, Alex, library, false });
            foreach (var entity in new[] { Alex, Sam, Enemy })
            {
                world.GetUnitCombatDB().RegisterEntity(entity);
                world.GetUnitCombatDB().SetTeam(entity, entity == Enemy ? Team.Enemy : Team.Friendly);
                world.GetUnitCombatDB().SetDisplayName(entity, entity == Alex ? "Alex" : entity == Sam ? "Sam" : "Enemy");
                world.GetAbilityDB().RegisterEntity(entity); world.GetStatusEffectDB().RegisterEntity(entity);
            }
            var immunity = typeof(Plugin).Assembly.GetType("InkboundAccess.Events.ImmunityTransitions");
            var readImmunity = immunity.GetMethod("TryRead", S);
            var immunityChanges = new WorldStateChanges();
            CombatEngineHelper.ToggleEnemyInteractabilityState(Enemy, world.GetUnitCombatDB(), false, world.GetWorldBoardDB(), immunityChanges);
            CombatEngineHelper.ToggleEnemyInteractabilityState(Enemy, world.GetUnitCombatDB(), true, world.GetWorldBoardDB(), immunityChanges);
            Check(immunityChanges.WorldStateChangesListRo.Count == 2, "Native immunity fixture retains both transitions before collection");
            var becameImmune = (WorldStateChangeUnitInteractabilityStateChanged)immunityChanges.WorldStateChangesListRo[0];
            Check(!becameImmune.IsInvulnerable, "Fixture reproduces native false immunity payload");
            var immunityArgs = new object[] { becameImmune, false };
            Check((bool)readImmunity.Invoke(null, immunityArgs) && (bool)immunityArgs[1], "Native snapshot preserves enabled immunity despite final vulnerable state");
            Check(!(bool)readImmunity.Invoke(null, immunityArgs), "Immunity transition cannot replay");
            immunityArgs = new object[] { immunityChanges.WorldStateChangesListRo[1], true };
            Check((bool)readImmunity.Invoke(null, immunityArgs) && !(bool)immunityArgs[1], "Native snapshot preserves immunity ending");
            immunityChanges.Clear();
            CombatEngineHelper.ToggleEnemyInteractabilityState(Enemy, world.GetUnitCombatDB(), true, world.GetWorldBoardDB(), immunityChanges);
            immunityArgs = new object[] { immunityChanges.WorldStateChangesListRo[0], true };
            Check(!(bool)readImmunity.Invoke(null, immunityArgs), "Repeated interactability does not announce an immunity transition");
            var ability = new Data.AbilityData(); Set(ability, "id", "fixture:binding"); Set(ability, "abilityName", "Smash"); Set(ability, "description", "Binding description");
            var helper = new Data.HelperData(); Set(helper, "titleKey", "Burn"); Set(helper, "descriptionKey", "Keyword explanation");
            var wrapper = new Data.AbilityAdditionalHelperDataWrapper(); Set(wrapper, "helperData", helper);
            ((IList)ability.GetHelperDatas()).Add(wrapper);
            Capture(new WorldStateChangeUnitPlayAbility(Alex, ability, false, false, default(FixedPointy.FixVec2), default(FixedPointy.FixVec2), default(FixedPointy.FixVec2), Team.Friendly));
            Hit(Alex, Enemy, ability, 12); Flush();
            Check(entries.Count == 2 && Text(0) == "Alex used Smash." && Text(1).Contains("12 damage"), "Native use immediately precedes result");
            Check(Detail(0).Contains("Binding description") && Detail(0).Contains("Keyword explanation"), "Binding and keyword descriptions snapshot");
            int count = entries.Count;
            Capture(new WorldStateChangeUnitPlayAbility(Enemy, ability, false, false, default(FixedPointy.FixVec2), default(FixedPointy.FixVec2), default(FixedPointy.FixVec2), Team.Enemy)); Flush();
            Check(entries.Count == count, "No enemy use narration");
            Capture(new WorldStateChangeUnitPlayAbility(Alex, ability, false, true, default(FixedPointy.FixVec2), default(FixedPointy.FixVec2), default(FixedPointy.FixVec2), Team.Friendly)); Flush();
            Check(entries.Count == count, "No internal helper use narration");

            var potion = new Data.EquipmentData(); Set(potion, "id", "fixture:potion"); Set(potion, "equipmentName", "Potion"); Set(potion, "description", "Consumable description");
            count = entries.Count;
            var money = new WorldStateChangeAddCurrencyToUnit(Alex, CurrencyType.Run, -50, 125, WorldStateChangeId.Invalid);
            Capture(new WorldStateChangePredictionWrapper<WorldStateChangeAddCurrencyToUnit>(money, PredictionFlowType.Prediction));
            Capture(new WorldStateChangePredictionWrapper<WorldStateChangeAddCurrencyToUnit>(money, PredictionFlowType.Misprediction));
            Flush(); Check(entries.Count == count, "Currency predictions and rollbacks excluded");
            Capture(new WorldStateChangePredictionWrapper<WorldStateChangeAddCurrencyToUnit>(money, PredictionFlowType.RealAfterPrediction));
            Capture(new WorldStateChangeAddCurrencyToUnit(Alex, CurrencyType.Gold, 2, 4, WorldStateChangeId.Invalid));
            Capture(new WorldStateChangeAddCurrencyToUnit(Alex, CurrencyType.Run, 3000000000L, 3000000125L, WorldStateChangeId.Invalid));
            Flush();
            Check(entries.Count == count + 2 && Text(count) == "Alex lost 50 Kwillings. Balance: 125."
                && Text(count + 1) == "Alex gained 2 Glyphs and 3000000000 Kwillings. Balance: 4 Glyphs and 3000000125 Kwillings.",
                "Real currency deltas, types and long balances logged with collected gains");
            count = entries.Count;
            Capture(new WorldStateChangeAddCurrencyToUnit(Alex, CurrencyType.Run, 0, 125, WorldStateChangeId.Invalid));
            Capture(new WorldStateChangeAddCurrencyToUnit(Enemy, CurrencyType.Run, 10, 10, WorldStateChangeId.Invalid));
            Capture(new WorldStateChangeAddCurrencyToUnit(Alex, CurrencyType.PremiumCurrency, 10, 10, WorldStateChangeId.Invalid));
            Capture(new WorldStateChangeSeaBreachFeedback(Alex, Alex, "InteractableData_seaBreachFeedbackText-h8qEyX6v-9747dd40839ff58489954fd42737ab86"));
            Capture(new WorldStateChangeSeaBreachFeedback(Alex, Alex, "InteractableData_seaBreachFeedbackText-g3UNOYjI-fa3e9fc177539854a817da67fa9dd3d1"));
            Flush(); Check(entries.Count == count, "Zero, enemy and premium currency excluded; cost popups do not duplicate outcomes");
            Capture(new WorldStateChangeDamageUnit(Alex, Alex, Team.Friendly, false, 5,
                new HpEnergyShield { hp = 50, maxHp = 50 }, new HpEnergyShield { hp = 45, maxHp = 50 }, false, false, true,
                null, null, null, null, GameplayChangeContext.DamageResolution));
            Flush(); Check(entries.Count == count + 1 && Text(count).Contains("5 damage"), "Event self-damage logged outside combat without a popup duplicate");
            count = entries.Count;
            var pool = new EntityHandle(87004);
            world.GetUnitCombatDB().RegisterEntity(pool);
            world.GetUnitCombatDB().SetTeam(pool, Team.Enemy);
            world.GetScriptableObjectDB().RegisterEntity(pool);
            world.GetScriptableObjectDB().SetGuid(pool, "fixture:blight-pool");
            var reaction = new Data.StatusEffectData();
            Set(reaction, "id", "fixture:blight-reaction");
            Set(reaction, "helperData", new Data.HelperData());
            Capture(new WorldStateChangeDamageUnit(pool, Alex, Team.Friendly, true, 2,
                new HpEnergyShield { hp = 50, maxHp = 50 }, new HpEnergyShield { hp = 48, maxHp = 50 }, false, false, false,
                null, null, reaction, null, GameplayChangeContext.DamageResolution));
            Flush();
            Check(entries.Count == count + 1 && Text(count) == "Blight Pool dealt 2 damage to Alex.",
                "An unnamed reaction status keeps the ground hazard's name");
            count = entries.Count;
            var hp = new HpEnergyShield { hp = 50, maxHp = 100 };
            var heal = new WorldStateChangeHealUnit(EntityType.Unit, Alex, Alex, Team.Friendly, true, 6, hp,
                null, null, null, potion, null, GameplayChangeContext.DamageResolution, WorldStateChangeId.Invalid);
            Capture(new WorldStateChangePredictionWrapper<WorldStateChangeHealUnit>(heal, PredictionFlowType.Prediction)); Flush();
            Check(entries.Count == count, "Predicted healing excluded");
            Capture(new WorldStateChangePredictionWrapper<WorldStateChangeHealUnit>(heal, PredictionFlowType.Misprediction)); Flush();
            Check(entries.Count == count, "Rollback healing excluded");
            Capture(new WorldStateChangePredictionWrapper<WorldStateChangeHealUnit>(heal, PredictionFlowType.RealAfterPrediction));
            Capture(new WorldStateChangeUnitConsumedEquipment(Alex, potion)); Flush();
            Check(Text(count) == "Alex used Potion." && Text(count + 1) == "Alex healed for 6.", "Native consumption reordered before healing");
            Check(Detail(count).Contains("Consumable description"), "Consumable description captured after item removal");
            Set(potion, "description", "fixture:consumable-param");
            Capture(new WorldStateChangeUnitConsumedEquipment(Alex, potion)); Flush();
            Check(Detail(entries.Count - 1).Contains("Gain 12 Shield."), "Consumed item description resolves actual native action parameters without an item entity");

            var status = new Data.StatusEffectData(); Set(status, "id", "fixture:burn"); Set(status, "helperData", helper);
            Set(status, "visualizeInUILocation", VisualizeInUILocation.Default);
            count = entries.Count;
            Capture(new WorldStateChangeUnitAddStatusEffectStacks(Alex, Enemy, Team.Friendly, true, new Handle<StatusEffect>(1), status, 5, 5)); Flush();
            Check(entries.Count == count + 1 && Text(count).Contains("5 Burn"), "Visible native status logged");
            Set(status, "hideNotification", true);
            Capture(new WorldStateChangeUnitAddStatusEffectStacks(Alex, Enemy, Team.Friendly, true, new Handle<StatusEffect>(1), status, 5, 10)); Flush();
            Check(entries.Count == count + 1, "Hidden notifications excluded");
            Set(status, "hideNotification", false); Set(status, "visualizeInUILocation", VisualizeInUILocation.VisibleForSourcePlayerOnly);
            Capture(new WorldStateChangeUnitAddStatusEffectStacks(Alex, Sam, Team.Friendly, true, new Handle<StatusEffect>(1), status, 5, 10)); Flush();
            Check(entries.Count == count + 1, "Other player's private status excluded");

            count = entries.Count;
            Capture(new WorldStateChangeUnitRolledCritForAbility(Sam, new Handle<AbilityInUse>(1), ability));
            Capture(new WorldStateChangeUnitRolledCritForAbility(Enemy, new Handle<AbilityInUse>(1), ability)); Flush();
            Check(entries.Count == count, "Other players' critical charges excluded");
            Capture(new WorldStateChangeUnitRolledCritForAbility(Alex, new Handle<AbilityInUse>(1), ability)); Flush();
            Check(entries.Count == count + 1 && Text(count) == "Smash gained critical charge.", "Local binding critical charge wording");
            var criticalEntry = entries[count];
            Check(criticalEntry.GetType().GetField("Category", I).GetValue(criticalEntry).ToString() == "Resources"
                && criticalEntry.GetType().GetField("People", I).GetValue(criticalEntry).ToString() == "Self", "Charge uses Resources/Self filters");
            Check((string)typeof(GameText).GetMethod("BindingName", S).Invoke(null, new object[] { "Bonk", true }) == "Bonk, critical"
                && (string)typeof(GameText).GetMethod("BindingName", S).Invoke(null, new object[] { "Bonk", false }) == "Bonk", "Charged and uncharged binding names");

            Data.StatusEffectData icon;
            Check(library.TryGetData<Data.StatusEffectData>("fixture:aspect", out icon), "Counter fixture resolves");
            foreach (var owner in new[] { Alex, Sam })
                world.GetStatusEffectDB().AddStatusEffect(owner, owner, EntityHandle.InvalidEntity, 1, 0,
                    EntityHandle.InvalidEntity, icon, true, out _, out _, out _);
            Set(status, "hideNotification", true); Set(status, "visualizeInUILocation", VisualizeInUILocation.None);
            count = entries.Count;
            Capture(new WorldStateChangeUnitAddStatusEffectStacks(Alex, Alex, Team.Friendly, true, new Handle<StatusEffect>(2), status, 5, 5)); Flush();
            Check(entries.Count == count + 1 && Text(count) == "Alex gained 5 Burn.", "Hidden local HUD counter gained with usual stack wording");
            Capture(new WorldStateChangeUnitRemoveStatusEffectStacks(Alex, Alex, Team.Friendly, true, new Handle<StatusEffect>(2), status, 2, 3)); Flush();
            Check(Text(entries.Count - 1) == "Alex lost 2 Burn.", "HUD counter partial loss");
            Capture(new WorldStateChangeUnitRemoveStatusEffectStacks(Alex, Alex, Team.Friendly, true, new Handle<StatusEffect>(2), status, 3, 0)); Flush();
            Check(Text(entries.Count - 1) == "Alex lost Burn.", "HUD counter complete removal");
            count = entries.Count;
            Capture(new WorldStateChangeUnitRemoveStatusEffectStacks(Alex, Alex, Team.Friendly, true, new Handle<StatusEffect>(2), status, 3, 0));
            Capture(new WorldStateChangeUnitAddStatusEffectStacks(Alex, Alex, Team.Friendly, true, new Handle<StatusEffect>(2), status, 3, 3)); Flush();
            Check(entries.Count == count, "Native unchanged HUD counter recalculation is silent");
            Capture(new WorldStateChangeUnitRemoveStatusEffectStacks(Alex, Alex, Team.Friendly, true, new Handle<StatusEffect>(2), status, 3, 0));
            Capture(new WorldStateChangeUnitAddStatusEffectStacks(Alex, Alex, Team.Friendly, true, new Handle<StatusEffect>(2), status, 4, 4)); Flush();
            Check(entries.Count == count + 1 && Text(count) == "Alex gained 1 Burn.", "Native HUD counter recalculation reports its actual delta");
            count = entries.Count;
            Capture(new WorldStateChangeUnitAddStatusEffectStacks(Sam, Sam, Team.Friendly, true, new Handle<StatusEffect>(2), status, 5, 5)); Flush();
            Check(entries.Count == count, "Party icon does not expose hidden counter numeral");
            Set(status, "hideNotification", false); Set(status, "visualizeInUILocation", VisualizeInUILocation.Default);
            var vestige = new Data.EquipmentData(); Set(vestige, "id", "fixture:vestige"); Set(vestige, "equipmentName", "Test Vestige");
            Set(vestige, "description", "Vestige description"); Set(vestige, "equipmentType", EquipmentType.Accessory);
            Capture(new WorldStateChangeItemDrafted(Sam, vestige)); Flush();
            Check(Text(entries.Count - 1) == "Sam chose vestige Test Vestige." && Detail(entries.Count - 1).Contains("Vestige description"), "Ally vestige selection and description");
            Check(library.TryGetData<Data.EquipmentData>("fixture:transfer-consumable", out var transferConsumable), "Consumable transfer fixture resolves");
            var transferHandle = new EntityHandle(87999);
            var pickupConsumable = new WorldStateChangePickUpLootComplete(Alex, transferHandle,
                transferConsumable.Guid, false, WorldStateChangeId.Invalid);
            count = entries.Count;
            Capture(new WorldStateChangePredictionWrapper<WorldStateChangePickUpLootComplete>(pickupConsumable, PredictionFlowType.Prediction));
            Capture(new WorldStateChangePredictionWrapper<WorldStateChangePickUpLootComplete>(pickupConsumable, PredictionFlowType.Misprediction)); Flush();
            Check(entries.Count == count, "Consumable pickup previews and rollback do not produce events");
            Capture(new WorldStateChangeAddEnergyShieldToUnit(Alex, Team.Friendly, true, 1,
                new HpEnergyShield { hp = 50, maxHp = 50, energyShield = 1 }, GameplayChangeContext.NONE));
            Capture(new WorldStateChangePredictionWrapper<WorldStateChangePickUpLootComplete>(pickupConsumable, PredictionFlowType.RealAfterPrediction));
            Capture(new WorldStateChangeLootDropped(Sam, transferHandle, transferConsumable)); Flush();
            Check(entries.Count == count + 3 && Text(count) == "Alex gained 1 shield."
                && Text(count + 1) == "Alex picked up consumable Healing Potion."
                && Text(count + 2) == "Sam dropped consumable Healing Potion.", "Transfers keep chronology rather than being reordered as consumable uses");
            Check(Detail(count + 1).Contains("Gain 12 Shield.") && Detail(count + 2).Contains("Gain 12 Shield."),
                "Consumable transfer descriptions resolve native parameters after ground entity removal");
            Check(entries[count + 2].GetType().GetField("Category", I).GetValue(entries[count + 2]).ToString() == "Items"
                && entries[count + 2].GetType().GetField("People", I).GetValue(entries[count + 2]).ToString() == "Allies",
                "Consumable transfers retain Consumables and participant filters");
            count = entries.Count;
            Capture(new WorldStateChangeLootDropped(Enemy, transferHandle, transferConsumable));
            Capture(new WorldStateChangeLootDropped(EntityHandle.InvalidEntity, transferHandle, transferConsumable));
            Capture(new WorldStateChangePickUpLootError(Alex, transferHandle)); Flush();
            Check(entries.Count == count, "Enemy drops, unknown owners and failed pickups do not announce player consumable transfers");
            Set(transferConsumable, "canConsume", false);
            Capture(new WorldStateChangeLootDropped(Sam, transferHandle, transferConsumable)); Flush();
            Check(entries.Count == count, "Quest/world items are not mislabeled as slotted consumables");
            Set(transferConsumable, "canConsume", true);
            Capture(new WorldStateChangePickUpLootComplete(Sam, transferHandle, transferConsumable.Guid, true, WorldStateChangeId.Invalid)); Flush();
            Check(Text(entries.Count - 1) == "Sam picked up consumable Healing Potion.", "Draft-flagged consumable pickups do not use vestige selection wording");
            var augment = new Data.AbilityUpgradeData(); Set(augment, "statusEffect", status);
            Capture(new WorldStateChangeAbilityUpgraded(Sam, ability, augment)); Flush();
            Check(Text(entries.Count - 1).Contains("Sam upgraded") && Text(entries.Count - 1).Contains("Smash with Burn"), "Binding Tuner result names binding and upgrade");
            Check(Detail(entries.Count - 1).Contains("Binding description") && Detail(entries.Count - 1).Contains("Keyword explanation"), "Upgrade entry carries descriptions");

            manager = new UIManager(); manager.Start(); Screen.GetMethod("Initialize", S).Invoke(null, null);
            var bottom = new Panel("events-fixture"); var focus = bottom.Add(new Widget("events-fixture:focus") { Label = "Original focus" });
            manager.Add(bottom, announce: false);
            Tap(manager, Key.L, true);
            Check(manager.ActiveRoot.Id == "events", "Ctrl+L pushes Events panel");
            var list = (ListWidget)manager.Get("events:list");
            Check(manager.FocusedWidget == list.Children.Last(), "Panel starts at latest event");
            string Review(string setting)
            {
                var option = Log.GetProperty(setting, S).GetValue(null);
                return (bool)option.GetType().GetProperty("Value").GetValue(option) ? Text(0) + "\n" + Detail(0) : Text(0);
            }
            Check(list.Children[0].GetLabel() == Review("PanelDetails"), "Panel respects event details preference");
            var buffers = (IEnumerable)Log.GetMethod("Buffers", S).Invoke(null, null);
            var buffer = buffers.Cast<object>().Single();
            var lines = (IReadOnlyList<string>)buffer.GetType().GetProperty("GetLines").GetValue(buffer, null).GetType().GetMethod("Invoke").Invoke(buffer.GetType().GetProperty("GetLines").GetValue(buffer, null), null);
            Check(lines[0] == Review("BufferDetails"), "Buffer respects event details preference");
            var selected = manager.FocusedWidget;
            Hit(Enemy, Alex, ability, 5); Hit(Enemy, Sam, ability, 5); Flush(); Screen.GetMethod("Tick", S).Invoke(null, null);
            Check(manager.FocusedWidget == selected, "Incoming events never steal review focus");
            Check(Text(entries.Count - 1).Contains("Alex and Sam") && !Text(entries.Count - 1).Contains("each"), "Native multitarget damage aggregates without each");
            var filter = (Checkbox)manager.Get("events:filter:Actions");
            manager.SetFocus(filter, announce: false); filter.SetChecked(false); Screen.GetMethod("Tick", S).Invoke(null, null);
            Check(!list.Children.Any(c => c.GetLabel().Contains("Alex used Smash.")), "Category filter updates panel");
            Check(manager.FocusedWidget == filter, "Filtering retains checkbox focus");
            Check(entries.Cast<object>().Any(e => (string)e.GetType().GetField("Text", I).GetValue(e) == "Alex used Smash."), "Filtering retains underlying history");
            filter.SetChecked(true); Screen.GetMethod("Tick", S).Invoke(null, null);
            Check(list.Children.First().GetLabel().Contains("Alex used Smash."), "Reenabled entries restore chronological order");
            Tap(manager, Key.Escape, false);
            Check(manager.FocusedWidget == focus, "Escape restores original focus");
            Check(Spoken.All(s => !s.Contains("damage")), "Automatic speech off retains silent history");
            int beforeStops = stops, beforeSpeech = Spoken.Count;
            SetOutputs("LogAndSpeech");
            Capture(new WorldStateChangeModifyResource(Alex, ResourceType.ManaPoints, 0, 2, GameplayChangeContext.DamageResolution)); Flush();
            Check(Spoken.Count == beforeSpeech + 1 && Spoken.Last() == "Alex gained 2 Will.", "Automatic event speech uses short message");
            Check(stops == beforeStops, "Automatic events never silence speech");
            SetOutputs("LogOnly");
            entries.Clear();
            buffers = (IEnumerable)Log.GetMethod("Buffers", S).Invoke(null, null);
            Check(buffers.Cast<object>().Count() == 1, "Events buffer remains available when empty");
            return "PASS: " + checks + " Events capture/UI checks; isolated native changes, prediction gates, descriptions, grouping, Ctrl+L, filters and focus. Speech intercepted; no world commands or desktop input.";
        }
        finally
        {
            if (manager != null) { Screen.GetMethod("Close", S).Invoke(null, null); manager.Destroy(); }
            entries.Clear(); foreach (var entry in savedEntries) entries.Add(entry);
            var pending = (IList)journal.GetType().GetField("_pending", I).GetValue(journal); pending.Clear(); foreach (var fact in savedPending) pending.Add(fact);
            currencyPending.Clear(); foreach (var fact in savedCurrency) currencyPending.Add(fact);
            foreach (var field in savedClock) field.Key.SetValue(currencyClock, field.Value);
            foreach (var field in savedJournal) field.Key.SetValue(journal, field.Value);
            foreach (var filter in savedFilters) filter.Key.GetType().GetProperty("Value").SetValue(filter.Key, filter.Value, null);
            foreach (var flag in viewFlags)
                view.GetType().GetMethod("Set", I, null, new[] { flag[0].GetType(), typeof(bool) }, null).Invoke(view, flag);
            GameText.Localization = oldLocalization;
            typeof(UIManager).GetField("<Instance>k__BackingField", S).SetValue(null, oldManager);
            harmonyType.GetMethod("UnpatchSelf").Invoke(harmony, null);
        }
    }

    static void SetOutputs(string mode)
    {
        foreach (string field in new[] { "Categories", "People" })
            foreach (DictionaryEntry entry in (IDictionary)Log.GetField(field, S).GetValue(null))
            {
                var property = entry.Value.GetType().GetProperty("Value");
                property.SetValue(entry.Value, Enum.Parse(property.PropertyType, mode), null);
            }
    }

    static void Capture(WorldStateChange change) => Log.GetMethod("Capture", S).Invoke(null, new object[] { change, Alex, GameText.Localization, world, library, outcomes });
    static void Flush() => Log.GetMethod("FlushCurrency", S).Invoke(null, null);
    static string Text(int index) => (string)entries[index].GetType().GetField("Text", I).GetValue(entries[index]);
    static string Detail(int index) => (string)entries[index].GetType().GetField("Detail", I).GetValue(entries[index]);
    static void Hit(EntityHandle source, EntityHandle target, Data.AbilityData ability, int amount)
    {
        Capture(new WorldStateChangeDamageUnit(source, target, target == Enemy ? Team.Enemy : Team.Friendly, true, amount,
            new HpEnergyShield { hp = 100, maxHp = 100 }, new HpEnergyShield { hp = 100 - amount, maxHp = 100 }, false, false, false,
            null, ability, null, null, GameplayChangeContext.DamageResolution));
    }
    public static bool Mute(string text) { Spoken.Add(text); return false; }
    public static bool Silence() { stops++; return false; }
    public static bool Name(string key, ref string __result) { __result = key ?? ""; return false; }
    public static bool Description(string key, ref string __result) { if (key == "fixture:consumable-param") return true; __result = key ?? ""; return false; }
    public static bool Translate(string locKey, ref string locText, ref bool __result)
    {
        if (locKey != "fixture:consumable-param") return true;
        locText = "Gain [action.Jo2d59nU.paramInt] Shield."; __result = true; return false;
    }
    static void Check(bool value, string message) { if (!value) throw new Exception(message); checks++; }
    static void Set(object obj, string field, object value)
    {
        for (var type = obj.GetType(); type != null; type = type.BaseType)
        { var found = type.GetField(field, I | BindingFlags.DeclaredOnly); if (found != null) { found.SetValue(obj, value); return; } }
        throw new Exception("Field missing: " + field);
    }
    static void Tap(UIManager manager, Key key, bool ctrl)
    {
        foreach (var phase in new[] { InputPhase.Press, InputPhase.Release })
        {
            var input = new InputEvent();
            foreach (var value in new Dictionary<string, object> { ["Key"] = key, ["Phase"] = phase, ["Ctrl"] = ctrl })
                typeof(InputEvent).GetProperty(value.Key).GetSetMethod(true).Invoke(input, new[] { value.Value });
            manager.Dispatch(input);
        }
    }
    static void Patch(object harmony, MethodInfo original, string prefix)
    {
        var type = harmony.GetType(); var methodType = type.Assembly.GetType("HarmonyLib.HarmonyMethod");
        var patch = type.GetMethods().First(m => m.Name == "Patch" && !m.IsStatic && m.GetParameters().Length >= 2 && m.GetParameters()[1].ParameterType == methodType);
        var args = new object[patch.GetParameters().Length]; args[0] = original;
        args[1] = Activator.CreateInstance(methodType, new object[] { typeof(InkboundProbe).GetMethod(prefix) }); patch.Invoke(harmony, args);
    }
    private sealed class FixtureLibrary : AssetLibrary
    {
        public FixtureLibrary() : base(true) { }
        protected override AssetLibraryManifest CreateManifest()
        {
            var action = new Data.ActionData(); Set(action, "paramInt", 12);
            var icon = new Data.StatusEffectData(); Set(icon, "id", "fixture:aspect"); Set(icon, "maxStacks", 1);
            Set(icon, "visualizeInUILocation", VisualizeInUILocation.ClassPassiveHudIcon);
            Set(icon, "classPassiveStatusEffectNumeralReferenceGuid", "fixture:burn");
            var pool = new Data.UnitData();
            Set(pool, "id", "fixture:blight-pool");
            Set(pool, "unitName", "Blight Pool");
            Set(pool, "isGroundGunk", true);
            var consumable = new Data.EquipmentData(); Set(consumable, "id", "fixture:transfer-consumable");
            Set(consumable, "equipmentName", "Healing Potion"); Set(consumable, "equipmentType", EquipmentType.WorldItem);
            Set(consumable, "canConsume", true);
            Set(consumable, "description", "fixture:consumable-param");
            return new AssetLibraryManifest { entries = new List<AssetLibraryManifest.Entry> {
                new AssetLibraryManifest.Entry { assetID = new AssetID(11400000, "events-fixture:transfer-consumable"), name = "events-fixture:transfer-consumable",
                    dataId = consumable.Guid, className = typeof(Data.EquipmentData).FullName, classType = typeof(Data.EquipmentData), asset = consumable },
                new AssetLibraryManifest.Entry { assetID = new AssetID(11400000, "events-fixture:blight-pool"), name = "events-fixture:blight-pool",
                    dataId = pool.Guid, className = typeof(Data.UnitData).FullName, classType = typeof(Data.UnitData), asset = pool },
                new AssetLibraryManifest.Entry { assetID = new AssetID(11400000, "events-fixture:aspect"), name = "events-fixture:aspect",
                    dataId = "fixture:aspect", className = typeof(Data.StatusEffectData).FullName, classType = typeof(Data.StatusEffectData), asset = icon },
                new AssetLibraryManifest.Entry { assetID = new AssetID(11400000, "events-fixture:action"), name = "events-fixture:action",
                    dataId = "Jo2d59nU", className = typeof(Data.ActionData).FullName, classType = typeof(Data.ActionData), asset = action } } };
        }
        protected override YamlTextResult LoadYamlTextOrBinary(AssetLibraryManifest.Entry entry) => throw new Exception("Unexpected fixture load");
    }
}
