using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using FixedPointy;
using InkboundAccess;
using InkboundAccess.Localization;
using ShinyShoe.Ares;
using ShinyShoe.Ares.WorldHandle;
using ShinyShoe.SharedDataLoader;
using ShinyShoe.SharedDataLoader.XNode;
using Data = ShinyShoe.Ares.SharedSOs;

internal static class ArgolathBootstrap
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
        try { typeof(ArgolathBootstrap).Assembly.GetType("ArgolathChecks").GetMethod("Run").Invoke(null, null); return 0; }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }
}

internal static class ArgolathChecks
{
    sealed class Logs : ShinyShoe.Logging.ILogProvider
    {
        internal static int Errors;
        public void Verbose(string s, ShinyShoe.LogOptions o) { }
        public void Debug(string s, ShinyShoe.LogOptions o) { }
        public void Info(string s, ShinyShoe.LogOptions o) { }
        public void Warning(string s, ShinyShoe.LogOptions o) { Console.Error.WriteLine(s.Split('\n')[0]); }
        public void Error(string s, ShinyShoe.LogOptions o) { Errors++; Console.Error.WriteLine(string.Join("\n", s.Split('\n').Take(3))); }
        public void CloseLog() { }
    }
    const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    static FieldInfo Field(Type type, string name)
    {
        for (; type != null; type = type.BaseType)
        {
            var field = type.GetField(name, All | BindingFlags.DeclaredOnly);
            if (field != null) return field;
        }
        return null;
    }
    static void Set(object obj, string name, object value) => Field(obj.GetType(), name).SetValue(obj, value);
    static Dictionary<string, object> Map(object value) => (Dictionary<string, object>)value;
    static object[] Items(object value) => ((IEnumerable)value).Cast<object>().ToArray();
    static Data.AIBehaviorData InertAI()
    {
        var ai = new Data.AIBehaviorData();
        Set(ai, "aiStates", new Data.GenericSerializedListData<Data.AIState>(new List<Data.AIState> {
            new Data.AIState("", Array.Empty<Data.AIEvaluationBlock>()),
            new Data.AIState("NearDeath", Array.Empty<Data.AIEvaluationBlock>()) }));
        return ai;
    }
    static object AssetJson(string path) => Json.Parse(System.Text.RegularExpressions.Regex.Replace(
        File.ReadAllText(path), "(\"(?:fileID|\\$typeFileId)\"\\s*:\\s*)(-?\\d+)", "$1\"$2\""));
    static void Check(bool value, string message) { if (!value) throw new Exception(message); Console.WriteLine("PASS: " + message); }
    static string[] Render(IEnumerable<WorldStateChange> changes, EntityHandle owner, EntityHandle boss, Data.StatusEffectData link, Data.StatusEffectData frost)
    {
        var assembly = typeof(Plugin).Assembly;
        var factType = assembly.GetType("InkboundAccess.Events.LogFact");
        var journal = Activator.CreateInstance(assembly.GetType("InkboundAccess.Events.EventJournal"), true);
        var add = journal.GetType().GetMethod("Add", All);
        var causes = Activator.CreateInstance(assembly.GetType("InkboundAccess.Events.EventCausality"), true);
        var observe = causes.GetType().GetMethod("Observe", All);
        int[] context = Array.Empty<int>();
        string Name(EntityHandle unit) => unit == owner ? "FlatArther" : unit == boss ? "Argolath, Terror of the Inky Depths 1" : "Ink Slapper " + (unit.Handle - 2);
        string Effect(Data.StatusEffectData data) => data == link ? "Leviathan" : data == frost ? "Frostbite"
            : data.name == "Poison_StatusEffect" ? "Poison" : data.name == "Spiked_StatusEffect" ? "Spiked" : data.name;
        foreach (var change in changes)
        {
            observe.Invoke(causes, new object[] { change });
            if (change is WorldStateChangeActionBegin begin)
            {
                var state = begin.ActionState;
                context = new[] { state.GetCasterEntHandle(), state.GetTargetUnitHandle(),
                    state.GetStatusEffectState()?.ContextTargetUnitEntityHandle ?? EntityHandle.InvalidEntity }
                    .Where(u => u.IsValid).Select(u => u.Handle).Distinct().ToArray();
                continue;
            }
            if (change is WorldStateChangeActionEnd) { context = Array.Empty<int>(); continue; }
            object fact = null;
            if (change is WorldStateChangeDamageUnit hit)
            {
                fact = Activator.CreateInstance(factType, true);
                Set(fact, "Kind", "damage"); Set(fact, "Amount", hit.DamageAmount);
                Set(fact, "TargetId", hit.UnitEntityHandle.Handle); Set(fact, "Target", Name(hit.UnitEntityHandle));
                Set(fact, "SourceId", hit.SourceEntityHandle.Handle);
                Set(fact, "Source", hit.StatusEffectData == null ? Name(hit.SourceEntityHandle) : Effect(hit.StatusEffectData));
                Set(fact, "EffectId", hit.StatusEffectData?.Guid ?? hit.ActionData?.Guid);
                Set(fact, "ReadUnits", context.Concat(new[] { hit.SourceEntityHandle.Handle }).Distinct().ToArray());
                causes.GetType().GetMethod("DescribeDamage", All).Invoke(causes, new object[] {
                    fact, hit, hit.StatusEffectData == null ? null : Effect(hit.StatusEffectData) });
                Set(fact, "AdditiveDamage", hit.HpEnergyShield.hp > 1
                    && hit.PreviousHpEnergyShield.energyShield == hit.HpEnergyShield.energyShield && !hit.WasDodged);
                Set(fact, "ShieldLoss", hit.PreviousHpEnergyShield.energyShield - hit.HpEnergyShield.energyShield);
                Set(fact, "HealthLoss", hit.PreviousHpEnergyShield.hp - hit.HpEnergyShield.hp);
            }
            else if (change is WorldStateChangeUnitRemoveStatusEffectStacks loss && loss.StatusEffectData == frost)
            {
                fact = Activator.CreateInstance(factType, true); Set(fact, "Kind", "loss");
                Set(fact, "TargetId", loss.TargetUnitEntityHandle.Handle); Set(fact, "Target", Name(loss.TargetUnitEntityHandle));
                Set(fact, "Effect", Effect(loss.StatusEffectData)); Set(fact, "EffectId", loss.StatusEffectData.Guid);
                Set(fact, "Amount", loss.NewStacksValue == 0 ? 0 : loss.StacksRemoved);
                Set(fact, "ReadUnits", context);
                Set(fact, "Cause", causes.GetType().GetProperty("Current", All).GetValue(causes));
            }
            else if (change is WorldStateChangeUnitInteractabilityStateChanged immune)
            {
                var barrier = Activator.CreateInstance(factType, true); Set(barrier, "Kind", "order_barrier");
                Set(barrier, "TargetId", immune.UnitHandle.Handle); Set(barrier, "ReadUnits", Array.Empty<int>());
                Set(barrier, "ScopedBarrier", true); add.Invoke(journal, new[] { barrier });
                var args = new object[] { immune, false };
                bool changed = (bool)assembly.GetType("InkboundAccess.Events.ImmunityTransitions").GetMethod("TryRead", All).Invoke(null, args);
                if (!changed) continue;
                fact = Activator.CreateInstance(factType, true); Set(fact, "Kind", (bool)args[1] ? "immune" : "no_longer_immune");
                Set(fact, "TargetId", immune.UnitHandle.Handle); Set(fact, "Target", Name(immune.UnitHandle));
                Set(fact, "ReadUnits", context);
            }
            else if (change is WorldStateChangeAiStateChanged ai)
            {
                fact = Activator.CreateInstance(factType, true); Set(fact, "Kind", "order_barrier");
                Set(fact, "TargetId", ai.UnitHandle.Handle); Set(fact, "ReadUnits", Array.Empty<int>());
                Set(fact, "ScopedBarrier", true);
            }
            if (fact != null) add.Invoke(journal, new[] { fact });
        }
        return ((IEnumerable)journal.GetType().GetMethod("Flush", All).Invoke(journal, null)).Cast<object>()
            .Select(e => (string)Field(e.GetType(), "Text").GetValue(e)).ToArray();
    }

    // Restores the extracted managed graph nodes and their real port connections.
    // Unit definitions provide identity only; this fixture seeds explicit HP/stats and
    // does not pretend to generate the boss room, waves, AI or a full saved run.
    sealed class Library : AssetLibrary
    {
        readonly Dictionary<string, string> paths = new Dictionary<string, string>();
        readonly Dictionary<string, object> assets = new Dictionary<string, object>();
        public Library() : base(true)
        {
            foreach (string path in Directory.EnumerateFiles("decompiled/assets/definitions", "*.json", SearchOption.AllDirectories))
            {
                string name = Path.GetFileNameWithoutExtension(path);
                paths[name.Substring(name.LastIndexOf('_') + 1)] = path;
            }
        }
        public readonly Data.ActionData Binding = new Data.ActionData();
        public T Named<T>(string prefix) where T : class
            => (T)Load(paths.Single(p => new DirectoryInfo(Path.GetDirectoryName(p.Value)).Name == typeof(T).Name
                && Path.GetFileName(p.Value).StartsWith(prefix + "_", StringComparison.Ordinal)).Key);
        public object Load(string key)
        {
            if (assets.TryGetValue(key, out var result)) return result;
            var record = Map(AssetJson(paths[key]));
            var type = typeof(WorldState).Assembly.GetType((string)record["className"], true);
            result = Activator.CreateInstance(type); assets[key] = result;
            var fields = Map(record["fields"]);
            foreach (var pair in fields)
            {
                string name = pair.Key;
                if (name.StartsWith("m_") && name != "m_Name" || name == "ports" || name == "graph" || name == "nodes"
                    || name.StartsWith("asset") || name.Contains("PlayerRecord") || name.Contains("playerRecord")) continue;
                if (result is Data.UnitData && name != "id" && name != "m_Name" && name != "unitName") continue;
                var field = Field(type, name);
                if (field != null) field.SetValue(result, ConvertValue(pair.Value, field.FieldType));
            }
            if (result is Data.ActionGraph graph)
            {
                var records = Items(fields["nodes"]).Select(Map).ToArray();
                foreach (var nodeRecord in records)
                {
                    var node = (Node)Load((string)nodeRecord["$typeGuid"] + "-" + nodeRecord["$typeFileId"]);
                    node.graph = graph; graph.nodes.Add(node); node.UpdatePorts();
                }
                foreach (var nodeRecord in records)
                {
                    string nodeKey = (string)nodeRecord["$typeGuid"] + "-" + nodeRecord["$typeFileId"];
                    var node = (Node)assets[nodeKey];
                    var nodeFields = Map(Map(AssetJson(paths[nodeKey]))["fields"]);
                    foreach (var port in Items(Map(nodeFields["ports"])["valuesList"]).Select(Map))
                    {
                        if (Convert.ToInt32(Map(port["_direction"])["$enum"]) != 1) continue;
                        foreach (var connection in Items(port["connections"]).Select(Map))
                        {
                            var target = Map(connection["node"]);
                            var targetNode = (Node)assets[(string)target["$typeGuid"] + "-" + target["$typeFileId"]];
                            node.GetPort((string)port["_fieldName"]).Connect(targetNode.GetPort((string)connection["fieldName"]));
                        }
                    }
                }
            }
            if (result is Data.UnitData) Set(result, "aiBehaviorData", InertAI());
            return result;
        }
        object ConvertValue(object value, Type type)
        {
            if (value == null) return null;
            if (type == typeof(string)) return Convert.ToString(value);
            if (type.IsEnum) return Enum.ToObject(type, Convert.ToInt32(Map(value)["$enum"]));
            if (type.IsPrimitive) return Convert.ChangeType(value, type);
            if (value is Dictionary<string, object> map)
            {
                if (map.ContainsKey("fileID"))
                    return Convert.ToInt64(map["fileID"]) == 0 ? null : Load((string)map["guid"] + "-" + map["fileID"]);
                var result = Activator.CreateInstance(type);
                foreach (var pair in map)
                {
                    var field = Field(type, pair.Key);
                    if (field != null) field.SetValue(result, ConvertValue(pair.Value, field.FieldType));
                }
                return result;
            }
            if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>))
            {
                var list = (IList)Activator.CreateInstance(type);
                foreach (var item in Items(value)) list.Add(ConvertValue(item, type.GetGenericArguments()[0]));
                return list;
            }
            throw new NotSupportedException(type.FullName);
        }
        protected override AssetLibraryManifest CreateManifest()
        {
            var global = new Data.GlobalGameData();
            Set(global, "nearDeathStateName", "NearDeath");
            var healthOrb = new Data.HealthOrbData(); Set(healthOrb, "healthOrbPickupData", new Data.PickupData());
            Set(global, "healthOrbData", healthOrb);
            Set(global, "statTagData", new Data.StatTagData());
            Set(global, "finishStatusEffectActionData", Named<Data.ActionData>("FinishStatusEffect_Action"));
            var entries = new List<AssetLibraryManifest.Entry>();
            Set(Binding, "id", "fixture:binding");
            entries.Add(new AssetLibraryManifest.Entry { name = "fixture:binding", asset = Binding, dataId = Binding.Guid,
                classType = typeof(Data.ActionData), assetID = new AssetID(11400000, "fixture:binding") });
            var dummy = new Data.UnitData(); Set(dummy, "id", "fixture:other-unit"); Set(dummy, "aiBehaviorData", InertAI());
            entries.Add(new AssetLibraryManifest.Entry { name = "fixture:other-unit", asset = dummy, dataId = dummy.Guid,
                classType = typeof(Data.UnitData), assetID = new AssetID(11400000, "fixture:other-unit") });
            foreach (var pair in assets.ToArray())
            {
                if (!(pair.Value is Data.BaseData data)) continue;
                entries.Add(new AssetLibraryManifest.Entry { name = pair.Key, asset = (ShinyShoe.SharedDataLoader.UnityEngine.UnityAsset)data, dataId = data.Guid,
                    classType = data.GetType(), className = data.GetType().FullName, assetID = new AssetID(11400000, pair.Key) });
            }
            entries.Add(new AssetLibraryManifest.Entry { name = "GlobalTuning/GlobalGameData", asset = global,
                dataId = "fixture-global", classType = typeof(Data.GlobalGameData), assetID = new AssetID(11400000, "fixture-global") });
            return new AssetLibraryManifest { entries = entries };
        }
        protected override YamlTextResult LoadYamlTextOrBinary(AssetLibraryManifest.Entry entry) => throw new NotSupportedException();
    }
    static void SnapshotImmunity(WorldState world, WorldStateChanges changes, EntityHandle target, bool before)
    {
        var type = typeof(Plugin).Assembly.GetType("InkboundAccess.Events.ImmunityTransitions").GetNestedType("TogglePatch", All);
        type.GetMethod("Postfix", All).Invoke(null, new object[] { target, world.GetUnitCombatDB(), changes, (bool?)before });
    }
    public static void Run()
    {
        ShinyShoe.Log.AddProvider(new Logs());
        var strings = Map(Json.Parse(File.ReadAllText("assets/locale/en-US/ui.json")));
        strings["preview.immune"] = Map(Json.Parse(File.ReadAllText("assets/locale/en-US/combat.json")))["preview.immune"];
        Message.LocalizationResolver = (table, key) => (string)strings[key];
        var library = new Library();
        var link = library.Named<Data.StatusEffectData>("LinkHealth_StatusEffect");
        var poison = library.Named<Data.StatusEffectData>("Poison_StatusEffect");
        var frost = library.Named<Data.StatusEffectData>("Frostbite_StatusEffect");
        var healthLinkAction = library.Named<Data.ActionData>("HealthLink_Action");
        var nearDeath = library.Named<Data.StatusEffectData>("CanBeNearDeath_StatusEffect");
        var revive = library.Named<Data.ActionData>("ReviveUnit_Action");
        var spiked = library.Named<Data.StatusEffectData>("Spiked_StatusEffect");
        var bossData = (Data.UnitData)Field(typeof(Data.ActionData), "paramUnitData").GetValue(healthLinkAction);
        library.Initialize();
        Console.WriteLine("Loaded native link " + link.Guid + " and Frostbite " + frost.Guid);
        var world = new WorldState();
        var engine = new WorldEngine(ShinyShoe.OfflineType.OfflineMode, null, true); engine.BindAssetLibrary(library);
        var owner = world.GetEntityDB().AddEntity(EntityType.Unit);
        var boss = world.GetEntityDB().AddEntity(EntityType.Unit);
        var tentacle = world.GetEntityDB().AddEntity(EntityType.Unit);
        var zone = new EntityHandle(100);
        world.GetCombatZoneDB().RegisterEntity(zone);
        var combat = (CombatState)typeof(CombatZoneDB).GetMethod("GetCombatState", All).Invoke(world.GetCombatZoneDB(), new object[] { zone });
        combat.turnPhaseStateMachine.SetState(TurnPhase.PlayerTurn, 0);
        foreach (var unit in new[] { owner, boss, tentacle })
        {
            world.GetUnitCombatDB().RegisterEntity(unit); world.GetUnitCombatDB().SetTeam(unit, unit == owner ? Team.Friendly : Team.Enemy);
            world.GetUnitCombatDB().SetCombatZoneEntityHandle(unit, zone);
            world.GetUnitCombatDB().SetStat(unit, "nJj1wHLS", 10000);
            world.GetUnitCombatDB().SetStat(unit, "VOj3zfre", 10000);
            world.GetStatusEffectDB().RegisterEntity(unit); world.GetAbilityDB().RegisterEntity(unit);
            world.GetWorldBoardDB().RegisterEntity(unit);
            world.GetScriptableObjectDB().RegisterEntity(unit);
            world.GetScriptableObjectDB().SetGuid(unit, unit == boss ? bossData.Guid : "fixture:other-unit");
        }
        var changes = new WorldStateChanges();
        // LinkHealth's source is the boss, its attachment is the tentacle.
        world.GetStatusEffectDB().AddStatusEffect(tentacle, boss, EntityHandle.InvalidEntity, 1, 0,
            EntityHandle.InvalidEntity, link, true, out _, out _, out _);
        var action = library.Binding;
        var parameters = new DamageHelper.Params { ownerEntityHandle = owner, targetEntityHandle = tentacle,
            worldState = world, worldStateRo = world, assetLibrary = library, actionData = action,
            matchingTags = Array.Empty<string>(), unitCombatDbRo = world.GetUnitCombatDBRo(), abilityDbRo = world.GetAbilityDBRo(), allowOnHittingProc = true };
        DamageHelper.ApplyDamage(100, false, false, parameters, engine,
            new PlayerRecordUpdateParameters(engine, world, library, false), changes);
        engine.ResolveActionStack(ShinyShoe.ActionStackResolutionTrigger.ProcStatusEffect, world, changes);
        foreach (var hit in changes.WorldStateChangesListRo.OfType<WorldStateChangeDamageUnit>())
            Console.WriteLine((hit.StatusEffectData?.name ?? "Binding") + " -> " + hit.UnitEntityHandle.Handle + ": " + hit.DamageAmount);
        Check(changes.WorldStateChangesListRo.OfType<WorldStateChangeDamageUnit>().Count() >= 2, "Native link graph transferred tentacle damage");
        Check(world.GetUnitCombatDB().GetFunctionalStat(boss, "nJj1wHLS") == 9900, "Health link finds the actual boss identity");
        changes.Clear();
        world.GetStatusEffectDB().AddStatusEffect(tentacle, owner, EntityHandle.InvalidEntity, 3, 0,
            EntityHandle.InvalidEntity, frost, true, out _, out _, out _);
        DamageHelper.ApplyDamage(100, false, false, parameters, engine,
            new PlayerRecordUpdateParameters(engine, world, library, false), changes);
        engine.ResolveActionStack(ShinyShoe.ActionStackResolutionTrigger.ProcStatusEffect, world, changes);
        foreach (var hit in changes.WorldStateChangesListRo.OfType<WorldStateChangeDamageUnit>())
            Console.WriteLine((hit.StatusEffectData?.name ?? "Binding") + " -> " + hit.UnitEntityHandle.Handle + ": " + hit.DamageAmount);
        Check(changes.WorldStateChangesListRo.OfType<WorldStateChangeDamageUnit>().Any(h => h.StatusEffectData == frost), "Native Frostbite proc graph executes");
        var output = new List<string> { "Native health link and Frostbite (neutral fixture stats):" };
        output.AddRange(Render(changes.WorldStateChangesListRo, owner, boss, link, frost));
        Check(output[1].Contains("Leviathan transferred 150 damage"), "Both actual transfers share the attack summary");
        // One pending binding resolution, with all three real native target chains.
        // ApplyDamage queues/resolves the same proc graphs as the single-target case;
        // the journal is flushed only after every target has completed.
        changes.Clear();
        var slappers = new List<EntityHandle> { tentacle };
        EntityHandle AddEnemy()
        {
            var extra = world.GetEntityDB().AddEntity(EntityType.Unit);
            world.GetUnitCombatDB().RegisterEntity(extra); world.GetUnitCombatDB().SetTeam(extra, Team.Enemy);
            world.GetUnitCombatDB().SetCombatZoneEntityHandle(extra, zone);
            world.GetUnitCombatDB().SetStat(extra, "nJj1wHLS", 10000);
            world.GetUnitCombatDB().SetStat(extra, "VOj3zfre", 10000);
            world.GetStatusEffectDB().RegisterEntity(extra); world.GetAbilityDB().RegisterEntity(extra);
            world.GetWorldBoardDB().RegisterEntity(extra); world.GetScriptableObjectDB().RegisterEntity(extra);
            world.GetScriptableObjectDB().SetGuid(extra, "fixture:other-unit");
            return extra;
        }
        for (int index = 0; index < 2; index++)
        {
            var extra = AddEnemy();
            slappers.Add(extra);
            world.GetStatusEffectDB().AddStatusEffect(extra, boss, EntityHandle.InvalidEntity, 1, 0,
                EntityHandle.InvalidEntity, link, true, out _, out _, out _);
            world.GetStatusEffectDB().AddStatusEffect(extra, owner, EntityHandle.InvalidEntity, 3, 0,
                EntityHandle.InvalidEntity, frost, true, out _, out _, out _);
        }
        int bossBefore = world.GetUnitCombatDB().GetFunctionalStat(boss, "nJj1wHLS");
        foreach (var slapper in slappers)
        {
            parameters.targetEntityHandle = slapper;
            DamageHelper.ApplyDamage(100, false, false, parameters, engine,
                new PlayerRecordUpdateParameters(engine, world, library, false), changes);
            engine.ResolveActionStack(ShinyShoe.ActionStackResolutionTrigger.ProcStatusEffect, world, changes);
        }
        Check(changes.WorldStateChangesListRo.OfType<WorldStateChangeDamageUnit>().Count(h => h.StatusEffectData == frost) == 3,
            "One multi-target resolution triggers native Frostbite on all three slappers");
        Check(bossBefore - world.GetUnitCombatDB().GetFunctionalStat(boss, "nJj1wHLS") == 450,
            "Argolath receives all three binding hits and all three Frostbite transfers");
        var multi = Render(changes.WorldStateChangesListRo, owner, boss, link, frost);
        output.Add(""); output.Add("One binding hits three slappers with Frostbite:"); output.AddRange(multi);
        Check(multi.SequenceEqual(new[] {
            "FlatArther dealt 100 damage and 50 Frostbite damage to Ink Slapper 1, Ink Slapper 2, and Ink Slapper 3.\n" +
            "Leviathan transferred 450 damage to Argolath, Terror of the Inky Depths 1.",
            "Ink Slapper 1, Ink Slapper 2, and Ink Slapper 3 lost 1 Frostbite." }),
            "Binding and Frostbite share targets and all six transfers total once");
        // The animation helper requires Unity's Mono runtime. Populate the
        // native play marker's identity only for this replay.
        var play = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(WorldStateChangeUnitPlayAbility));
        Set(play, "<UnitEntityHandle>k__BackingField", owner);
        var attack = new[] { (WorldStateChange)play }.Concat(changes.WorldStateChangesListRo).ToArray();
        var repeated = Render(attack.Concat(changes.WorldStateChangesListRo), owner, boss, link, frost);
        Check(repeated.Length == 2 && repeated[0].Contains("200 damage and 100 Frostbite damage")
            && repeated[0].Contains("transferred 900 damage") && repeated[1].Contains("lost 2 Frostbite"),
            "Repeated hits within a cast combine across their own stack consumption");
        var separate = Render(attack.Concat(attack), owner, boss, link, frost);
        Check(separate.Count(line => line.Contains("transferred 450 damage")) == 2,
            "A second native play starts a new damage summary in the same queue");
        // Replay the real three-target trace with a native phase-state notification
        // between targets. This checks the barrier, not a fabricated full boss AI phase.
        var phaseTrace = changes.WorldStateChangesListRo.ToList();
        int nextTarget = phaseTrace.FindIndex(c => c is WorldStateChangeDamageUnit h
            && h.StatusEffectData == null && h.UnitEntityHandle == slappers[1]);
        phaseTrace.Insert(nextTarget, new WorldStateChangeAiStateChanged(boss, "fixture:phase-boundary"));
        var phased = Render(phaseTrace, owner, boss, link, frost);
        Check(phased.SequenceEqual(multi), "Silent boss AI changes leave damage and transfer totals intact");
        File.WriteAllLines("tests/Events/bin/native/argolath-phase-boundary-output.txt", phased);
        File.WriteAllLines("tests/Events/bin/native/argolath-multitarget-output.txt", multi);
        parameters.targetEntityHandle = tentacle;
        changes.Clear();
        world.GetStatusEffectDB().AddStatusEffect(tentacle, tentacle, EntityHandle.InvalidEntity, 1, 0,
            EntityHandle.InvalidEntity, nearDeath, true, out _, out _, out _);
        world.GetUnitCombatDB().SetStat(tentacle, "frNtAO1z", 1);
        world.GetUnitCombatDB().SetStat(tentacle, "nJj1wHLS", 40);
        DamageHelper.ApplyDamage(100, false, false, parameters, engine,
            new PlayerRecordUpdateParameters(engine, world, library, false), changes);
        engine.ResolveActionStack(ShinyShoe.ActionStackResolutionTrigger.ProcStatusEffect, world, changes);
        Check(world.GetUnitCombatDB().GetFunctionalStat(tentacle, "nJj1wHLS") == 1, "Native near-death damage clamps the tentacle to 1 HP");
        Check(world.GetUnitCombatDB().GetInvulnerable(tentacle), "Native near-death graph makes the tentacle immune");
        Check(!changes.WorldStateChangesListRo.OfType<WorldStateChangeUnitDeath>().Any(d => d.UnitEntityHandle == tentacle), "Tentacle immunity is not logged as death");
        SnapshotImmunity(world, changes, tentacle, false);
        output.Add(""); output.Add("Native 1 HP immunity transition:");
        output.AddRange(Render(changes.WorldStateChangesListRo, owner, boss, link, frost));
        // Replay the same native transition before the queued transfer, as can
        // happen when multiple tentacles reach their health floor in one cast.
        var delayed = changes.WorldStateChangesListRo.ToList();
        var immunity = delayed.OfType<WorldStateChangeUnitInteractabilityStateChanged>().First(c => c.UnitHandle == tentacle);
        delayed.Remove(immunity);
        delayed.Insert(delayed.FindIndex(c => c is WorldStateChangeDamageUnit h && h.StatusEffectData == link), immunity);
        SnapshotImmunity(world, changes, tentacle, false);
        var delayedRows = Render(delayed, owner, boss, link, frost);
        Check(delayedRows[0].Contains("Leviathan transferred 100 damage") &&
            delayedRows.Any(row => row.Contains("gained invulnerable")), "Native link stays with its hit across immunity: " + string.Join(" | ", delayedRows));
        changes.Clear();
        var revivalState = ActionState.CreateForPassiveAction(boss, tentacle, null, FixVec2.Zero, revive, null, null, "isolated native revival");
        typeof(WorldEngine).GetMethod("ResolveAction", All).Invoke(engine, new object[] { revivalState, revive, world, changes });
        Check(!world.GetUnitCombatDB().GetInvulnerable(tentacle)
            && world.GetUnitCombatDB().GetFunctionalStat(tentacle, "nJj1wHLS") == 10000, "Native revival graph restores health and vulnerability");
        SnapshotImmunity(world, changes, tentacle, true);
        output.Add(""); output.Add("Native revival transition:");
        output.AddRange(Render(changes.WorldStateChangesListRo, owner, boss, link, frost));
        Check(output.Last() == "Ink Slapper 1 lost invulnerable.", "Production transition reader and journal report immunity ending");
        changes.Clear();
        world.GetStatusEffectDB().AddStatusEffect(owner, owner, EntityHandle.InvalidEntity, 4, 0,
            EntityHandle.InvalidEntity, spiked, true, out _, out _, out _);
        world.GetUnitCombatDB().SetStat(owner, "A3xbQ1as", 10);
        parameters.targetEntityHandle = owner; parameters.ownerEntityHandle = tentacle;
        DamageHelper.ApplyDamage(8, false, false, parameters, engine,
            new PlayerRecordUpdateParameters(engine, world, library, false), changes);
        engine.ResolveActionStack(ShinyShoe.ActionStackResolutionTrigger.ProcStatusEffect, world, changes);
        Check(changes.WorldStateChangesListRo.OfType<WorldStateChangeDamageUnit>().Any(h => h.StatusEffectData == spiked),
            "Native Spiked retaliation still executes after a shielded enemy attack");
        var retaliation = Render(changes.WorldStateChangesListRo, owner, boss, link, frost);
        Check(retaliation.Length == 2 && retaliation[0].Contains("8 shield and 0 health lost")
            && retaliation[1].StartsWith("Spiked dealt") && retaliation[1].Contains("Leviathan transferred 40 damage"),
            "Causal grouping preserves incoming shield damage, retaliation, then transferred retaliation");
        output.Add(""); output.Add("Shielded incoming hit and native retaliation:"); output.AddRange(retaliation);
        changes.Clear();
        foreach (var slapper in slappers.Skip(1))
        {
            world.GetStatusEffectDB().AddStatusEffect(slapper, owner, EntityHandle.InvalidEntity, 3, 0,
                EntityHandle.InvalidEntity, poison, true, out _, out _, out _);
            CombatEngineHelper.ProcAllStatusEffects(slapper, slapper, ProcType.OnTurnEnd, 0, null, true,
                engine, world, library, changes, null, false);
        }
        var ticks = Render(changes.WorldStateChangesListRo, owner, boss, link, frost);
        output.Add(""); output.Add("End-turn Poison:"); output.AddRange(ticks);
        Check(ticks.Length == 1 && ticks[0].StartsWith("Poison dealt 15 damage to Ink Slapper 2 and Ink Slapper 3")
            && ticks[0].Contains("Leviathan transferred 30 damage"), "Native end-turn Poison groups recipients and linked damage");
        var twice = Render(changes.WorldStateChangesListRo.Concat(changes.WorldStateChangesListRo), owner, boss, link, frost);
        Check(twice.SequenceEqual(ticks.Concat(ticks)), "Repeated Poison ticks on the same recipients stay separate");
        // Thread's two hits land before the queued Frostbite and immunity actions run.
        changes.Clear();
        var slasher = AddEnemy();
        var bomb = AddEnemy();
        world.GetStatusEffectDB().AddStatusEffect(slasher, owner, EntityHandle.InvalidEntity, 1, 0,
            EntityHandle.InvalidEntity, frost, true, out _, out _, out _);
        world.GetStatusEffectDB().AddStatusEffect(bomb, bomb, EntityHandle.InvalidEntity, 1, 0,
            EntityHandle.InvalidEntity, nearDeath, true, out _, out _, out _);
        world.GetUnitCombatDB().SetStat(bomb, "frNtAO1z", 1);
        world.GetUnitCombatDB().SetStat(bomb, "nJj1wHLS", 32);
        parameters.ownerEntityHandle = owner;
        foreach (var target in new[] { slasher, bomb })
        {
            parameters.targetEntityHandle = target;
            DamageHelper.ApplyDamage(44, false, false, parameters, engine,
                new PlayerRecordUpdateParameters(engine, world, library, false), changes);
        }
        engine.ResolveActionStack(ShinyShoe.ActionStackResolutionTrigger.ProcStatusEffect, world, changes);
        SnapshotImmunity(world, changes, bomb, false);
        var thread = Render(new[] { (WorldStateChange)play }.Concat(changes.WorldStateChangesListRo), owner, boss, link, frost);
        output.Add(""); output.Add("Queued Frostbite across another target reaching its HP floor:"); output.AddRange(thread);
        Check(thread[0].Contains("44 damage to Ink Slapper 4 and 31 to Ink Slapper 5.\n50 Frostbite damage to Ink Slapper 4.")
            && thread.Any(line => line.Contains("gained invulnerable")), "A second unit reaching its HP floor preserves the first unit's queued Frostbite");
        Check(Logs.Errors == 0, "Native graphs completed without swallowed exceptions or assertions");
        string outputPath = "tests/Events/bin/native/argolath-output.txt";
        File.WriteAllLines(outputPath, output);
        Console.WriteLine(string.Join("\n", output));
        Console.WriteLine("Saved " + outputPath);
    }
}
