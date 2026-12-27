using System;
using System.Collections.Generic;
using System.Collections;
using System.Linq;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using FixedPointy;
using ShinyShoe.Ares;
using ShinyShoe.Ares.WorldHandle;
using ShinyShoe.SharedDataLoader;
using Data = ShinyShoe.Ares.SharedSOs;

// Exercise the installed mod against the actual native world/resolver without starting Unity.
internal static class TelegraphChecks
{
    sealed class Library : AssetLibrary
    {
        internal Library(Data.AbilityData ability) : base(true)
        {
            typeof(AssetLibrary).GetField("_dataIdToEntry", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(this, new Dictionary<string, AssetLibraryManifest.Entry>
                { { "test", new AssetLibraryManifest.Entry { asset = ability } } });
        }
        protected override AssetLibraryManifest CreateManifest() => throw new NotSupportedException();
        protected override YamlTextResult LoadYamlTextOrBinary(AssetLibraryManifest.Entry entry) => throw new NotSupportedException();
        internal void Add(string key, Data.BaseData data)
        {
            var entries = (Dictionary<string, AssetLibraryManifest.Entry>)typeof(AssetLibrary)
                .GetField("_dataIdToEntry", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(this);
            entries.Add(key, new AssetLibraryManifest.Entry { asset = data });
        }
    }
    static int checks;
    static MethodInfo tryShape;
    const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static void Set(object obj, string field, object value) => obj.GetType().GetField(field, Members).SetValue(obj, value);
    static Fix F(double n) => Fix.Ratio((int)(n * 1000), 1000);
    static FixVec2 V(double x, double y) => new FixVec2(F(x), F(y));
    static void Check(bool ok, string label)
    { if (!ok) throw new Exception(label); checks++; }
    static void Near(double expected, double actual, string label)
    { Check(Math.Abs(expected - actual) < .002, label + ": " + actual); }
    static double Coordinate(object shape, string field, string axis)
    {
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var point = shape.GetType().GetField(field, fields).GetValue(shape);
        return (double)point.GetType().GetField(axis, fields).GetValue(point);
    }
    static object Shape(WorldState world, EntityHandle owner, Data.TargetInfo info, FixVec2 target)
    {
        object[] args = { world, owner, info, target, null };
        Check((bool)tryShape.Invoke(null, args), "Shape resolves: " + info.GetRangeMode());
        return args[4];
    }
    static void Add(WorldState world, EntityHandle id, double x, double y, Team team)
    {
        world.GetWorldBoardDB().RegisterEntity(id);
        world.GetWorldBoardDB().SetEntityPosition(id, V(x, y));
        world.GetUnitCombatDB().RegisterEntity(id);
        world.GetUnitCombatDB().SetTeam(id, team);
        world.GetUnitCombatDB().SetStat(id, "nJj1wHLS", 100);
        world.GetUnitCombatDB().SetTargetingRadius(id, F(.5));
    }
    public static void Main(string[] args)
    {
        AppDomain.CurrentDomain.AssemblyResolve += (sender, e) =>
        {
            string name = new AssemblyName(e.Name).Name + ".dll";
            foreach (string dir in new[] { "Inkbound_Data/Managed", "BepInEx/plugins/InkboundAccess", "BepInEx/core" })
            {
                string path = Path.Combine(args[0], dir, name);
                if (File.Exists(path)) return Assembly.LoadFrom(path);
            }
            return null;
        };
        try { Run(); }
        catch (Exception e) { Console.Error.WriteLine(e); Environment.ExitCode = 1; }
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Run()
    {
        var mod = Assembly.Load("InkboundAccess");
        tryShape = mod.GetType("InkboundAccess.Exploration.TelegraphBoundary", true)
            .GetMethod("TryShape", BindingFlags.NonPublic | BindingFlags.Static);
        var world = new WorldState();
        var owner = new EntityHandle(1);
        var blocker = new EntityHandle(2);
        var arena = new EntityHandle(3);
        Add(world, owner, 0, 0, Team.Enemy);
        Add(world, blocker, 5, 0, Team.Friendly);
        world.GetWorldBoardDB().RegisterEntity(arena);
        world.GetCombatZoneDB().RegisterEntity(arena);
        // Native registration is public; set the arena's test-only phase and radius by reflection.
        var zone = typeof(CombatZoneDB).GetMethod("GetCombatZoneFromEntityHandle", BindingFlags.NonPublic | BindingFlags.Instance)
            .Invoke(world.GetCombatZoneDB(), new object[] { arena, true });
        typeof(CombatZone).GetField("fenceRadius", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(zone, F(10));
        var turns = (TurnPhaseStateMachine)((CombatZone)zone).GetCombatState().GetTurnPhaseStateMachineRo();
        turns.SetState(TurnPhase.PlayerTurn, 0);
        var info = new Data.TargetInfo(new ShinyShoe.Ares.Range(F(1), F(12)), RangeMode.RuhnstoneStraightLineTargetLimit,
            F(1.3), TeamAlignment.Friendly | TeamAlignment.Opponent, Fix.Zero, Fix.Zero, null, null, null, false);
        var shape = Shape(world, owner, info, V(12, 0));
        Near(1, Coordinate(shape, "Center", "X"), "Charge minimum");
        Near(4.5, Coordinate(shape, "End", "X"), "Charge stops at target edge");
        world.GetWorldBoardDB().SetEntityPosition(blocker, V(5, 3));
        shape = Shape(world, owner, info, V(12, 0));
        Near(10, Coordinate(shape, "End", "X"), "Charge stops at fence without blocker");
        world.GetWorldBoardDB().SetEntityPosition(blocker, V(0, 6));
        shape = Shape(world, owner, info, V(0, 12));
        Near(5.5, Coordinate(shape, "End", "Z"), "Retargeted charge stops at target");
        Near(0, Coordinate(shape, "End", "X"), "Retargeted charge direction");
        world.GetUnitCombatDB().SetInvulnerable(blocker, true);
        shape = Shape(world, owner, info, V(0, 12));
        Near(10, Coordinate(shape, "End", "Z"), "Invulnerable unit does not block");
        info.SetRangeMode(RangeMode.StraightLine);
        shape = Shape(world, owner, info, V(12, 0));
        Near(12, Coordinate(shape, "End", "X"), "Ordinary line retains full range");
        info.SetRangeMode(RangeMode.Cone);
        info.SetWidth(F(360));
        Shape(world, owner, info, V(12, 0));
        // Bomb spawn metadata: an actual regular intent with presentation None remains readable.
        var ability = new Data.AbilityData();
        typeof(Data.AbilityData).GetField("targetInfo", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(ability, info);
        var library = new Library(ability);
        world.GetUnitCombatDB().SetInvulnerable(blocker, false);
        world.GetAIActionIntentDB().RegisterEntity(owner);
        var getIntent = mod.GetType("InkboundAccess.Combat.IncomingThreats", true)
            .GetMethod("GetIntent", BindingFlags.NonPublic | BindingFlags.Static);
        foreach (var presentation in new[] { AIActionIntentType.None, AIActionIntentType.AlwaysOn, AIActionIntentType.ShowOnHover })
        {
            world.GetAIActionIntentDB().SetIntent(owner, AIActionTimingType.OnNextTurn,
                AIActionIntentTargetOnHitBehavior.Fixed, presentation, "test", V(12, 0), true, false);
            Check(getIntent.Invoke(null, new object[] { owner, world, library, blocker, false }) != null,
                "Regular intent available: " + presentation);
        }
        world.GetUnitCombatDB().SetIsDespawned(owner, true);
        Check(getIntent.Invoke(null, new object[] { owner, world, library, blocker, false }) == null,
            "Despawned source stays excluded");
        world.GetUnitCombatDB().SetIsDespawned(owner, false);
        world.GetUnitCombatDB().SetCombatZoneEntityHandle(owner, arena);
        world.GetUnitCombatDB().SetCombatZoneEntityHandle(blocker, arena);
        world.GetStatusEffectDB().RegisterEntity(owner);
        world.GetStatusEffectDB().RegisterEntity(blocker);
        TeamChecks(mod, world, owner, blocker, ability, info);
        AuraChecks(mod, world, owner, blocker, arena, library);
        SpawnChecks(mod, world, blocker, arena, library);
        TriggerChecks(mod, world, owner, blocker);
        CursorFootprintChecks(mod);
        ChargePrecisionChecks(mod);
        GroundPoolChecks(mod);
        MovementRangeChecks(mod, world, blocker, arena);
        BearingChecks(mod);
        ShapeWordingChecks(mod);
        DamageBandChecks(mod, world, owner, blocker);
        Console.WriteLine("PASS: " + checks + " installed telegraph/native-world checks.");
    }

    // Binding aim previews: fixed sizes, cursor-following "up to" lengths, placement anchors and follow-ups.
    static void ShapeWordingChecks(Assembly mod)
    {
        var resolver = mod.GetType("InkboundAccess.Localization.Message").GetProperty("LocalizationResolver");
        var previous = resolver.GetValue(null);
        var locale = new Dictionary<string, object>();
        foreach (var file in Directory.GetFiles("assets/locale/en-US", "*.json"))
            foreach (var pair in (Dictionary<string, object>)mod.GetType("InkboundAccess.Json").GetMethod("Parse")
                .Invoke(null, new object[] { File.ReadAllText(file) }))
                locale.Add(pair.Key, pair.Value);
        resolver.SetValue(null, new Func<string, string, string>((table, key) => (string)locale[key]));
        try
        {
            var targeting = mod.GetType("InkboundAccess.Combat.ZoneShapeText").GetMethod("Targeting", BindingFlags.Static | BindingFlags.NonPublic);
            var shapeFor = mod.GetType("InkboundAccess.Combat.BindingPreview").GetMethod("ShapeForOwner", BindingFlags.Static | BindingFlags.NonPublic);
            Func<RangeMode, double, double, double, Data.TargetInfo> info = (mode, min, max, width) => new Data.TargetInfo(
                new ShinyShoe.Ares.Range(F(min), F(max)), mode, F(width), TeamAlignment.Opponent, Fix.Zero, Fix.Zero, null, null, null, false);
            Func<Data.TargetInfo, bool, bool, string> read = (target, own, followUp) => (string)targeting.Invoke(null,
                new object[] { target, 0, true, null, default(EntityHandle), default(FixVec2), own, followUp });
            Action<string, string, string> expect = (actual, expected, label) => Check(actual == expected, label + ": " + actual);
            expect(read(info(RangeMode.StraightLine, 0, 3, 1.5), true, false), "Line from you toward cursor, 3 meters long, 1.5 wide", "Fixed line");
            expect(read(info(RangeMode.StraightLine, 2, 6, 1.5), true, false), "Line from you toward cursor, 4 meters long, 1.5 wide\nStarts 2 meters from you", "Fixed line gap");
            expect(read(info(RangeMode.StraightLineVariableRange, 0, 8, 1.5), true, false), "Line from you to cursor, up to 8 meters, 1.5 wide", "Variable line");
            expect(read(info(RangeMode.StraightLineVariableRange, 2, 8, 1.5), true, false), "Line to cursor, up to 8 meters from you, 1.5 wide\nStarts 2 meters from you", "Variable line minimum");
            expect(read(info(RangeMode.SkillShot, 0, 3.2, 1.5), true, false), "Projectile from you toward cursor, 3.2 meters, 1.5 wide\nHits first unit", "Projectile");
            expect(read(info(RangeMode.SecondarySkillshot, 0, 6.2, 1.5), true, true), "Projectile 6.2 meters, 1.5 wide\nHits first unit", "Follow-up projectile");
            expect(read(info(RangeMode.SecondaryStraightLine, 0, 7, 2), true, false), "Line from cursor away from you, 7 meters long, 2 wide", "Own follow-on line");
            expect(read(info(RangeMode.SecondaryStraightLine, 0, 7, 2), false, false), "Line past target, 7 meters, 2 wide", "Enemy follow-on line");
            expect(read(info(RangeMode.RadialDistance, 0, 6.5, 4), true, false), "Circle around cursor, radius 2 meters\nWithin 6.5 meters of you", "Placed circle");
            expect(read(info(RangeMode.RadialDistance, 0, 6.5, 4), false, false), "Circle radius 2 meters\nWithin 6.5 meters of caster", "Enemy placed circle");
            expect(read(info(RangeMode.RadialDistance, 0, 99, 8), true, true), "Circle radius 4 meters", "Follow-up circle omits placement");
            expect(read(info(RangeMode.Cone, 2, 6, 90), true, false), "Cone from you toward cursor, 90 degrees, 6 meters\nStarts 2 meters from you", "Cone gap");
            expect(read(info(RangeMode.ScaledRadialDistance, 0, 0, 5), true, false), "Banded circle around you, 5 meters\nDamage bands at 2.5 meters\nStronger up close",
                "Caster-centered banded circle");
            expect(read(info(RangeMode.ScaledRadialDistance, 0, 0, 5), true, true), "Banded circle radius 5 meters\nDamage bands at 2.5 meters\nStronger up close",
                "Follow-up banded circle omits placement");
            var bounce = info(RangeMode.Bounce_PlayerOnly, 0, 5, 0.8);
            Set(bounce, "numBounces", 3);
            string bounced = (string)shapeFor.Invoke(null, new object[] { bounce, 0, null, default(EntityHandle), default(FixVec2), true, false });
            Check(bounced.StartsWith("Bouncing projectile from you toward cursor, 5 meters\nUp to 3 bounces within "), "Bounce: " + bounced);
            var spread = info(RangeMode.Spread_PlayerOnly, 0, 5, 0.8);
            Set(spread, "numBounces", 2);
            string spreading = (string)shapeFor.Invoke(null, new object[] { spread, 0, null, default(EntityHandle), default(FixVec2), true, false });
            Check(spreading.StartsWith("Spreading projectile from you toward cursor, 5 meters\nSpreads 2 times within "), "Spread: " + spreading);
            string select = (string)shapeFor.Invoke(null, new object[] { info(RangeMode.SelectUnit, 0, 12, 1), 0, null, default(EntityHandle), default(FixVec2), true, false });
            expect(select, "Select enemy, within 12 meters of you", "Unit selection range anchor");
        }
        finally { resolver.SetValue(null, previous); }
    }

    static void DamageBandChecks(Assembly mod, WorldState world, EntityHandle owner, EntityHandle player)
    {
        var info = new Data.TargetInfo(new ShinyShoe.Ares.Range(F(0), F(5)), RangeMode.ScaledRadialDistance,
            F(6), TeamAlignment.Opponent, Fix.Zero, Fix.Zero, null, null, null, false);
        Set(info, "numSegments", 3);
        var ability = new Data.AbilityData();
        Set(ability, "targetInfo", info);
        var intent = Activator.CreateInstance(mod.GetType("InkboundAccess.Combat.IncomingThreats+Intent"), true);
        Set(intent, "Ability", ability);
        var type = mod.GetType("InkboundAccess.Combat.ThreatZones");
        var threat = Activator.CreateInstance(type.GetNestedType("Zone", BindingFlags.NonPublic), true);
        Set(threat, "Intent", intent);
        Set(threat, "Owner", owner);
        var damageBand = type.GetMethod("DamageBand", BindingFlags.Static | BindingFlags.NonPublic);
        var addLayers = type.GetMethod("AddDamageBandLayers", BindingFlags.Static | BindingFlags.NonPublic);

        int At(double distance) => (int)damageBand.Invoke(null, new object[] { threat, world, player,
            world.GetWorldBoardDBRo().GetEntityPosition(owner) + V(distance, 0) });
        void CheckDepth(string label, params double[] distances)
        {
            var caster = world.GetWorldBoardDBRo().GetEntityPosition(owner);
            var footprint = Shape(world, owner, info, caster + V(3, 0));
            var fieldType = mod.GetType("InkboundAccess.Exploration.HazardField");
            var field = Activator.CreateInstance(fieldType, true);
            var shapes = (IList)fieldType.GetField("Shapes", Members).GetValue(field);
            shapes.Add(footprint);
            addLayers.Invoke(null, new object[] { threat, world, player, footprint, shapes });
            var pointType = footprint.GetType().GetField("Center", Members).FieldType;
            foreach (double distance in distances)
            {
                var point = Activator.CreateInstance(pointType, Members, null,
                    new object[] { (double)caster.X.ToFloat() + distance, (double)caster.Y.ToFloat() }, null);
                int depth = (int)fieldType.GetMethod("Count", Members).Invoke(field, new[] { point });
                Check(depth == (distance < -3 ? 0 : 4 - At(distance)), label + " at " + distance);
            }
        }
        world.GetUnitCombatDB().SetTargetingRadius(player, F(.5));
        Check(At(0) == 1 && At(2.49) == 1 && At(2.51) == 2 && At(4.51) == 3,
            "Equal bands use the caster as origin, including the player's targeting radius");
        CheckDepth("Equal-band guidance depth", 2.49, 2.51, 4.51, -3.1);
        Set(info, "useCustomSegments", true);
        Set(info, "customSegments", new List<int> { 25, 75 });
        Check(At(1.99) == 1 && At(2.01) == 2 && At(4.99) == 2 && At(5.01) == 3,
            "Custom bands use the native percentage boundaries");
        CheckDepth("Custom-band guidance depth", 1.99, 2.01, 4.99, 5.01, -3.1);
        Set(info, "scaledMaxMultiplier", new FixWrapper(.25f));
        Check(At(.99) == 1 && At(1.01) == 2 && At(3.99) == 2 && At(4.01) == 3,
            "Reversed scaling uses the other edge of the character's footprint");
        CheckDepth("Reversed-band guidance depth", .99, 1.01, 3.99, 4.01, -3.1);
        info.SetRangeMode(RangeMode.RadialDistance);
        Check(At(1) == 0, "Ordinary circles have no damage bands");
    }

    static void BearingChecks(Assembly mod)
    {
        var message = mod.GetType("InkboundAccess.Localization.Message");
        var resolver = message.GetProperty("LocalizationResolver");
        var previous = resolver.GetValue(null);
        var locale = new Dictionary<string, object>();
        foreach (var file in Directory.GetFiles("assets/locale/en-US", "*.json"))
            foreach (var pair in (Dictionary<string, object>)mod.GetType("InkboundAccess.Json").GetMethod("Parse")
                .Invoke(null, new object[] { File.ReadAllText(file) }))
                locale.Add(pair.Key, pair.Value);
        resolver.SetValue(null, new Func<string, string, string>((table, key) => (string)locale[key]));
        try
        {
            var type = mod.GetType("InkboundAccess.Exploration.HazardShape");
            var shape = Activator.CreateInstance(type, true);
            var kind = type.GetField("Kind", Members);
            kind.SetValue(shape, Enum.Parse(kind.FieldType, "Rectangle"));
            var pointType = type.GetField("Center", Members).FieldType;
            Func<double, double, object> point = (x, z) => Activator.CreateInstance(pointType, Members, null, new object[] { x, z }, null);
            Set(shape, "Center", point(0, 0)); Set(shape, "Width", 2d);
            var describe = mod.GetType("InkboundAccess.Combat.ZoneShapeText").GetMethod("Describe", BindingFlags.Static | BindingFlags.NonPublic);
            string[] directions = { "north", "northeast", "east", "southeast", "south", "southwest", "west", "northwest" };
            for (int i = 0; i < directions.Length; i++)
            {
                double angle = i * Math.PI / 4;
                Set(shape, "End", point(8 * Math.Sin(angle), 8 * Math.Cos(angle)));
                string text = (string)describe.Invoke(null, new object[] { shape, null, false, true });
                Check(text.EndsWith("\n" + locale["scanner.direction." + directions[i]] + " " + (i * 45) + " degrees"),
                    "Direct compass bearing without Facing: " + text);
            }
            kind.SetValue(shape, Enum.Parse(kind.FieldType, "Circle")); Set(shape, "Outer", 3d);
            string circle = (string)describe.Invoke(null, new object[] { shape, null, true, true });
            Check(!circle.Contains("degrees") && !circle.Contains("Facing"), "Aura omits directional bearing");
            var dimensions = describe.DeclaringType.GetMethod("Dimensions", BindingFlags.Static | BindingFlags.NonPublic);
            Check(circle == "Aura 3 meters", "Full aura description retains its shape name");
            Check((string)dimensions.Invoke(null, new object[] { shape, null, true }) == "Radius 3 meters",
                "Scanner aura dimensions omit the shape name");
            var resolvedName = describe.DeclaringType.GetMethod("ResolvedName", BindingFlags.Static | BindingFlags.NonPublic);
            kind.SetValue(shape, Enum.Parse(kind.FieldType, "Ring"));
            foreach (int inner in new[] { 0, 1 })
            {
                var pool = new Data.TargetInfo(new ShinyShoe.Ares.Range(F(inner), F(3)), RangeMode.DirectUnit,
                    Fix.Zero, TeamAlignment.Opponent, Fix.Zero, Fix.Zero, null, null, null, false);
                Set(shape, "Inner", (double)inner);
                string expectedName = inner == 0 ? "Circle" : "Ring";
                string expectedDescription = inner == 0 ? "Circle radius 3 meters" : "Ring 1 to 3 meters from center";
                Check((string)resolvedName.Invoke(null, new object[] { shape, pool, false }) == expectedName,
                    "Pool label uses the resolved footprint");
                Check((string)describe.Invoke(null, new object[] { shape, pool, false, true }) == expectedDescription,
                    "Pool details state the shape and radius");
            }
            var blightInfo = new Data.TargetInfo(new ShinyShoe.Ares.Range(F(0), F(0)), RangeMode.DynamicTorus,
                Fix.Zero, TeamAlignment.Opponent, Fix.Zero, Fix.Zero, null, null, null, false);
            Set(shape, "Outer", 11d);
            foreach (int inner in new[] { 11, 9, 0, 15 })
            {
                Set(shape, "Inner", (double)inner);
                string expected = inner + " to 11 meters from center";
                Check((string)dimensions.Invoke(null, new object[] { shape, blightInfo, true }) == expected,
                    "Blight dimensions report both native radii");
                Check((string)describe.Invoke(null, new object[] { shape, blightInfo, false, true }) == "Ring " + expected,
                    "Blight details preserve the ring shape");
            }
            Set(shape, "Inner", 0d);
            kind.SetValue(shape, Enum.Parse(kind.FieldType, "Sector"));
            Set(shape, "End", point(1, 1)); Set(shape, "Width", 60d);
            string cone = (string)describe.Invoke(null, new object[] { shape, null, false, true });
            Check(cone.EndsWith("\n" + locale["scanner.direction.northeast"] + " 45 degrees"), "Cone uses native heading as a direct bearing");
        }
        finally { resolver.SetValue(null, previous); }
    }

    static void GroundPoolChecks(Assembly mod)
    {
        var world = new WorldState();
        var owner = new EntityHandle(71);
        var local = new EntityHandle(72);
        Add(world, owner, 0, 0, Team.Enemy);
        Add(world, local, 0, 0, Team.Friendly);
        var boundary = mod.GetType("InkboundAccess.Exploration.TelegraphBoundary");
        var groundShape = boundary.GetMethod("TryGroundShape", BindingFlags.NonPublic | BindingFlags.Static);
        var contains = boundary.GetMethod("ContainsFootprint", BindingFlags.NonPublic | BindingFlags.Static);
        foreach (double inner in new[] { 0.0, 1.0 })
        {
            var info = new Data.TargetInfo(new ShinyShoe.Ares.Range(F(inner), F(2.2)), RangeMode.DirectUnit,
                Fix.Zero, TeamAlignment.Opponent, Fix.Zero, Fix.Zero, null, null, null, false);
            object[] args = { world, owner, info, V(10, 10), null };
            Check((bool)groundShape.Invoke(null, args), "DirectUnit pool has a ground footprint");
            object[] ordinary = { world, owner, info, V(10, 10), null };
            Check(!(bool)tryShape.Invoke(null, ordinary), "Ordinary direct attacks have no ground footprint");
            foreach (double radius in new[] { .25, 1.0 })
            foreach (double x in new[] { 0, .5, 1.01, 2.19, 2.21, 2.6 })
            {
                world.GetUnitCombatDB().SetTargetingRadius(local, F(radius));
                var position = V(x, 0);
                world.GetWorldBoardDB().SetEntityPosition(local, position);
                bool covered = (bool)contains.Invoke(null, new object[] { world, owner, local, info, args[4], position });
                bool native = ShinyShoe.AIIntentUISystemHelper.HasPredictedTargetInRange(world, owner, local, info, V(10, 10));
                Check(covered == native && covered == (x >= inner && x <= 2.2),
                    "Pool matches native center-distance range without player-radius expansion: " + x);
            }
        }
    }

    static void CursorFootprintChecks(Assembly mod)
    {
        var world = new WorldState();
        var owner = new EntityHandle(31);
        var local = new EntityHandle(32);
        Add(world, owner, 0, 0, Team.Enemy);
        Add(world, local, 0, 0, Team.Friendly);
        var contains = mod.GetType("InkboundAccess.Exploration.TelegraphBoundary")
            .GetMethod("ContainsFootprint", BindingFlags.NonPublic | BindingFlags.Static);
        var info = new Data.TargetInfo(new ShinyShoe.Ares.Range(F(0), F(3)), RangeMode.RadialDistance,
            F(4), TeamAlignment.Opponent, Fix.Zero, Fix.Zero, null, null, null, false);
        void At(double x, double z, FixVec2 target, bool expected, string label)
        {
            var position = V(x, z);
            var shape = Shape(world, owner, info, target);
            bool covered = (bool)contains.Invoke(null, new object[] { world, owner, local, info, shape, position });
            world.GetWorldBoardDB().SetEntityPosition(local, position);
            bool native = ShinyShoe.AIIntentUISystemHelper.HasPredictedTargetInRange(world, owner, local, info, target);
            Check(covered == expected && covered == native, label);
        }
        At(2.25, 0, V(0, 0), true, "Cursor center outside circle still overlaps with player radius");
        At(2.5, 0, V(0, 0), true, "Touching pool boundary remains danger");
        At(2.51, 0, V(0, 0), false, "Full player footprint clears pool");
        // A point declared clear can be approached from a still-dangerous position inside the old arrival tolerance.
        At(2.45, 0, V(0, 0), true, "Stopping 0.06m short of clear destination is still danger");
        At(2.51, 0, V(0, 0), false, "Actual final position must leave the whole footprint");
        At(2.3, 0, V(0, 0), true, "Navmesh snapping a clear point inward can restore danger");
        var circle = Shape(world, owner, info, V(0, 0));
        world.GetUnitCombatDB().SetInvulnerable(local, true);
        Check(!ShinyShoe.AIIntentUISystemHelper.HasPredictedTargetInRange(world, owner, local, info, V(0, 0)),
            "Native hit predicate suppresses danger during temporary invulnerability");
        Check((bool)contains.Invoke(null, new object[] { world, owner, local, info, circle, V(2.3, 0) }),
            "Shared zone coverage does not call temporary invulnerability clear ground");
        world.GetUnitCombatDB().SetInvulnerable(local, false);
        info.SetRangeMode(RangeMode.StraightLine); info.SetWidth(F(2));
        At(1, 1.25, V(3, 0), true, "Line side uses full character footprint");
        At(3.3, 1.3, V(3, 0), true, "Line corner uses circle overlap");
        At(3.4, 1.4, V(3, 0), false, "Character is not an expanded axis-aligned box");
        info.SetRangeMode(RangeMode.Cone); info.SetWidth(F(90));
        At(2, 2.25, V(3, 0), true, "Cone side overlap beyond drawn boundary");
        At(3.25, 0, V(3, 0), true, "Cone outer range includes player radius");
        At(3.51, 0, V(3, 0), false, "Cone clears beyond full radius");
        info.SetRangeMode(RangeMode.DynamicTorus);
        Set(info, "targetingParamsFixVec2", new List<FixVec2> { V(1, 2) });
        world.GetUnitCombatDB().SetDynamicTargetingIndex(owner, 0);
        At(.75, 0, V(3, 0), false, "Native blight hole uses center distance without shrinking by player radius");
        At(1.25, 0, V(3, 0), true, "Native blight ring remains danger");
        At(2.25, 0, V(3, 0), false, "Native blight outer edge does not expand with player radius");
    }

    static void ChargePrecisionChecks(Assembly mod)
    {
        var world = new WorldState();
        var owner = new EntityHandle(41); var local = new EntityHandle(42);
        Add(world, owner, 0, 0, Team.Enemy); Add(world, local, 0, 0, Team.Friendly);
        FixVec2 Exact(double x, double y) => new FixVec2(new Fix((int)Math.Round(x * 4096)), new Fix((int)Math.Round(y * 4096)));
        var origin = Exact(97.800048828125, 169.81982421875);
        var target = Exact(106.19140625, 166.56787109375);
        world.GetWorldBoardDB().SetEntityPosition(owner, origin);
        world.GetUnitCombatDB().SetTargetingRadius(local, new Fix(819));
        var info = new Data.TargetInfo(new ShinyShoe.Ares.Range(F(0), F(9)), RangeMode.RuhnstoneStraightLineTargetLimit,
            F(5), TeamAlignment.Opponent, Fix.Zero, Fix.Zero, null, null, null, false);
        var contains = mod.GetType("InkboundAccess.Exploration.TelegraphBoundary")
            .GetMethod("ContainsFootprint", BindingFlags.NonPublic | BindingFlags.Static);
        void Covered(FixVec2 position, string label)
        {
            world.GetWorldBoardDB().SetEntityPosition(local, position);
            var shape = Shape(world, owner, info, target);
            Check(ShinyShoe.AIIntentUISystemHelper.HasPredictedTargetInRange(world, owner, local, info, target), label + " native hit");
            Check((bool)contains.Invoke(null, new object[] { world, owner, local, info, shape, position }), label + " audio footprint hit");
        }
        Covered(Exact(100.04638671875, 168.966552734375), "Saved encounter nearby charge endpoint A");
        Covered(Exact(101.29638671875, 168.466552734375), "Saved encounter nearby charge endpoint B");
        for (int i = 1; i <= 24; i++)
            Covered(origin + (target - origin).Normalize() * Fix.Ratio(i, 4), "Diagonal charge contact " + i);
        var blocker = new EntityHandle(43);
        Add(world, blocker, 0, 0, Team.Friendly);
        world.GetWorldBoardDB().SetEntityPosition(blocker, origin + (target - origin).Normalize() * F(1));
        var behind = origin + (target - origin).Normalize() * F(5);
        world.GetWorldBoardDB().SetEntityPosition(local, behind);
        var blocked = Shape(world, owner, info, target);
        Check(!ShinyShoe.AIIntentUISystemHelper.HasPredictedTargetInRange(world, owner, local, info, target), "Blocked charge misses player");
        Check(!(bool)contains.Invoke(null, new object[] { world, owner, local, info, blocked, behind }), "Precision margin does not extend through blocker");
    }

    static void MovementRangeChecks(Assembly mod, WorldState world, EntityHandle local, EntityHandle arena)
    {
        var method = mod.GetType("InkboundAccess.Exploration.MovementAnchor")
            .GetMethod("OutOfRange", BindingFlags.Static | BindingFlags.NonPublic);
        bool Outside(double x) => (bool)method.Invoke(null, new object[] { world, local, V(x, 0) });
        var units = world.GetUnitCombatDB();
        units.SetCombatZoneEntityHandle(local, arena);
        units.SetLastWorldPositionInCombat(local, V(0, 0));
        units.SetStat(local, "kvrYgaKv", 50);
        world.GetWorldBoardDB().SetEntityPosition(local, V(4, 0));
        Check(!Outside(4.9), "Cursor inside native movement region is in range");
        Check(Outside(5), "Native maximum boundary clamps inward");
        Check(Outside(5.1), "Cursor beyond native movement region is out of range");
        Check(!Outside(-4), "Movement compares with saved origin, not distance from moved character");
        units.SetStat(local, "kvrYgaKv", 0);
        Check(Outside(.1) && !Outside(0), "Zero movement allows only the saved origin");
        units.SetGodModeEnabled(local, true);
        Check(!Outside(100), "Unlimited native movement does not warn");
        units.SetGodModeEnabled(local, false);
        units.SetCombatZoneEntityHandle(local, EntityHandle.InvalidEntity);
        Check(!Outside(100), "Exploration movement does not warn");
        units.SetCombatZoneEntityHandle(local, arena);
    }

    static void TeamChecks(Assembly mod, WorldState world, EntityHandle owner, EntityHandle local,
        Data.AbilityData ability, Data.TargetInfo info)
    {
        info.SetRangeMode(RangeMode.TeamImmediate);
        var action = new Data.ActionData();
        Set(action, "actionGraph", new Data.ActionGraph());
        object wrapper = new Data.ActionDataWrapper();
        Set(wrapper, "actionData", action);
        Set(wrapper, "teamAlignment", TeamAlignment.Opponent);
        var wrappers = ((Data.GenericSerializedListData<Data.ActionDataWrapper>)typeof(Data.AbilityData).GetField("actionDataWrappers", Members)
            .GetValue(ability)).Entries;
        wrappers.Add((Data.ActionDataWrapper)wrapper);
        var eligible = mod.GetType("InkboundAccess.Combat.TeamThreats").GetMethod("Eligible", BindingFlags.NonPublic | BindingFlags.Static);
        object[] args = { owner, local, ability, world, false };
        Func<bool> run = () => { wrappers[0] = (Data.ActionDataWrapper)wrapper; return (bool)eligible.Invoke(null, args); };
        Check(run() && (bool)args[4], "Unfiltered team attack has no movement escape");
        world.GetWorldBoardDB().SetEntityPosition(local, V(100, -100));
        Check(run(), "Team attack eligible after moving far away");
        Set(wrapper, "targetFilterMode", TargetFilterMode.Closest);
        Check(run() && !(bool)args[4], "Closest filter never claims movement cannot evade");
        Set(wrapper, "targetFilterMode", TargetFilterMode.None);
        Set(wrapper, "selfOnly", true);
        Check(!run(), "Self-only phase actions are not team threats");
        Set(wrapper, "selfOnly", false);
        Set(wrapper, "unlockedByStatusEffect", new Data.StatusEffectData());
        Check(!run(), "Locked actions are excluded");
        Set(wrapper, "unlockedByStatusEffect", null);
        var required = new Data.StatusEffectData();
        Set(wrapper, "requiredStatusEffectFilter", new List<Data.StatusEffectData> { required });
        Check(!run(), "Missing target status excludes action");
        // Native wrappers cache their ID sets; retire that cache when changing fixture data.
        Set(wrapper, "includedStatusEffectsLookup", null);
        Set(wrapper, "requiredStatusEffectFilter", new List<Data.StatusEffectData>());
        world.GetUnitCombatDB().SetIsDespawned(owner, true);
        Check(!run(), "Team threat disappears with source despawn");
        world.GetUnitCombatDB().SetIsDespawned(owner, false);
    }

    static void AuraChecks(Assembly mod, WorldState world, EntityHandle owner, EntityHandle local, EntityHandle arena, Library library)
    {
        var id = new EntityHandle(20);
        var data = new Data.TotemData();
        var hostile = new Data.TotemAuraData();
        var friendly = new Data.TotemAuraData();
        Set(hostile, "teamAlignment", TeamAlignment.Opponent);
        Set(friendly, "teamAlignment", TeamAlignment.Friendly);
        Set(data, "auraRange", F(3));
        Set(data, "auras", new List<Data.TotemAuraData> { hostile, friendly });
        library.Add("totem", data);
        var totems = world.GetTotemDB();
        world.GetWorldBoardDB().RegisterEntity(id);
        totems.RegisterEntity(id);
        totems.SetTotemDataGuid(id, "totem");
        totems.SetCombatZoneHandle(id, arena);
        totems.SetCreatorUnitHandle(id, owner);
        totems.TryAddAura(id, hostile.Guid);
        totems.TryAddAura(id, friendly.Guid);
        var type = mod.GetType("InkboundAccess.Combat.AuraZones");
        var collect = type.GetMethod("CollectNative", BindingFlags.NonPublic | BindingFlags.Static);
        var affects = type.GetMethod("Affects", BindingFlags.NonPublic | BindingFlags.Static);
        var covers = type.GetMethod("Covers", BindingFlags.NonPublic | BindingFlags.Static);
        Func<EntityHandle, bool> visible = h => true;
        Func<object[]> zones = () => ((IEnumerable)collect.Invoke(null, new object[] { world, local, library, visible })).Cast<object>().ToArray();
        var found = zones();
        Check(found.Length == 1 && (bool)found[0].GetType().GetField("Hostile", Members).GetValue(found[0]), "Opposing-team aura classified hostile");
        world.GetWorldBoardDB().SetEntityPosition(local, V(3.5, 0));
        Check((bool)affects.Invoke(null, new[] { found[0], (object)local, world }), "Aura includes targeting-radius overlap at edge");
        Check((bool)covers.Invoke(null, new[] { found[0], (object)local, world, V(3.5, 0) }),
            "Cursor/scanner aura check includes full player radius");
        world.GetWorldBoardDB().SetEntityPosition(local, V(3.6, 0));
        Check(!(bool)affects.Invoke(null, new[] { found[0], (object)local, world }), "Outside aura radius is clear");
        Check(!(bool)covers.Invoke(null, new[] { found[0], (object)local, world, V(3.6, 0) }),
            "Cursor/scanner aura check clears only outside full radius");
        totems.SetIsRemoved(id, true);
        Check(zones().Length == 0, "Removed totem has no aura zones");
        totems.SetIsRemoved(id, false);
        visible = h => false;
        Check(zones().Length == 0, "Hidden totem excluded");
        visible = h => true;
        Set(hostile, "unlockedByStatusEffect", new Data.StatusEffectData());
        Check(zones().Length == 0, "Locked aura excluded");
        Set(hostile, "unlockedByStatusEffect", null);
        totems.SetCreatorUnitHandle(id, local);
        found = zones();
        Check(found.Length == 1 && !(bool)found[0].GetType().GetField("Hostile", Members).GetValue(found[0]), "Friendly aura remains inspectable without danger classification");
    }

    static void SpawnChecks(Assembly mod, WorldState world, EntityHandle local, EntityHandle arena, Library library)
    {
        var type = mod.GetType("InkboundAccess.Combat.IncomingSpawns");
        const BindingFlags methods = BindingFlags.Static | BindingFlags.NonPublic;
        var collect = type.GetMethod("Collect", methods);
        var count = type.GetMethod("Count", methods);
        var first = new EntityHandle(30); var second = new EntityHandle(31);
        var initial = new EntityHandle(32); var otherArena = new EntityHandle(33);
        var active = new EntityHandle(34); var friendly = new EntityHandle(35);
        foreach (var id in new[] { first, second, initial, otherArena, active, friendly })
        {
            Add(world, id, 2, 0, id == friendly ? Team.Friendly : Team.Enemy);
            world.GetUnitCombatDB().SetCombatZoneEntityHandle(id, arena);
            world.GetUnitCombatDB().SetIsPreSpawned(id, true);
        }
        var units = world.GetUnitCombatDB();
        units.SetIsInitialWave(initial, true);
        units.SetCombatZoneEntityHandle(otherArena, new EntityHandle(999));
        units.SetIsPreSpawned(active, false);
        Func<int> total = () => (int)count.Invoke(null, new object[] { world, local });
        Check(total() == 2, "Spawn count includes only current revealed enemy reinforcements");
        var zones = ((IEnumerable)collect.Invoke(null, new object[] { world, local })).Cast<object>().ToArray();
        var shape = zones[0].GetType().GetField("Shape", Members).GetValue(zones[0]);
        Near(2, Coordinate(shape, "Center", "X"), "Spawn zone follows native intended position");
        var pointType = shape.GetType().GetField("Center", Members).FieldType;
        Func<double, object> point = x => Activator.CreateInstance(pointType, Members, null, new object[] { x, 0d }, null);
        var contains = shape.GetType().GetMethod("Contains", Members);
        Check((bool)contains.Invoke(shape, new[] { point(2.4) }), "Cursor inside pending unit footprint enters spawn zone");
        Check(!(bool)contains.Invoke(shape, new[] { point(2.6) }), "Cursor outside footprint does not enter spawn zone");
        units.SetIsUnitSuspended(second, true);
        Check(total() == 1, "Suspended pending unit excluded");
        units.SetIsUnitSuspended(second, false);
        units.SetIsDespawned(second, true);
        Check(total() == 1, "Despawned pending unit excluded");
        units.SetIsDespawned(second, false);
        units.SetStat(second, "nJj1wHLS", 0);
        Check(total() == 1, "Dead pending unit excluded");
        units.SetStat(second, "nJj1wHLS", 100);
        var message = mod.GetType("InkboundAccess.Localization.Message");
        message.GetProperty("LocalizationResolver").SetValue(null, new Func<string, string, string>((table, key) =>
            key == "spawns.total" ? "Incoming spawns: {count}" : key == "spawns.name" ? "Incoming spawn {number}" : key));
        var name = type.GetMethod("Name", methods);
        string firstName = (string)name.Invoke(null, new object[] { first, world, local });
        string secondName = (string)name.Invoke(null, new object[] { second, world, local });
        units.SetIsPreSpawned(first, false);
        Check(total() == 1, "Materialized unit retires its spawn marker");
        Check((string)name.Invoke(null, new object[] { second, world, local }) == secondName && firstName != secondName,
            "Remaining marker retains its stable generic identity");
        var format = mod.GetType("InkboundAccess.Combat.IncomingThreats").GetMethod("Format", methods);
        var text = (string)format.Invoke(null, new object[] { world, world, new WorldStateChanges(), local, library, false });
        Check(text.EndsWith("\nIncoming spawns: 1"), "I ends with current-world spawn total, rather than simulated activations");
        units.SetIsPreSpawned(second, false);
        text = (string)format.Invoke(null, new object[] { world, world, new WorldStateChanges(), local, library, true });
        Check(text.EndsWith("\nIncoming spawns: 0"), "No pending spawns is explicit, including detailed incoming read");
        var nativeZone = (CombatZone)typeof(CombatZoneDB).GetMethod("GetCombatZoneFromEntityHandle", Members)
            .Invoke(world.GetCombatZoneDB(), new object[] { arena, true });
        var turns = (TurnPhaseStateMachine)nativeZone.GetCombatState().GetTurnPhaseStateMachineRo();
        turns.SetState(TurnPhase.FINAL, 0);
        Check(total() == 0, "Completed combat exposes no pending wave markers");
        turns.SetState(TurnPhase.PlayerTurn, 0);
    }

    static void TriggerChecks(Assembly mod, WorldState world, EntityHandle owner, EntityHandle local)
    {
        var changes = new WorldStateChanges();
        var status = new Data.StatusEffectData();
        Action<EntityHandle, EntityHandle, int> add = (target, source, count) => changes.Add(
            new WorldStateChangeUnitAddStatusEffectStacks(target, source, Team.Friendly, true,
                new Handle<StatusEffect>(1), status, count, count), true);
        add(local, owner, 1);
        add(local, owner, 2);
        add(owner, owner, 4);
        add(local, local, 8);
        var collect = mod.GetType("InkboundAccess.Combat.TriggeredEffects").GetMethod("Statuses", BindingFlags.NonPublic | BindingFlags.Static);
        var found = ((IEnumerable)collect.Invoke(null, new object[] { world, world, changes, local })).Cast<object>().ToArray();
        Check(found.Length == 1, "Hostile reaction excludes outgoing effects and self statuses");
        Check((int)found[0].GetType().GetField("Stacks", Members).GetValue(found[0]) == 3, "Reaction stacks grouped by native source/status");
        Set(status, "hideNotification", true);
        Check(!((IEnumerable)collect.Invoke(null, new object[] { world, world, changes, local })).Cast<object>().Any(),
            "Hidden notification statuses do not create confirmation noise");
        Set(status, "hideNotification", false);
        var copy = world.CopyTo(new WorldState());
        world.GetUnitCombatDB().UnregisterEntity(owner);
        found = ((IEnumerable)collect.Invoke(null, new object[] { world, copy, changes, local })).Cast<object>().ToArray();
        Check(found.Length == 1, "Simulation-only source remains attributed");
    }
}
