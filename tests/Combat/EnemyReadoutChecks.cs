using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using InkboundAccess;
using InkboundAccess.Localization;
using ShinyShoe.Ares;
using ShinyShoe.Ares.SharedSOs.ActionNodes;
using ShinyShoe.Ares.SharedSOs.ConstantNodes;
using ShinyShoe.Ares.SharedSOs.FlowNodes;
using ShinyShoe.Ares.SharedSOs.SetupNodes;
using ShinyShoe.SharedDataLoader;
using ShinyShoe.SharedDataLoader.XNode;
using Data = ShinyShoe.Ares.SharedSOs;

internal static class EnemyReadoutBootstrap
{
    public static void Main(string[] args)
    {
        AppDomain.CurrentDomain.AssemblyResolve += (sender, e) => {
            foreach (string dir in new[] { "Inkbound_Data/Managed", "BepInEx/plugins/InkboundAccess", "BepInEx/core" })
            {
                string path = Path.Combine(args[0], dir, new AssemblyName(e.Name).Name + ".dll");
                if (File.Exists(path)) return Assembly.LoadFrom(path);
            }
            return null;
        };
        try { Assembly.GetExecutingAssembly().GetType("EnemyReadoutChecks").GetMethod("Run").Invoke(null, null); }
        catch (Exception error) { Console.Error.WriteLine(error); Environment.ExitCode = 1; }
    }
}

internal static class EnemyReadoutChecks
{
    sealed class Library : AssetLibrary
    {
        public Library() : base(true) { }
        protected override AssetLibraryManifest CreateManifest() => new AssetLibraryManifest();
        protected override YamlTextResult LoadYamlTextOrBinary(AssetLibraryManifest.Entry entry) => throw new NotSupportedException();
    }
    const BindingFlags Members = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    static int checks;
    static void Check(bool value, string message) { if (!value) throw new Exception(message); checks++; }
    static void Set(object instance, string name, object value)
    {
        for (var type = instance.GetType(); type != null; type = type.BaseType)
        {
            var field = type.GetField(name, Members | BindingFlags.DeclaredOnly);
            if (field != null) { field.SetValue(instance, value); return; }
        }
        throw new Exception("Missing field " + name);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Run()
    {
        var strings = (Dictionary<string, object>)Json.Parse(File.ReadAllText("assets/locale/en-US/ui.json"));
        Message.LocalizationResolver = (table, key) => (string)strings[key];
        var assembly = typeof(Plugin).Assembly;
        var type = assembly.GetType("InkboundAccess.Combat.EnemyIntentReadout", true);
        var statusType = assembly.GetType("InkboundAccess.Combat.PreviewStatus", true);
        var statuses = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(statusType));
        Action<string, int> add = (name, amount) => {
            var value = Activator.CreateInstance(statusType, true); Set(value, "Name", name); Set(value, "Amount", amount); statuses.Add(value);
        };
        Func<int, string> effects = damage => (string)type.GetMethod("DescribeEffects", Members).Invoke(null, new object[] { damage, statuses });
        Func<bool, bool, string, string, string> format = (direct, hits, name, result) =>
            (string)type.GetMethod("Format", Members).Invoke(null, new object[] { direct, hits, name, result });
        Check(effects(12) == "12 damage", "Damage-only intent");
        Check(effects(0) == "", "No fabricated zero damage");
        add("Poison", 2);
        Check(effects(0) == "applies 2 Poison", "Status-only intent");
        Check(effects(12) == "12 damage\napplies 2 Poison", "Damage and application remain separate");
        add("Vulnerable", 1);
        Check(effects(12) == "12 damage\napplies 2 Poison and 1 Vulnerable", "Two applications share one applies");
        add("Burn", 3);
        Check(effects(0) == "applies 2 Poison, 1 Vulnerable, and 3 Burn", "Three effects use localized list punctuation");
        add("Hidden", 0);
        Check(!effects(0).Contains("Hidden"), "Zero additions are omitted");
        Check(format(true, true, "Alex", effects(12)) == "Attacking Alex: " + effects(12), "Direct attack names its actual player");
        Check(format(false, true, "Aura", effects(12)) == "Aura affecting you: " + effects(12), "Affected area names its shape");
        Check(format(false, false, "Line", null) == "Line", "Area outside player reads shape only");
        Check(format(true, false, "Alex", null) == "Attacking Alex", "Out-of-range direct target has no promised effects");
        BufferEntries(assembly);
        PreviewDefeat(assembly);
        CounterContext(assembly);
        var areaText = assembly.GetType("InkboundAccess.Combat.CursorZones", true).GetMethod("AttackAreaText", Members);
        Check((string)areaText.Invoke(null, new object[] { "Enemy", "Circle", "3 damage", false, false }) == "Cursor in Enemy's Circle",
            "Enemy-area cursor warning identifies the cursor without unspoken damage");
        Check((string)areaText.Invoke(null, new object[] { "Enemy", "Circle", "3 damage", false, true }) == "Enemy Circle 3 damage",
            "Character On/Off coverage never calls the character the cursor");
        Check((string)areaText.Invoke(null, new object[] { "Pool", "Circle", "3 damage", true, false }) == "Pool Circle 3 damage",
            "Ground-hazard cursor inspection retains damage");
        NativeApplications(type, assembly);
        Console.WriteLine("PASS: " + checks + " enemy readout checks");
    }
    static void BufferEntries(Assembly assembly)
    {
        var targetType = assembly.GetType("InkboundAccess.Combat.PreviewReadout+Target", true);
        var results = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(targetType));
        Action<int, string, string> add = (id, name, text) => {
            var result = Activator.CreateInstance(targetType, true);
            Set(result, "Id", id); Set(result, "Name", name); Set(result, "Result", text); results.Add(result);
        };
        var build = assembly.GetType("InkboundAccess.Combat.EnemyAttackReadout", true).GetMethod("Build", Members);
        Func<bool, string, string, string, string, string, string> entry = (direct, target, geometry, timing, name, description) =>
            (string)build.Invoke(null, new object[] { direct, target, results, geometry, timing, name, description });
        add(1, "hamada", "3 damage");
        Check(entry(true, "hamada", "Range: 49.5 meters", null, null, null) == "Attacking hamada: 3 damage",
            "Direct buffer drops range, routine timing and repeated target lists");
        Check(entry(true, "hamada", null, null, "Direct attack", null) == "Attacking hamada: 3 damage",
            "Generic attack name adds no heading");
        Check(entry(true, "hamada", null, null, null, "3 damage") == "Attacking hamada: 3 damage",
            "Native text identical to the result does not repeat damage");
        Check(entry(true, "hamada", null, null, null, "Direct attack") == "Attacking hamada: 3 damage",
            "Generic native text does not reintroduce a heading");
        Set(results[0], "Result", "3 damage\napplies 2 Poison and 1 Vulnerable");
        Check(entry(true, "hamada", null, null, null, null) == "Attacking hamada: 3 damage\napplies 2 Poison and 1 Vulnerable",
            "Buffer separates damage from aggregated statuses");
        results.Clear();
        add(1, "hamada", "6 damage\napplies 2 Poison"); add(2, "Alex", "6 damage\napplies 2 Poison");
        Check(entry(false, null, "Circle\nRadius: 3 meters", null, null, null)
            == "Circle\nhamada and Alex: 6 damage\napplies 2 Poison\nRadius: 3 meters", "Area groups equal effects and keeps dimensions");
        Check(entry(false, null, "Circle\nRadius: 3 meters", "Immediate", "Blast", "Additional native mechanics")
            .EndsWith("Radius: 3 meters\nImmediate\nBlast\nAdditional native mechanics"), "Exceptional timing and native mechanics remain last");
        Check(!entry(false, null, "Circle", null, "Circle", "Circle").EndsWith("\nCircle"), "Repeated name and native text are omitted");
        results.Clear();
        Check(entry(true, "hamada", null, null, null, null) == "Attacking hamada\nAffects no party members",
            "Direct target outside current coverage is not promised damage");
    }
    static void PreviewDefeat(Assembly assembly)
    {
        var before = new WorldState();
        var unit = new EntityHandle(99);
        var units = before.GetUnitCombatDB();
        units.RegisterEntity(unit);
        units.SetStat(unit, "nJj1wHLS", 1);
        units.SetStat(unit, "frNtAO1z", 1);
        units.SetInvulnerable(unit, true);
        var after = new WorldState(); before.CopyTo(after);
        var method = assembly.GetType("InkboundAccess.Combat.BindingPreview", true).GetMethod("NewlyDefeated", Members);
        Func<bool> defeated = () => (bool)method.Invoke(null,
            new object[] { unit, before.GetUnitCombatDBRo(), after.GetUnitCombatDBRo() });
        Check(!defeated(), "Unchanged immune unit at 1 HP is not lethal");
        units.SetInvulnerable(unit, false);
        Check(!defeated(), "Existing near-death unit is not a new kill or unrelated preview recipient");
        units.SetStat(unit, "nJj1wHLS", 20);
        Check(defeated(), "New native near-death transition remains a defeat prediction");
        after.GetUnitCombatDB().SetStat(unit, "nJj1wHLS", 0);
        Check(defeated(), "New zero HP outcome is lethal");
        after.GetUnitCombatDB().SetStat(unit, "nJj1wHLS", 8);
        Check(!defeated(), "Surviving target is not lethal");
        units.SetTeam(unit, Team.Enemy);
        units.SetInvulnerable(unit, true);
        units.SetStat(unit, "nJj1wHLS", 1);
        var player = new EntityHandle(100);
        units.RegisterEntity(player); units.SetTeam(player, Team.Friendly);
        before.GetWorldBoardDB().RegisterEntity(player);
        before.GetWorldBoardDB().RegisterEntity(unit);
        var info = new Data.TargetInfo();
        info.SetRangeMode(RangeMode.RadialDistance);
        Set(info, "teamAlignment", TeamAlignment.Opponent);
        info.SetRange(new ShinyShoe.Ares.Range(0, 10)); info.SetWidth(6);
        var coverage = assembly.GetType("InkboundAccess.Combat.BindingPreview", true).GetMethod("FindImmuneTargets", Members);
        var covered = (IEnumerable<EntityHandle>)coverage.Invoke(null,
            new object[] { player, info, FixedPointy.FixVec2.Zero, before });
        Check(new List<EntityHandle>(covered).Contains(unit), "Native area coverage includes an immune 1 HP enemy for inspection");
        Check(units.GetInvulnerable(unit) && units.GetIsNearDeath(unit), "Informational coverage never changes live immunity or near-death state");
        covered = (IEnumerable<EntityHandle>)coverage.Invoke(null,
            new object[] { player, info, new FixedPointy.FixVec2(100, 100), before });
        Check(new List<EntityHandle>(covered).Count == 0, "Unrelated immune enemies outside the aimed area are omitted");
    }

    sealed class ParameterContext : ShinyShoe.ILocalizationParameterContext
    {
        public string Last;
        public bool TryGetLocalizationParameterReplacementText(string parameter, out string value)
        { Last = parameter; value = parameter; return true; }
        public bool TryGetLocalizationParameterPluralAmount(string parameter, out int amount)
        { Last = parameter; amount = 4; return true; }
    }
    static void CounterContext(Assembly assembly)
    {
        var native = new ParameterContext();
        var context = (ShinyShoe.ILocalizationParameterContext)Activator.CreateInstance(
            assembly.GetType("InkboundAccess.Buffers.EnemyStatusContext", true), Members, null, new object[] { native }, null);
        context.TryGetLocalizationParameterReplacementText("action.6PwlkAGM.damage", out var text);
        Check(text == "action.6PwlkAGM.damage.context.attacker", "Counter description calculates damage against the inspecting player");
        context.TryGetLocalizationParameterPluralAmount("action.6PwlkAGM.damage", out var amount);
        Check(amount == 4 && native.Last.EndsWith(".context.attacker"), "Plural formatting uses the same damage context");
        context.TryGetLocalizationParameterReplacementText("action.poison.damage", out text);
        Check(text == "action.poison.damage", "Other native status damage keeps its original recipient context");
        context.TryGetLocalizationParameterReplacementText("action.6PwlkAGM.damage.context.attached", out text);
        Check(text.EndsWith(".context.attached"), "Explicit native damage context stays authoritative");
    }

    static T Node<T>(Data.ActionGraph graph) where T : Data.ActionNodeBase, new()
    {
        var node = new T(); node.graph = graph; graph.nodes.Add(node); node.UpdatePorts(); return node;
    }
    static void Connect(Node from, string output, Node to, string input) => from.GetPort(output).Connect(to.GetPort(input));
    static void NativeApplications(Type readout, Assembly assembly)
    {
        var world = new WorldState();
        var owner = new EntityHandle(20); var target = new EntityHandle(10);
        foreach (var unit in new[] { owner, target })
        {
            world.GetUnitCombatDB().RegisterEntity(unit);
            world.GetUnitCombatDB().SetTeam(unit, unit == owner ? Team.Enemy : Team.Friendly);
            world.GetStatusEffectDB().RegisterEntity(unit);
        }
        var status = new Data.StatusEffectData(); Set(status, "id", "fixture:poison"); Set(status, "maxStacks", 10);
        Set(status, "helperData", new Data.HelperData());
        var library = new Library();
        Set(library, "_dataIdToEntry", new Dictionary<string, AssetLibraryManifest.Entry> {
            { status.Guid, new AssetLibraryManifest.Entry { asset = status, dataId = status.Guid } }
        });
        var graph = new Data.ActionGraph();
        var entry = Node<ActionNodeEntry>(graph);
        var branch = Node<BoolFlowControlNode>(graph);
        var condition = Node<BoolConstantNode>(graph); Set(condition, "value", true);
        Connect(entry, "exit", branch, "enter"); Connect(condition, "output", branch, "input");
        var targeting = Node<ActionNodeTargeting>(graph);
        var amount = Node<IntegerConstantNode>(graph); Set(amount, "value", 2);
        var id = Node<StatusEffectIdConstantNode>(graph); Set(id, "value", status.Guid);
        var first = Node<AddStatusActionNode>(graph); var second = Node<AddStatusActionNode>(graph);
        Connect(branch, "exitTrue", first, "enter"); Connect(first, "exit", second, "enter");
        foreach (var node in new[] { first, second })
        {
            Connect(targeting, "targetEntityHandle", node, "unitEntityHandle");
            Connect(amount, "output", node, "amount"); Connect(id, "output", node, "statusId");
        }
        var action = new Data.ActionData(); Set(action, "actionGraph", graph);
        object wrapper = new Data.ActionDataWrapper(); Set(wrapper, "actionData", action); Set(wrapper, "teamAlignment", TeamAlignment.Opponent);
        var ability = new Data.AbilityData();
        Set(ability, "actionDataWrappers", new Data.GenericSerializedListData<Data.ActionDataWrapper>(new List<Data.ActionDataWrapper> { (Data.ActionDataWrapper)wrapper }));
        var intent = Activator.CreateInstance(assembly.GetType("InkboundAccess.Combat.IncomingThreats+Intent"), true);
        Set(intent, "Owner", owner); Set(intent, "Ability", ability);
        Func<IDictionary> collect = () => {
            var args = new object[] { intent, target, world, library, 0 };
            var result = (IDictionary)readout.GetMethod("Collect", Members).Invoke(null, args);
            Check((int)args[4] == 0, "Status graph does not invent damage");
            return result;
        };
        Func<int> stacks = () => { var value = collect()[status.Guid]; return (int)value.GetType().GetField("Amount", Members).GetValue(value); };
        Check(stacks() == 4,
            "Repeated native status nodes aggregate by status identity");
        Check(world.GetStatusEffectDBRo().GetNumStacks(target, status.Guid) == 0, "Inspection never applies a status to the world");
        Set(status, "maxStacks", 3);
        Check(stacks() == 3, "Stack limit caps combined applications");
        Set(status, "createNewInstanceOnAdd", true);
        Check(stacks() == 4, "Separate native instances retain their own stack limits");
        Set(status, "createNewInstanceOnAdd", false);
        Set(condition, "value", false);
        Check(collect().Count == 0, "Native conditional exit excludes unexecuted applications");
        Set(condition, "value", true);
        Set(status, "hideNotification", true);
        Check(collect().Count == 0, "Hidden application stays hidden");
        Set(status, "hideNotification", false);
        Set(wrapper, "teamAlignment", TeamAlignment.Friendly);
        Set(ability, "actionDataWrappers", new Data.GenericSerializedListData<Data.ActionDataWrapper>(new List<Data.ActionDataWrapper> { (Data.ActionDataWrapper)wrapper }));
        Check(collect().Count == 0, "Friendly-only wrapper cannot leak effects onto an opponent");
    }
}
