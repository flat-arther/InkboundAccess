using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using FixedPointy;
using InkboundAccess;
using InkboundAccess.Localization;
using ShinyShoe.Ares;
using ShinyShoe.Ares.WorldHandle;
using ShinyShoe.SharedDataLoader;
using Data = ShinyShoe.Ares.SharedSOs;

internal static class NativeCombatBootstrap
{
    public static int Main(string[] args)
    {
        AppDomain.CurrentDomain.AssemblyResolve += (sender, e) => {
            foreach (string dir in new[] { "Inkbound_Data/Managed", "BepInEx/plugins/InkboundAccess", "BepInEx/core" })
            {
                string path = Path.Combine(args[0], dir, new AssemblyName(e.Name).Name + ".dll");
                if (File.Exists(path)) return Assembly.LoadFrom(path);
            }
            return null;
        };
        try { typeof(NativeCombatBootstrap).Assembly.GetType("NativeCombatChecks").GetMethod("Run").Invoke(null, null); return 0; }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }
}

internal static class NativeCombatChecks
{
    const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    static int checks;
    static void Check(bool value, string message) { if (!value) throw new Exception(message); checks++; }
    static void Set(object obj, string name, object value)
    {
        for (var type = obj.GetType(); type != null; type = type.BaseType)
        {
            var field = type.GetField(name, All | BindingFlags.DeclaredOnly);
            if (field != null) { field.SetValue(obj, value); return; }
        }
        throw new Exception("Missing field: " + name);
    }
    static object Fact(Assembly assembly, string kind, int target, string name, int amount, int source, int[] reads)
    {
        var fact = Activator.CreateInstance(assembly.GetType("InkboundAccess.Events.LogFact"), true);
        Set(fact, "Kind", kind); Set(fact, "TargetId", target); Set(fact, "Target", name);
        Set(fact, "Amount", amount); Set(fact, "SourceId", source); Set(fact, "Source", "FlatArther");
        Set(fact, "ReadUnits", reads); Set(fact, "EffectId", kind == "damage" ? "Flurry" : null);
        return fact;
    }
    static string[] Render(Assembly assembly, IEnumerable<WorldStateChange> changes, int owner)
    {
        var journal = Activator.CreateInstance(assembly.GetType("InkboundAccess.Events.EventJournal"), true);
        var add = journal.GetType().GetMethod("Add", All);
        foreach (var change in changes)
        {
            object fact = null;
            if (change is WorldStateChangeDamageUnit hit)
            {
                fact = Fact(assembly, "damage", hit.UnitEntityHandle.Handle, "Enemy " + hit.UnitEntityHandle.Handle,
                    hit.DamageAmount, owner, new[] { owner });
                Set(fact, "ShieldLoss", hit.PreviousHpEnergyShield.energyShield - hit.HpEnergyShield.energyShield);
                Set(fact, "HealthLoss", hit.PreviousHpEnergyShield.hp - hit.HpEnergyShield.hp);
            }
            else if (change is WorldStateChangeUnitDeath dead)
                fact = Fact(assembly, "death", dead.UnitEntityHandle.Handle, "Enemy " + dead.UnitEntityHandle.Handle,
                    0, dead.UnitEntityHandle.Handle, new[] { dead.UnitEntityHandle.Handle });
            else if (change is WorldStateChangeAddEnergyShieldToUnit shield)
                fact = Fact(assembly, "shield", shield.UnitEntityHandle.Handle, "FlatArther", shield.AddEnergyShield,
                    owner, new[] { owner });
            if (fact != null) add.Invoke(journal, new[] { fact });
        }
        return ((IEnumerable)journal.GetType().GetMethod("Flush", All).Invoke(journal, null)).Cast<object>()
            .Select(entry => (string)entry.GetType().GetField("Text", All).GetValue(entry)).ToArray();
    }
    sealed class Library : AssetLibrary
    {
        public Library() : base(true) { }
        protected override AssetLibraryManifest CreateManifest()
        {
            var global = new Data.GlobalGameData();
            Set(global, "healthOrbData", new Data.HealthOrbData());
            return new AssetLibraryManifest { entries = new List<AssetLibraryManifest.Entry> {
                new AssetLibraryManifest.Entry { name = "GlobalTuning/GlobalGameData", asset = global,
                    classType = typeof(Data.GlobalGameData), className = typeof(Data.GlobalGameData).FullName,
                    assetID = new AssetID(11400000, "combat-test-global"), dataId = "combat-test-global" }
            } };
        }
        protected override YamlTextResult LoadYamlTextOrBinary(AssetLibraryManifest.Entry entry) => throw new NotSupportedException();
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Run()
    {
        var strings = (Dictionary<string, object>)Json.Parse(File.ReadAllText("assets/locale/en-US/ui.json"));
        Message.LocalizationResolver = (table, key) => (string)strings[key];
        var assembly = typeof(Plugin).Assembly;
        var consumableCheck = assembly.GetType("InkboundAccess.Events.GameEventLog").GetMethod("IsConsumable", All);
        // Use extracted definitions, so invented fixture types cannot conceal a mismatch
        // between the event gate and the actual potions/fish in the installed game.
        int consumables = 0, worldItems = 0;
        foreach (var file in Directory.GetFiles("decompiled/assets/definitions/EquipmentData", "*.json"))
        {
            var definition = (Dictionary<string, object>)Json.Parse(File.ReadAllText(file));
            var fields = (Dictionary<string, object>)definition["fields"];
            var equipment = new Data.EquipmentData();
            int equipmentType = Convert.ToInt32(((Dictionary<string, object>)fields["equipmentType"])["$enum"]);
            bool canConsume = Convert.ToBoolean(fields["canConsume"]);
            Set(equipment, "equipmentType", (EquipmentType)equipmentType);
            Set(equipment, "canConsume", canConsume);
            bool accepted = (bool)consumableCheck.Invoke(null, new object[] { equipment });
            Check(accepted == (equipmentType == 7 && canConsume), "Native consumable definition: " + definition["dataId"]);
            if (accepted) consumables++;
            if (equipmentType == 7 && !canConsume) worldItems++;
        }
        Check(consumables >= 17 && worldItems > 0, "Actual potions/fish accepted and nonconsumable world items excluded");
        var context = assembly.GetType("InkboundAccess.Events.EventActionContext", true);
        {
            var world = new WorldState();
            var library = new Library(); library.Initialize();
            // Combat-preview mode suppresses persistent player-record updates while
            // ApplyDamage still mutates this independent world and emits real outcomes.
            var engine = new WorldEngine(ShinyShoe.OfflineType.OfflineMode, null, true); engine.BindAssetLibrary(library);
            var owner = new EntityHandle(10); var a = new EntityHandle(20); var b = new EntityHandle(30);
            foreach (var unit in new[] { owner, a, b })
            {
                world.GetUnitCombatDB().RegisterEntity(unit);
                world.GetUnitCombatDB().SetTeam(unit, Team.Enemy);
                world.GetStatusEffectDB().RegisterEntity(unit);
                world.GetAbilityDB().RegisterEntity(unit);
                world.GetUnitCombatDB().SetStat(unit, "nJj1wHLS", 500);
                world.GetUnitCombatDB().SetStat(unit, "A3xbQ1as", 0);
            }
            var action = new Data.ActionData(); Set(action, "id", "fixture:damage");
            var changes = new WorldStateChanges();
            var parameters = new DamageHelper.Params { ownerEntityHandle = owner, targetEntityHandle = a,
                worldState = world, worldStateRo = world, assetLibrary = library, actionData = action,
                matchingTags = Array.Empty<string>(), unitCombatDbRo = world.GetUnitCombatDBRo(),
                abilityDbRo = world.GetAbilityDBRo() };
            DamageHelper.ApplyDamage(150, false, false, parameters, engine,
                new PlayerRecordUpdateParameters(engine, world, library, false), changes);
            var damage = changes.WorldStateChangesListRo.OfType<WorldStateChangeDamageUnit>().Single();
            Check(damage.DamageAmount == 150 && damage.HpEnergyShield.hp == 350, "Real native damage updates HP and emits the expected outcome");
            changes.Clear();
            var record = new PlayerRecordUpdateParameters(engine, world, library, false);
            for (int index = 0; index < 3; index++)
                DamageHelper.ApplyAddEnergyShield(1, owner, owner, action.Guid, record,
                    GameplayChangeContext.NONE, engine, world, library, changes);
            Check(world.GetUnitCombatDB().GetFunctionalStat(owner, "A3xbQ1as") == 3, "Three native shield procs produce three shield");
            Check(Render(assembly, changes.WorldStateChangesListRo, owner.Handle).Single() == "FlatArther gained 3 shield.",
                "Production journal groups real native shield proc events");
            changes.Clear();
            world.GetUnitCombatDB().SetStat(a, "A3xbQ1as", 2);
            parameters.targetEntityHandle = a;
            DamageHelper.ApplyAddEnergyShield(1, owner, a, action.Guid, record,
                GameplayChangeContext.NONE, engine, world, library, changes);
            DamageHelper.ApplyDamage(4, false, false, parameters, engine, record, changes);
            DamageHelper.ApplyAddEnergyShield(1, owner, a, action.Guid, record,
                GameplayChangeContext.NONE, engine, world, library, changes);
            var split = changes.WorldStateChangesListRo.OfType<WorldStateChangeDamageUnit>().Single();
            Check(split.PreviousHpEnergyShield.energyShield == 3 && split.HpEnergyShield.energyShield == 0
                && split.PreviousHpEnergyShield.hp - split.HpEnergyShield.hp == 1, "Native incoming hit consumes shield before health");
            Check(Render(assembly, changes.WorldStateChangesListRo, owner.Handle).Length == 3,
                "Production grouping preserves shield gain, shield consumption, then replacement shield");
            // Reconstruct Flurry's five-hit case using its extracted damage amount.
            // The native DamageHelper and death checkpoint generate the outcome stream;
            // no fake death events are inserted into this fixture.
            string flurryFile = Directory.GetFiles("decompiled/assets/definitions/ActionData", "Flurry_Damage_Action_*.json").Single();
            var flurry = (Dictionary<string, object>)Json.Parse(File.ReadAllText(flurryFile));
            int perHit = Convert.ToInt32(((Dictionary<string, object>)flurry["fields"])["paramInt"]);
            Check(perHit == 30, "Extracted Flurry action supplies the native 30 damage parameter");
            changes.Clear();
            foreach (var target in new[] { a, b })
            {
                world.GetUnitCombatDB().SetStat(target, "nJj1wHLS", 125);
                world.GetUnitCombatDB().SetStat(target, "A3xbQ1as", 0);
                parameters.targetEntityHandle = target;
                for (int hitIndex = 0; hitIndex < 5; hitIndex++)
                    DamageHelper.ApplyDamage(perHit, false, false, parameters, engine, record, changes);
                WorldEngineHelper.CheckForDeadUnits(false, engine, world, library, changes);
            }
            Check(changes.WorldStateChangesListRo.OfType<WorldStateChangeUnitDeath>().Count() == 2,
                "Native death checkpoints emit both target deaths between target chains");
            var rendered = Render(assembly, changes.WorldStateChangesListRo, owner.Handle);
            Check(rendered.SequenceEqual(new[] { "FlatArther dealt 150 damage to Enemy 20 and Enemy 30.",
                "Enemy 20 and Enemy 30 died." }), "Production journal groups native lethal Flurry target chains without a death exception");
            // Native action states retain status objects; prove the production snapshot
            // keeps the trigger target even when that object is subsequently reused.
            var statusState = new StatusEffectState(); statusState.SetContextTargetUnit(a);
            var state = ActionState.CreateForStatusEffect(owner, FixVec2.Zero, FixVec2.Zero, b, FixVec2.Zero,
                action, statusState, new Data.StatusEffectData(), null, null, "native context fixture");
            var begin = new WorldStateChangeActionBegin(action, state);
            // The game's Mono Harmony cannot run under .NET 10; invoke the same
            // production postfix explicitly after this real native constructor.
            context.GetNestedType("BeginPatch", All).GetMethod("Postfix", All).Invoke(null, new object[] { begin, state });
            statusState.SetContextTargetUnit(new EntityHandle(99));
            var reads = (int[])context.GetMethod("Read", All).Invoke(null, new object[] { begin });
            Check(reads.Contains(a.Handle) && reads.Contains(b.Handle) && reads.Contains(owner.Handle) && !reads.Contains(99),
                "Production snapshot preserves proc context before mutable state reuse");
            var causality = Activator.CreateInstance(assembly.GetType("InkboundAccess.Events.EventCausality"), true);
            var observe = causality.GetType().GetMethod("Observe", All);
            var causeOf = causality.GetType().GetMethod("Damage", All);
            var secondAction = new Data.ActionData(); Set(secondAction, "id", "fixture:second-action");
            var reactive = new Data.StatusEffectData(); Set(reactive, "id", "fixture:reactive");
            WorldStateChangeDamageUnit Payload(Data.ActionData data, Data.StatusEffectData effect, EntityHandle target)
                => new WorldStateChangeDamageUnit(owner, target, Team.Enemy, true, 10,
                    new HpEnergyShield { hp = 100, maxHp = 100 }, new HpEnergyShield { hp = 90, maxHp = 100 },
                    false, false, false, data, null, effect, null, GameplayChangeContext.DamageResolution);
            // Both procs are queued before either action runs, as can happen with
            // multi-hit graphs. Their parent hits must not be replaced by the latest hit.
            foreach (var parentAction in new[] { action, secondAction })
            {
                observe.Invoke(causality, new object[] { Payload(parentAction, null, a) });
                observe.Invoke(causality, new object[] { new WorldStateChangeUnitStatusEffectAction(a, owner,
                    reactive, ProcType.OnDamageDoneToUnit, false, new Data.StatusEffectData.ProcEffect()) });
            }
            var parentCauses = new List<string>();
            foreach (var parentAction in new[] { action, secondAction })
            {
                var queued = ActionState.CreateForStatusEffect(owner, FixVec2.Zero, FixVec2.Zero, a, FixVec2.Zero,
                    action, statusState, reactive, null, null, "queued provenance fixture");
                observe.Invoke(causality, new object[] { new WorldStateChangeActionBegin(action, queued) });
                var childHit = Payload(action, reactive, b);
                observe.Invoke(causality, new object[] { childHit });
                parentCauses.Add((string)causeOf.Invoke(causality, new object[] { childHit }));
                observe.Invoke(causality, new object[] { new WorldStateChangeUnitFinishStatusEffectAction(owner, a,
                    Team.Enemy, reactive, false, default) });
                observe.Invoke(causality, new object[] { new WorldStateChangeActionEnd(action) });
            }
            Check(parentCauses[0].Contains(action.Guid) && !parentCauses[0].Contains(secondAction.Guid)
                && parentCauses[1].Contains(secondAction.Guid), "Queued native procs retain FIFO parent provenance when later hits arrive first");
            causality.GetType().GetMethod("Reset", All).Invoke(causality, null);
            Check(causality.GetType().GetProperty("Current", All).GetValue(causality) == null,
                "Resolution reset retires native action provenance");
            string ResourceKey(EntityHandle recipient) => (string)causality.GetType().GetMethod("ResourceResolution", All)
                .Invoke(causality, new object[] { recipient });
            void ObservePickup(WorldStateChange change) => observe.Invoke(causality, new object[] { change });
            ObservePickup(new WorldStateChangePickupActivated(a, b, new Data.PickupData()));
            string willKey = ResourceKey(a);
            ObservePickup(new WorldStateChangeUnitStatusEffectAction(a, owner, reactive, ProcType.OnHealthOrbPickedUp,
                false, new Data.StatusEffectData.ProcEffect()));
            var orbAction = ActionState.CreateForStatusEffect(owner, FixVec2.Zero, FixVec2.Zero, a, FixVec2.Zero,
                action, statusState, reactive, null, null, "Power Orb movement");
            ObservePickup(new WorldStateChangeActionBegin(action, orbAction));
            Check(willKey != null && ResourceKey(a) == willKey && ResourceKey(owner) != willKey,
                "Direct Will and triggered Movement share only the collector's pickup");
            ObservePickup(new WorldStateChangeActionEnd(action));
            ObservePickup(new WorldStateChangeActionStackEnd());
            Check(ResourceKey(a) == null, "Pickup scope ends with the action stack");
            ObservePickup(new WorldStateChangePickupActivated(a, b, new Data.PickupData()));
            Check(ResourceKey(a) != willKey, "Successive pickups have independent resource totals");
            string StatusKey() => (string)causality.GetType().GetProperty("StatusResolution", All).GetValue(causality);
            // As in the Argolath fixture, skip the Unity-only animation helper.
            var playMarker = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(WorldStateChangeUnitPlayAbility));
            Set(playMarker, "<UnitEntityHandle>k__BackingField", owner);
            void StartCast() => observe.Invoke(causality, new[] { playMarker });
            causality.GetType().GetMethod("Reset", All).Invoke(causality, null);
            StartCast();
            var directKey = StatusKey();
            observe.Invoke(causality, new object[] { new WorldStateChangeUnitStatusEffectAction(a, owner, reactive,
                ProcType.OnHealthOrbPickedUp, false, new Data.StatusEffectData.ProcEffect()) });
            observe.Invoke(causality, new object[] { new WorldStateChangeActionBegin(action, orbAction) });
            Check(directKey != null && StatusKey() == directKey && ResourceKey(owner) != directKey,
                "Standalone proc keeps its cause while its stacks join the active cast");
            observe.Invoke(causality, new object[] { new WorldStateChangeActionEnd(action) });
            StartCast();
            Check(StatusKey() != directKey, "Repeated casts have independent status totals");
            string StatKey() => (string)causality.GetType().GetProperty("StatResolution", All).GetValue(causality);
            void ObserveStat(WorldStateChange change) => observe.Invoke(causality, new object[] { change });
            ObserveStat(new WorldStateChangeAdvanceTurnPhase(a, TurnPhase.StartPlayerTurn));
            ObserveStat(new WorldStateChangeActionStackBegin());
            var startKey = StatKey();
            ObserveStat(new WorldStateChangeActionStackEnd());
            ObserveStat(new WorldStateChangeActionStackBegin());
            Check(startKey != null && StatKey() == startKey, "Turn-start bonuses share a total across action stacks");
            ObserveStat(new WorldStateChangeActionStackEnd());
            ObserveStat(new WorldStateChangeAdvanceTurnPhase(a, TurnPhase.PlayerTurn));
            Check(StatKey() == null, "Turn-start bonus scope ends at player control");
            StartCast();
            var bonusKey = StatKey();
            StartCast();
            Check(bonusKey != null && bonusKey != StatKey(), "Repeated casts keep separate stat totals");
            Console.WriteLine("PASS: " + checks + " native combat simulation checks");
        }
    }
}
