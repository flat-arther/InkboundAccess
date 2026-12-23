using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using InkboundAccess;
using InkboundAccess.Localization;
using ShinyShoe.Ares;
using ShinyShoe.Ares.WorldHandle;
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
        var strings = Directory.GetFiles("assets/locale/en-US", "*.json")
            .SelectMany(path => (Dictionary<string, object>)Json.Parse(File.ReadAllText(path)))
            .ToDictionary(pair => pair.Key, pair => pair.Value);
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
        Check((string)areaText.Invoke(null, new object[] { "Enemy", "Circle", "3 damage", false }) == "Cursor in Enemy's Circle",
            "Enemy-area cursor warning identifies the cursor without unspoken damage");
        Check((string)areaText.Invoke(null, new object[] { "Enemy", "Circle", "3 damage", true }) == "Enemy Circle 3 damage",
            "Character On/Off coverage never calls the character the cursor");
        Check((string)areaText.Invoke(null, new object[] { "Pool", "Circle", "3 damage", true }) == "Pool Circle 3 damage",
            "Concise zone inspection retains damage");
        NativeApplications(type, assembly);
        DirectAttackScaling(assembly);
        ChanceStatuses(assembly);
        PlayerHealthPolicy(assembly);
        NativePatches(assembly);
        Console.WriteLine("PASS: " + checks + " enemy readout checks");
    }
    sealed class DamageLibrary : AssetLibrary
    {
        public readonly Data.GlobalGameData Global = new Data.GlobalGameData();
        public readonly Data.RankBalanceMultipliers Rank = new Data.RankBalanceMultipliers();
        public readonly Data.RankBalanceMultipliers ChallengeRank = new Data.RankBalanceMultipliers();
        public readonly Data.ChallengeRunData Challenge = new Data.ChallengeRunData();
        public DamageLibrary() : base(true)
        {
            var counts = new Data.PlayerCountBalanceData();
            var entries = new List<Data.PlayerCountBalanceData.PlayerCountBalanceDataEntry>();
            var data = (Dictionary<string, object>)Json.Parse(File.ReadAllText(
                Directory.GetFiles("decompiled/assets/definitions/PlayerCountBalanceData", "PlayerCountBalanceData_Base_*.json")[0]));
            var fields = (Dictionary<string, object>)data["fields"];
            foreach (Dictionary<string, object> entry in (IEnumerable)fields["balanceAdjustmentData"])
            {
                var multipliers = (Dictionary<string, object>)entry["difficultyBalanceMultipliers"];
                var raw = (Dictionary<string, object>)multipliers["enemyDirectAttackMultiplier"];
                var balance = new Data.DifficultyBalanceMultipliers();
                balance.enemyDirectAttackMultiplier = new FixWrapper(
                    FixedPointy.Fix.Ratio(Convert.ToInt32(raw["fixedRaw"]), 4096));
                var count = new Data.PlayerCountBalanceData.PlayerCountBalanceDataEntry();
                Set(count, "playerCount", Convert.ToInt32(entry["playerCount"]));
                Set(count, "difficultyBalanceMultipliers", balance); entries.Add(count);
            }
            Set(counts, "balanceAdjustmentData", entries);
            var tier = new Data.DifficultyTierData();
            Set(tier, "playerCountBalanceData", counts); Set(tier, "rankBalanceMultipliers", Rank);
            var difficulty = new Data.DifficultyData();
            Set(difficulty, "difficultyLevelData", new List<Data.DifficultyTierData> { tier });
            Set(Global, "rankedDifficultyData", difficulty);
            Set(Global, "statTagData", new Data.StatTagData());
            Set(Global, "globalStatusDamageBonusesData", new Data.StatusDamageBonusesData());
            Set(Global, "healthOrbData", new Data.HealthOrbData());
            Set(Challenge, "id", "fixture:challenge"); Set(Challenge, "rankBalanceMultipliers", ChallengeRank);
            Initialize();
        }
        protected override AssetLibraryManifest CreateManifest() => new AssetLibraryManifest {
            entries = new List<AssetLibraryManifest.Entry> {
                new AssetLibraryManifest.Entry { name = "GlobalTuning/GlobalGameData", asset = Global,
                    classType = typeof(Data.GlobalGameData), className = typeof(Data.GlobalGameData).FullName,
                    assetID = new AssetID(11400000, "preview-global"), dataId = "preview-global" },
                new AssetLibraryManifest.Entry { name = "FixtureChallenge", asset = Challenge,
                    classType = typeof(Data.ChallengeRunData), className = typeof(Data.ChallengeRunData).FullName,
                    assetID = new AssetID(11400000, "preview-challenge"), dataId = Challenge.Guid }
            }
        };
        protected override YamlTextResult LoadYamlTextOrBinary(AssetLibraryManifest.Entry entry) => throw new NotSupportedException();
    }
    static void DirectAttackScaling(Assembly assembly)
    {
        var correct = assembly.GetType("InkboundAccess.Combat.EnemyDirectAttackPreview", true).GetMethod("Correct", Members);
        var native = typeof(DamageHelper).GetMethod("CalculateDirectAttackMultiplier", Members);
        var library = new DamageLibrary();
        var world = new WorldState(); var units = world.GetUnitCombatDB();
        var owner = new EntityHandle(20); var zone = new EntityHandle(99);
        units.RegisterEntity(owner); units.SetTeam(owner, Team.Enemy); units.SetCombatZoneEntityHandle(owner, zone);
        var ability = new Data.AbilityData(); var info = new Data.TargetInfo();
        info.SetRangeMode(RangeMode.DirectUnit); Set(ability, "targetInfo", info);
        var parameters = new DamageHelper.Params { ownerEntityHandle = owner, abilityData = ability,
            worldStateRo = world, assetLibrary = library };
        DamageBreakdown Native(DamageHelper.Params p) => (DamageBreakdown)native.Invoke(null,
            new object[] { p, library.Global, new DamageBreakdown { HasOwner = true }, units });
        DamageBreakdown Correct(DamageHelper.Params p, DamageBreakdown value)
        {
            var args = new object[] { p, library.Global, units, value };
            correct.Invoke(null, args); return (DamageBreakdown)args[3];
        }
        for (int count = 1; count <= 4; count++)
        {
            var player = new EntityHandle(count);
            units.RegisterEntity(player); units.SetTeam(player, Team.Friendly); units.SetCombatZoneEntityHandle(player, zone);
            var raw = Native(parameters);
            Check(raw.DirectAttackMultiplier == 100, "Native read-only estimate omits co-op scaling for " + count + " players");
            var fixedValue = Correct(parameters, raw);
            var simulation = parameters; simulation.worldState = world;
            var expected = Native(simulation);
            Check(fixedValue.DirectAttackMultiplier == expected.DirectAttackMultiplier
                && fixedValue.NumFriendlyPlayers == count, "Preview matches native simulation for " + count + " players");
            Check(fixedValue.DirectAttackMultiplier == new[] { 100, 130, 160, 200 }[count - 1],
                "Extracted player-count tuning supplies the expected multiplier");
            Check(Correct(simulation, expected).DirectAttackMultiplier == expected.DirectAttackMultiplier,
                "Actual resolution/simulation is not scaled twice");
        }
        var outsider = new EntityHandle(5); units.RegisterEntity(outsider); units.SetTeam(outsider, Team.Friendly);
        units.SetCombatZoneEntityHandle(outsider, new EntityHandle(100));
        Check(Correct(parameters, Native(parameters)).NumFriendlyPlayers == 4, "Other arenas do not increase the multiplier");
        world.GetWorldGenerationDB().SetRunDifficultyLevel(1234); world.GetWorldGenerationDB().SetIsRanked(true);
        library.Rank.DifficultyBalanceMultipliers.enemyDirectAttackMultiplier = new FixWrapper(0.8f);
        var ranked = Correct(parameters, Native(parameters));
        var actual = parameters; actual.worldState = world;
        Check(ranked.DirectAttackMultiplier == Native(actual).DirectAttackMultiplier && ranked.RunDifficultyLevel == 1234
            && ranked.IsRanked, "Rank scaling and context match native resolution");
        world.GetWorldGenerationDB().SetChallengeRunDataGuid(library.Challenge.Guid);
        library.ChallengeRank.DifficultyBalanceMultipliers.enemyDirectAttackMultiplier = new FixWrapper(0.7f);
        Check(Correct(parameters, Native(parameters)).DirectAttackMultiplier == Native(actual).DirectAttackMultiplier,
            "Challenge override matches native resolution");
        foreach (var mode in new[] { RangeMode.DirectUnitIgnoreRange, RangeMode.RadialDistance, RangeMode.ScaledRadialDistance })
        {
            info.SetRangeMode(mode);
            Check(Correct(parameters, Native(parameters)).DirectAttackMultiplier == Native(actual).DirectAttackMultiplier,
                "Preview preserves native mode eligibility: " + mode);
        }
        info.SetRangeMode(RangeMode.DirectUnit); units.SetTeam(owner, Team.Friendly);
        Check(Correct(parameters, Native(parameters)).DirectAttackMultiplier == 100, "Friendly ability previews stay unchanged");
        Check(units.GetNumFriendlyPlayersInCombatZone(zone) == 5, "Inspection never changes party membership");
    }
    static void ChanceStatuses(Assembly assembly)
    {
        var preview = assembly.GetType("InkboundAccess.Combat.ChanceStatusPreview", true);
        var world = new WorldState(); var source = new EntityHandle(1); var target = new EntityHandle(2);
        foreach (var unit in new[] { source, target })
        {
            world.GetUnitCombatDB().RegisterEntity(unit);
            world.GetUnitCombatDB().SetTeam(unit, unit == source ? Team.Friendly : Team.Enemy);
            world.GetStatusEffectDB().RegisterEntity(unit); world.GetAbilityDB().RegisterEntity(unit);
        }
        var parent = new Data.StatusEffectData(); Set(parent, "id", "fixture:chance-parent");
        var marked = new Data.StatusEffectData(); Set(marked, "id", "fixture:marked");
        Set(marked, "helperData", new Data.HelperData()); Set(marked, "maxStacks", 1);
        var graph = new Data.ActionGraph(); var entry = Node<ActionNodeEntry>(graph);
        var context = Node<ActionNodeStatusEffectParams>(graph);
        var branch = Node<BoolFlowControlNode>(graph); var enabled = Node<BoolConstantNode>(graph); Set(enabled, "value", true);
        var add = Node<AddStatusActionNode>(graph); var count = Node<IntegerConstantNode>(graph); Set(count, "value", 1);
        var statusId = Node<StatusEffectIdConstantNode>(graph); Set(statusId, "value", marked.Guid);
        Connect(entry, "exit", branch, "enter"); Connect(enabled, "output", branch, "input");
        Connect(branch, "exitTrue", add, "enter"); Connect(context, "contextTargetEntityHandle", add, "unitEntityHandle");
        Connect(context, "statusSourceEntityHandle", add, "sourceUnitEntityHandle");
        Connect(count, "output", add, "amount"); Connect(statusId, "output", add, "statusId");
        var action = new Data.ActionData(); Set(action, "id", "fixture:apply-marked"); Set(action, "actionGraph", graph);
        var proc = new Data.StatusEffectData.ProcEffect(); Set(proc, "chanceToProc", 30); Set(proc, "procType", ProcType.OnHitting);
        Set(proc, "actionDataList", new List<Data.ActionData> { action });
        var state = new StatusEffectState(parent.Guid, 1, 0, EntityHandle.InvalidEntity,
            ShinyShoe.Ares.WorldHandle.Handle<StatusEffect>.Invalid, source, false, false, 0, false, false, false, false);
        state.SetContextTargetUnit(target);
        var library = new Library();
        Set(library, "_dataIdToEntry", new Dictionary<string, AssetLibraryManifest.Entry> {
            { marked.Guid, new AssetLibraryManifest.Entry { asset = marked, dataId = marked.Guid } }
        });
        var engine = new WorldEngine(ShinyShoe.OfflineType.OfflineMode, null, true);
        var read = preview.GetMethod("Read", Members);
        IList Observe(bool rolled, bool combatPreview = true)
        {
            preview.GetMethod("Begin", Members).Invoke(null, new object[] { world });
            preview.GetMethod("Observe", Members).Invoke(null, new object[] { source, parent, ProcType.OnHitting,
                proc, 0, state, new List<Data.ActionTagData>(), null, null, null, world, library,
                combatPreview ? engine : new WorldEngine(ShinyShoe.OfflineType.OfflineMode, null, false), null, false, rolled });
            return (IList)read.Invoke(null, new object[] { world });
        }
        var expectedRng = new RNG(0); world.GetRNG().CopyTo(expectedRng);
        Check(Observe(false).Count == 1, "Failed random roll still reports the eligible Marked chance");
        var first = Observe(true);
        Check(first.Count == 1, "Successful roll reports the same candidate count");
        var effect = first[0].GetType().GetField("Effect", Members).GetValue(first[0]);
        Check((int)effect.GetType().GetField("Chance", Members).GetValue(effect) == 30, "Readout uses the native 30 percent chance");
        Check(world.GetStatusEffectDBRo().GetNumStacks(target, marked.Guid) == 0, "Chance inspection never applies a status");
        Check(world.GetRNG().Range(0, 100000) == expectedRng.Range(0, 100000), "Chance inspection does not consume world RNG");
        Check(Observe(false, false).Count == 0, "Actual gameplay never collects speculative chances");
        Set(proc, "disallowDuringCombatPreview", true);
        Check(Observe(false).Count == 0, "Native preview exclusion remains enforced");
        Set(proc, "disallowDuringCombatPreview", false); Set(enabled, "value", false);
        Check(Observe(false).Count == 0, "Conditional action branch excludes an ineligible status");
        Set(enabled, "value", true); Set(marked, "hideNotification", true);
        Check(Observe(false).Count == 0, "Hidden status stays hidden in chance readouts");
        Set(marked, "hideNotification", false); Set(proc, "chanceToProc", 0);
        Check(Observe(false).Count == 0, "Zero-chance effects are omitted");
        Set(proc, "chanceToProc", 100);
        Check(Observe(true).Count == 0, "Guaranteed status retains ordinary prediction handling");
        Set(proc, "chanceToProc", 30); world.GetUnitCombatDB().SetInvulnerable(target, true);
        Check(Observe(false).Count == 0, "Invulnerable enemy does not expose a status prediction");
        var buffers = assembly.GetType("InkboundAccess.Buffers.GameBufferSources", true);
        var overview = (IReadOnlyList<string>)buffers.GetMethod("EnemyOverview", Members).Invoke(null,
            new object[] { target, world, "Secret attack stats" });
        Check(overview.Count == 1 && overview[0] == "invulnerable", "Invulnerable buffer omits health and attack stats");
        var health = new List<string>();
        buffers.GetMethod("AddHealth", Members).Invoke(null, new object[] { target, world, health, true });
        Check(health.Count == 1 && health[0] == "invulnerable", "Invulnerable health helper omits numbers and shielding");
        var compactIntent = assembly.GetType("InkboundAccess.Combat.EnemyIntentReadout", true)
            .GetMethod("Read", Members).Invoke(null, new object[] { target, world });
        Check(compactIntent == null, "Compact intent does not repeat invulnerability after health");
        var changes = new WorldStateChanges();
        var actionState = ActionState.CreateCollectDamageForStatusEffect(source, source, state, parent, action,
            DamagePreviewType.StatusEffectState);
        var randomGain = new WorldStateChangeUnitAddStatusEffectStacks(target, source, Team.Enemy, true,
            new Handle<StatusEffect>(1), marked, 1, 1);
        var ordinaryGain = new WorldStateChangeUnitAddStatusEffectStacks(target, source, Team.Enemy, true,
            new Handle<StatusEffect>(1), marked, 1, 1);
        changes.Add(new WorldStateChangeUnitStatusEffectAction(source, target, parent, ProcType.OnHitting, false, proc));
        changes.Add(new WorldStateChangeActionBegin(action, actionState)); changes.Add(randomGain);
        changes.Add(new WorldStateChangeActionEnd(action));
        changes.Add(new WorldStateChangeUnitFinishStatusEffectAction(source, source, Team.Friendly, parent, false,
            StatusEffectProcPauseType.None));
        changes.Add(new WorldStateChangeActionBegin(action, actionState)); changes.Add(ordinaryGain);
        changes.Add(new WorldStateChangeActionEnd(action));
        var random = (IDictionary)preview.GetMethod("RandomChanges", Members).Invoke(null, new object[] { changes });
        Check(random.Contains(randomGain) && (int)random[randomGain] == 30, "Rolled status delta retains its proc chance");
        Check(!random.Contains(ordinaryGain), "Same-status guaranteed delta is not mislabeled after proc completion");
        var triggered = (IList)assembly.GetType("InkboundAccess.Combat.TriggeredEffects", true).GetMethod("Statuses", Members)
            .Invoke(null, new object[] { world, world, changes, target });
        Check(triggered.Count == 2, "Chance and guaranteed applications from the same source remain distinct");
        Check((int)triggered[0].GetType().GetField("Chance", Members).GetValue(triggered[0]) == 30
            && (int)triggered[1].GetType().GetField("Chance", Members).GetValue(triggered[1]) == 100,
            "Incoming and retaliation status sources retain their individual chance rates");
        preview.GetMethod("EndAbility", Members).Invoke(null, null);
    }

    static void PlayerHealthPolicy(Assembly assembly)
    {
        var world = new WorldState(); var units = world.GetUnitCombatDB();
        var local = new EntityHandle(1); var teammate = new EntityHandle(2);
        var stranger = new EntityHandle(3); var summon = new EntityHandle(4); var enemy = new EntityHandle(5);
        foreach (var unit in new[] { local, teammate, stranger, summon, enemy })
        {
            units.RegisterEntity(unit); units.SetTeam(unit, unit == enemy ? Team.Enemy : Team.Friendly);
        }
        units.SetPlayerIdCharacterId(local, "local", "local-character");
        units.SetPlayerIdCharacterId(teammate, "teammate", "teammate-character");
        units.SetPlayerIdCharacterId(stranger, "stranger", "stranger-character");
        var policy = assembly.GetType("InkboundAccess.Buffers.GameBufferSources", true).GetMethod("UsePercentHealth", Members);
        bool Percent(EntityHandle unit) => (bool)policy.Invoke(null, new object[] { unit, local, world });
        Check(!Percent(local), "Local player's current and preview HP stay exact");
        Check(Percent(teammate), "Other loaded player's current and preview HP use percentages");
        Check(Percent(stranger), "Other players use percentages outside the party too");
        Check(!Percent(summon), "Friendly non-player unit does not inherit the player percentage rule");
        Check(!Percent(enemy), "Enemy health stays exact");
        Check(!Percent(new EntityHandle(999)), "Missing unit is not classified as another player");
    }

    static void NativePatches(Assembly assembly)
    {
        foreach (string name in new[] { "EnemyDirectAttackPreview", "ChanceStatusPreview" })
        {
            var type = assembly.GetType("InkboundAccess.Combat." + name, true);
            foreach (var patch in type.GetMethods(Members))
            {
                var attributes = CustomAttributeData.GetCustomAttributes(patch);
                bool patched = false;
                foreach (var attribute in attributes)
                    if (attribute.AttributeType.FullName == "HarmonyLib.HarmonyPrefix"
                        || attribute.AttributeType.FullName == "HarmonyLib.HarmonyPostfix"
                        || attribute.AttributeType.FullName == "HarmonyLib.HarmonyFinalizer") patched = true;
                if (!patched) continue;
                Type targetType = null; string methodName = null;
                foreach (var attribute in CustomAttributeData.GetCustomAttributes(type))
                    ReadTarget(attribute, ref targetType, ref methodName);
                foreach (var attribute in attributes) ReadTarget(attribute, ref targetType, ref methodName);
                var targets = new List<MethodInfo>();
                foreach (var method in targetType.GetMethods(Members | BindingFlags.DeclaredOnly))
                    if (method.Name == methodName) targets.Add(method);
                Check(targets.Count == 1, "Unique declared native target: " + name + "." + patch.Name);
                var target = targets[0];
                foreach (var parameter in patch.GetParameters())
                {
                    if (parameter.Name == "__state") continue;
                    var parameterType = parameter.ParameterType;
                    if (parameterType.IsByRef) parameterType = parameterType.GetElementType();
                    if (parameter.Name == "__result")
                        Check(parameterType == target.ReturnType, "Correct native result injection: " + name + "." + patch.Name);
                    else
                    {
                        ParameterInfo match = null;
                        foreach (var native in target.GetParameters()) if (native.Name == parameter.Name) match = native;
                        Check(match != null && match.ParameterType == parameterType,
                            "Correct native argument injection: " + name + "." + patch.Name + ":" + parameter.Name);
                    }
                }
            }
        }
    }
    static void ReadTarget(CustomAttributeData attribute, ref Type type, ref string method)
    {
        if (attribute.AttributeType.FullName != "HarmonyLib.HarmonyPatch") return;
        foreach (var arg in attribute.ConstructorArguments)
        {
            if (arg.Value is Type targetType) type = targetType;
            if (arg.Value is string targetMethod) method = targetMethod;
        }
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
        var method = assembly.GetType("InkboundAccess.Combat.BindingSimulation", true).GetMethod("NewlyDefeated", Members);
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
            new object[] { player, info, FixedPointy.FixVec2.Zero, before, new Library() });
        Check(new List<EntityHandle>(covered).Contains(unit), "Native area coverage includes an immune 1 HP enemy for inspection");
        Check(units.GetInvulnerable(unit) && units.GetIsNearDeath(unit), "Informational coverage never changes live immunity or near-death state");
        covered = (IEnumerable<EntityHandle>)coverage.Invoke(null,
            new object[] { player, info, new FixedPointy.FixVec2(100, 100), before, new Library() });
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
