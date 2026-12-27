using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using InkboundAccess;
using InkboundAccess.Buffers;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using InkboundAccess.Screens;
using InkboundAccess.Speech;
using NodeUI;
using NodeUI.Widgets;
using UnityEngine.InputSystem;
using FixedPointy;
using ShinyShoe.Ares;
using ShinyShoe;
using ShinyShoe.SharedDataLoader;
using Data = ShinyShoe.Ares.SharedSOs;

// Isolated UI/geometry fixtures on Unity's thread. Speech is intercepted; no world commands or desktop input.
public static class InkboundProbe
{
    const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static readonly List<string> Spoken = new List<string>();
    static int Checks, Stops;

    public static string Run()
    {
        var assembly = typeof(Plugin).Assembly;
        var harmonyType = typeof(Plugin).GetField("Harmony", Static).FieldType;
        var harmony = Activator.CreateInstance(harmonyType, new object[] { "InkboundAccess.Probe.Buffers." + Guid.NewGuid() });
        var previous = UIManager.Instance;
        var previousLocalization = GameText.Localization;
        var manager = new UIManager();
        try
        {
            Patch(harmony, typeof(ScreenReader).GetMethod("Say"), "Say");
            Patch(harmony, typeof(ScreenReader).GetMethod("Silence"), "Silence");
            Patch(harmony, assembly.GetType("InkboundAccess.Buffers.GameBufferSources").GetProperty("Available", Static).GetGetMethod(true), "Unavailable");
            // This fixture isolates Interface/gameplay sources; the permanent Events source has
            // its own capture/UI probe and otherwise intentionally prevents the No buffers case.
            Patch(harmony, assembly.GetType("InkboundAccess.Events.GameEventLog").GetMethod("Buffers", Static), "NoEventBuffers");
            Patch(harmony, assembly.GetType("InkboundAccess.Screens.ChatScreen").GetMethod("Buffers", Static), "NoEventBuffers");
            manager.Start();
            var buffers = (manager.Attachment as InkboundAccess.Buffers.ReviewBuffers);
            var dialog = new Panel("buffer-fixture");
            var control = dialog.AddChild(new Widget("buffer-fixture:control")
            { Label = "Volume", Value = "50", Description = "Master volume", TrapInput = true });
            manager.Add(dialog, announce: false);
            Check(manager.FocusedWidget == control, "Fixture focus");
            var focused = manager.FocusedWidget;
            Tap(manager, Key.Digit4); Check(Last() == "Interface\nVolume", "Alt+4 selects first other buffer");
            Tap(manager, Key.Digit2); Check(Last() == "No active scanner buffer", "Absent Scanner reports its fixed slot");
            Tap(manager, Key.Digit0); Check(Last() == "No active run details buffer", "Absent Run reports its fixed slot");
            Tap(manager, Key.Minus); Check(Last() == "No active chat buffer", "Absent Chat reports its fixed slot");
            Tap(manager, Key.Equals); Check(Last() == "No active events buffer", "Absent Events reports its fixed slot");
            Tap(manager, Key.DownArrow); Check(Last() == "50", "Global review through trapped input");
            Tap(manager, Key.DownArrow); Check(Last() == "Master volume", "Interface description");
            Tap(manager, Key.DownArrow); Check(Last() == "Master volume", "End clamps");
            Tap(manager, Key.Home); Check(Last() == "Volume", "Home");
            control.Value = "75";
            Tap(manager, Key.DownArrow); Check(Last() == "75", "Live focused value");
            Check(manager.FocusedWidget == focused, "Review moved accessible focus");
            var extras = new List<ReviewBuffer> { new ReviewBuffer("buffer-fixture:hazard", "Hazard: Test", () => new[] { "Geometry", "Affected allies", "Effects" }) };
            using (buffers.Collection.Register(() => extras, 10))
            {
                Tap(manager, Key.RightArrow); Check(Last() == "Hazard: Test\nGeometry", "Title then first geometry entry");
                Tap(manager, Key.DownArrow); Check(Last() == "Affected allies", "Affected entry second");
                Tap(manager, Key.DownArrow); Check(Last() == "Effects", "Effects entry third");
                extras.Clear();
                Tap(manager, Key.DownArrow); Check(Last() == "Interface\nVolume", "Vanished source fallback");
            }
            Stops = 0;
            Dispatch(manager, Key.Home, InputPhase.Press, false);
            Dispatch(manager, Key.Home, InputPhase.Press, true);
            Dispatch(manager, Key.Home, InputPhase.Release, false);
            Check(Stops == 1, "Only initial press silences speech");
            control.Label = ""; control.Value = ""; control.Description = "<b></b>";
            Tap(manager, Key.RightArrow); Check(Last() == "No buffers", "Markup-only Interface is excluded");
            manager.Remove(dialog.Id, destroy: true, announce: false);
            var worldView = new GameView("buffer-fixture:world");
            var worldChild = worldView.AddChild(new Widget("buffer-fixture:scanner") { Label = "Scanner" });
            manager.Add(worldView, announce: false);
            worldChild.Focus(announce: false);
            Tap(manager, Key.RightArrow); Check(Last() == "No buffers", "Gameplay View has no Interface source");
            manager.Clear();
            manager.Stop(); Check((manager.Attachment as InkboundAccess.Buffers.ReviewBuffers) == null, "Stop disposes buffers");
            manager.Start(); Check((manager.Attachment as InkboundAccess.Buffers.ReviewBuffers) != buffers, "Restart gets fresh service");

            var geometry = assembly.GetType("InkboundAccess.Buffers.HazardBuffers").GetMethod("Geometry", Static);
            var shapeType = assembly.GetType("InkboundAccess.Exploration.HazardShape");
            var kindType = shapeType.GetNestedType("ShapeKind", BindingFlags.Public | BindingFlags.NonPublic);
            var pointType = assembly.GetType("InkboundAccess.Exploration.ZoneBoundary+Point");
            Func<double, double, object> point = (x, z) => Activator.CreateInstance(pointType, Instance, null, new object[] { x, z }, null);
            var shape = Activator.CreateInstance(shapeType, true);
            Action<string, object> set = (name, value) => shapeType.GetField(name, Instance).SetValue(shape, value);
            Func<string> read = () => (string)geometry.Invoke(null, new object[] { shape, null });
            set("Outer", 5.0);
            Check(read() == "Circle\nRadius 5 meters", "Circle radius, not diameter");
            set("Kind", Enum.Parse(kindType, "Ring")); set("Inner", 2.0);
            Check(read() == "Ring\nRadius: 2 meters inner, 5 meters outer", "Ring dimensions");
            set("Kind", Enum.Parse(kindType, "Rectangle")); set("Center", point(0, 0)); set("End", point(0, 6)); set("Width", 2.0);
            Check(read().Contains("Length 6, width 2 meters") && read().EndsWith("north 0 degrees"), "North rectangle dimensions/facing");
            set("End", point(6, 0));
            Check(read().EndsWith("east 90 degrees"), "East rectangle bearing");
            set("Kind", Enum.Parse(kindType, "Sector")); set("End", point(-1, 0)); set("Width", 60.0);
            Check(read().Contains("60 degrees\nReach 5 meters\nMinimum 2 meters") && read().EndsWith("west 270 degrees"), "Cone inner/outer/facing");
            set("Width", 360.0);
            Check(read().StartsWith("Ring") && !read().Contains("Facing"), "Full circle sector with inner radius is a ring with no facing");
            Check(Loc.T("buffers.movement", new { remaining = "5", max = "8" }) == "Movement: 5 of 8 meters", "Remaining-first movement wording with maximum");

            var sources = assembly.GetType("InkboundAccess.Buffers.GameBufferSources");
            var fixture = new WorldState();
            var player = new EntityHandle(80001);
            fixture.GetUnitCombatDB().RegisterEntity(player);
            fixture.GetWorldBoardDB().RegisterEntity(player);
            fixture.GetUnitCombatDB().SetStat(player, "h9srdbWs", 80);
            fixture.GetUnitCombatDB().SetStat(player, "kvrYgaKv", 80);
            fixture.GetUnitCombatDB().SetLastWorldPositionInCombat(player, FixVec2.Zero);
            fixture.GetWorldBoardDB().SetEntityPosition(player, new FixVec2(0, 3));
            Func<string> movement = () => (string)sources.GetMethod("MovementLine", Static).Invoke(null, new object[] { player, fixture });
            Check(movement() == "Movement: 5 of 8 meters", "Native movement radius and displacement");
            fixture.GetUnitCombatDB().SetStat(player, "kvrYgaKv", 60);
            fixture.GetWorldBoardDB().SetEntityPosition(player, new FixVec2(0, 1));
            Check(movement() == "Movement: 5 of 8 meters", "Committed movement preserves the turn maximum");
            fixture.GetWorldBoardDB().SetEntityPosition(player, new FixVec2(0, 10));
            Check(movement() == "Movement: 0 of 8 meters", "Native movement lower bound");
            Func<VisualizeInUILocation, bool, bool, bool> visible = (location, isPlayer, localSource) =>
                (bool)sources.GetMethod("StatusVisible", Static).Invoke(null, new object[] { location, isPlayer, localSource });
            Check(visible(VisualizeInUILocation.Default, false, false), "Visible enemy mechanic");
            Check(visible(VisualizeInUILocation.EnemyChallengeBuff, false, false), "Enemy challenge mechanic");
            Check(!visible(VisualizeInUILocation.None, false, false), "Hidden mechanics excluded");
            Check(!visible(VisualizeInUILocation.VisibleForSourcePlayerOnly, false, false)
                && visible(VisualizeInUILocation.VisibleForSourcePlayerOnly, false, true), "Source-specific effect visibility");

            var owner = new EntityHandle(80002);
            var ally = new EntityHandle(80003);
            foreach (var handle in new[] { owner, ally })
            { fixture.GetUnitCombatDB().RegisterEntity(handle); fixture.GetWorldBoardDB().RegisterEntity(handle); }
            fixture.GetUnitCombatDB().SetTeam(owner, Team.Enemy);
            fixture.GetUnitCombatDB().SetTeam(player, Team.Friendly);
            fixture.GetUnitCombatDB().SetTeam(ally, Team.Friendly);
            fixture.GetWorldBoardDB().SetEntityPosition(owner, FixVec2.Zero);
            fixture.GetWorldBoardDB().SetEntityPosition(player, new FixVec2(0, 2));
            fixture.GetWorldBoardDB().SetEntityPosition(ally, new FixVec2(0, 8));
            var hazardType = assembly.GetType("InkboundAccess.Buffers.HazardBuffers").GetNestedType("Hazard", BindingFlags.NonPublic);
            var hazard = Activator.CreateInstance(hazardType, true);
            foreach (var target in new[] { player, ally, owner })
                fixture.GetUnitCombatDB().SetStat(target, "nJj1wHLS", 100);
            var ability = new Data.AbilityData();
            var targetInfo = new Data.TargetInfo(); targetInfo.SetRangeMode(RangeMode.EnemyRadialDistance); targetInfo.SetWidth(4);
            typeof(Data.TargetInfo).GetField("teamAlignment", Instance).SetValue(targetInfo, TeamAlignment.Opponent);
            typeof(Data.AbilityData).GetField("targetInfo", Instance).SetValue(ability, targetInfo);
            object wrapper = new Data.ActionDataWrapper();
            typeof(Data.ActionDataWrapper).GetField("teamAlignment", Instance).SetValue(wrapper, TeamAlignment.Opponent);
            var action = new Data.ActionData();
            typeof(Data.ActionData).GetField("actionGraph", Instance).SetValue(action, new Data.ActionGraph());
            typeof(Data.ActionDataWrapper).GetField("actionData", Instance).SetValue(wrapper, action);
            typeof(Data.AbilityData).GetField("actionDataWrappers", Instance).SetValue(ability,
                new Data.GenericSerializedListData<Data.ActionDataWrapper>(new List<Data.ActionDataWrapper> { (Data.ActionDataWrapper)wrapper }));
            hazardType.GetField("Owner", Instance).SetValue(hazard, owner);
            hazardType.GetField("Ability", Instance).SetValue(hazard, ability);
            hazardType.GetField("Target", Instance).SetValue(hazard, FixVec2.Zero);
            var affects = assembly.GetType("InkboundAccess.Buffers.HazardBuffers").GetMethod("Affects", Static);
            Func<EntityHandle, bool> hit = target => (bool)affects.Invoke(null, new object[] { hazard, target, fixture });
            Check(hit(player) && !hit(ally), "Native hazard target coverage uses actual positions");
            fixture.GetWorldBoardDB().SetEntityPosition(ally, new FixVec2(0, 1));
            Check(hit(ally), "Native hazard includes a second affected ally");
            fixture.GetUnitCombatDB().SetTeam(ally, Team.Enemy);
            Check(!hit(ally), "Native hazard respects team filters");
            fixture.GetUnitCombatDB().SetTeam(ally, Team.Friendly);
            var aura = new Data.TotemAuraData();
            typeof(Data.TotemAuraData).GetField("teamAlignment", Instance).SetValue(aura, TeamAlignment.Opponent);
            hazardType.GetField("Ability", Instance).SetValue(hazard, null);
            hazardType.GetField("Aura", Instance).SetValue(hazard, aura);
            hazardType.GetField("Creator", Instance).SetValue(hazard, owner);
            set("Kind", Enum.Parse(kindType, "Circle")); set("Outer", 4.0);
            hazardType.GetField("Shape", Instance).SetValue(hazard, shape);
            // Aura applicability now uses the shared native zone, including the
            // totem's native radius, rather than the hazard's display shape alone.
            var totem = new Data.TotemData();
            typeof(Data.TotemData).GetField("auraRange", Instance).SetValue(totem, (Fix)4);
            var auraZoneType = assembly.GetType("InkboundAccess.Combat.AuraZones+Zone");
            var auraZone = Activator.CreateInstance(auraZoneType, true);
            auraZoneType.GetField("Owner", Instance).SetValue(auraZone, owner);
            auraZoneType.GetField("Creator", Instance).SetValue(auraZone, owner);
            auraZoneType.GetField("Data", Instance).SetValue(auraZone, totem);
            auraZoneType.GetField("Aura", Instance).SetValue(auraZone, aura);
            hazardType.GetField("AuraZone", Instance).SetValue(hazard, auraZone);
            Check(hit(player) && hit(ally), "Aura coverage");
            fixture.GetWorldBoardDB().SetEntityPosition(ally, new FixVec2(0, 8));
            Check(!hit(ally), "Aura distance boundary");

            targetInfo.SetRangeMode(RangeMode.ScaledRadialDistance); targetInfo.SetWidth(4);
            typeof(Data.TargetInfo).GetField("numSegments", Instance).SetValue(targetInfo, 4);
            var scaled = (string)geometry.Invoke(null, new object[] { shape, targetInfo });
            Check(scaled.Contains("Banded circle") && scaled.Contains("1\n2\n3 meters"), "Native equal scaling band boundaries");
            typeof(Data.TargetInfo).GetField("useCustomSegments", Instance).SetValue(targetInfo, true);
            typeof(Data.TargetInfo).GetField("customSegments", Instance).SetValue(targetInfo, new List<int> { 25, 75 });
            scaled = (string)geometry.Invoke(null, new object[] { shape, targetInfo });
            Check(scaled.Contains("1\n3 meters"), "Native authored scaling band boundaries");
            fixture.GetUnitCombatDB().SetStat(owner, "VOj3zfre", 100);
            fixture.GetUnitCombatDB().SetStat(owner, "nJj1wHLS", 100);
            fixture.GetUnitCombatDB().SetStat(owner, "A3xbQ1as", 20);
            var overview = (IReadOnlyList<string>)sources.GetMethod("EnemyOverview", Static).Invoke(null,
                new object[] { owner, fixture, "Upcoming attack fixture" });
            Check(overview.Count == 2 && overview[1] == "Upcoming attack fixture", "Attack is exactly second entry");
            Check(overview[0].Contains("100") && overview[0].Contains("20"), "HP and shield share first entry");
            fixture.GetAIActionIntentDB().RegisterEntity(owner);
            fixture.GetAIActionIntentDB().SetDirectAttackIntent(owner, AIActionIntentType.AlwaysOn, "buffer-fixture:attack", TeamAlignment.Opponent,
                TargetFilterMode.Closest, false, false, 7, 7, 0, 0, true, false);
            var attackGeometry = sources.GetMethod("AttackGeometry", Static);
            var directText = (string)attackGeometry.Invoke(null, new object[] { owner, fixture, targetInfo, true });
            Check(directText == "Direct attack", "Direct attack omits routine range");
            fixture.GetAIActionIntentDB().SetIntent(owner, AIActionTimingType.OnNextTurn, AIActionIntentTargetOnHitBehavior.Fixed,
                AIActionIntentType.AlwaysOn, "buffer-fixture:area", FixVec2.Zero, false, false);
            targetInfo.SetRangeMode(RangeMode.EnemyRadialDistance); targetInfo.SetWidth(4);
            var areaText = (string)attackGeometry.Invoke(null, new object[] { owner, fixture, targetInfo, false });
            Check(areaText == "Circle\nRadius 4 meters", "Native AOE dimensions without generic heading");
            targetInfo.SetRangeMode(RangeMode.Cone); targetInfo.SetWidth(60); targetInfo.SetRange(new ShinyShoe.Ares.Range(0, 6));
            fixture.GetAIActionIntentDB().SetIntent(owner, AIActionTimingType.OnNextTurn, AIActionIntentTargetOnHitBehavior.Fixed,
                AIActionIntentType.ShowOnHover, "buffer-fixture:cone", new FixVec2(6, 0), false, false);
            areaText = (string)attackGeometry.Invoke(null, new object[] { owner, fixture, targetInfo, false });
            Check(areaText.StartsWith("Cone\n") && areaText.Contains("Reach 6 meters")
                && areaText.EndsWith("east 90 degrees"), "Hover-visible cone intent includes facing");
            overview = (IReadOnlyList<string>)sources.GetMethod("EnemyOverview", Static).Invoke(null,
                new object[] { owner, fixture, Loc.T("buffers.no_attack_shown") });
            Check(overview[1] == "No upcoming attack shown", "No-intent entry remains second");

            var arena = new EntityHandle(80005);
            fixture.GetCombatZoneDB().RegisterEntity(arena); fixture.GetWorldBoardDB().RegisterEntity(arena);
            fixture.GetWorldBoardDB().SetEntityPosition(arena, FixVec2.Zero);
            fixture.GetUnitCombatDB().SetCombatZoneEntityHandle(owner, arena);
            fixture.GetUnitCombatDB().SetDynamicTargetingIndex(owner, 0);
            var nativeArena = typeof(CombatZoneDB).GetMethod("GetCombatZoneFromEntityHandle", Instance).Invoke(fixture.GetCombatZoneDB(), new object[] { arena, true });
            nativeArena.GetType().GetField("fenceRadius", Instance).SetValue(nativeArena, (Fix)20);
            var names = assembly.GetType("InkboundAccess.Combat.ZoneShapeText").GetMethod("Name", Static);
            var shortShape = assembly.GetType("InkboundAccess.Combat.IncomingThreats").GetMethod("ShortShape", Static);
            var bindingShape = assembly.GetType("InkboundAccess.Combat.BindingPreview").GetMethod("ShapeForOwner", Static);
            var resolveShape = assembly.GetType("InkboundAccess.Exploration.TelegraphBoundary").GetMethod("TryShape", Static);
            Action<RangeMode, int, int, string> consistent = (mode, width, minimum, expected) =>
            {
                var info = new Data.TargetInfo(); info.SetRangeMode(mode); info.SetWidth(width); info.SetRange(new ShinyShoe.Ares.Range(minimum, 6));
                typeof(Data.TargetInfo).GetField("targetingParamsFixVec2", Instance).SetValue(info, new List<FixVec2>
                { mode == RangeMode.DynamicTorus ? new FixVec2(2, 5) : new FixVec2(90, 50) });
                Check((string)names.Invoke(null, new object[] { info, false }) == expected
                    && (string)shortShape.Invoke(null, new object[] { info }) == expected, "Shared short name: " + mode);
                var bindingText = (string)bindingShape.Invoke(null, new object[] { info, 0, fixture, owner, new FixVec2(6, 0) });
                Check(bindingText.Split('\n')[0] == expected, "Binding/scanner name: " + mode);
                var shapeArgs = new object[] { fixture, owner, info, new FixVec2(6, 0), null };
                Check((bool)resolveShape.Invoke(null, shapeArgs), "Native geometry: " + mode);
                var zoneText = (string)geometry.Invoke(null, new object[] { shapeArgs[4], info });
                Check(zoneText.Split('\n')[0] == expected, "Hazard/enemy name: " + mode);
                if (mode == RangeMode.DynamicCone)
                    Check(bindingText.Contains("10 meters") && !bindingText.Contains("50 meters"), "Dynamic percentage resolves through native arena geometry");
                if (mode == RangeMode.Cone && minimum == 0)
                    Check(!bindingText.Contains("Minimum 0") && !zoneText.Contains("Minimum 0"), "Omit zero inner radius");
            };
            consistent(RangeMode.RadialDistance, 4, 0, "Circle");
            consistent(RangeMode.EnemyRadialDistance, 4, 0, "Circle");
            consistent(RangeMode.TotemRadialDistance, 4, 0, "Aura");
            consistent(RangeMode.Cone, 60, 0, "Cone");
            consistent(RangeMode.Cone, 360, 0, "Aura");
            consistent(RangeMode.Cone, 360, 2, "Ring");
            consistent(RangeMode.DynamicCone, 60, 0, "Cone");
            consistent(RangeMode.DynamicCone, 360, 0, "Aura");
            consistent(RangeMode.DynamicEnemyRadialDistance, 4, 0, "Circle");
            consistent(RangeMode.DynamicTorus, 4, 0, "Ring");
            consistent(RangeMode.DynamicStraightLine, 2, 0, "Line");
            consistent(RangeMode.StraightLine, 2, 0, "Line");
            consistent(RangeMode.StraightLineVariableRange, 2, 0, "Line");
            consistent(RangeMode.SkillShot, 2, 0, "Projectile");
            consistent(RangeMode.SecondarySkillshot, 2, 0, "Projectile");
            consistent(RangeMode.SecondaryStraightLine, 2, 0, "Line");
            consistent(RangeMode.ScaledRadialDistance, 4, 0, "Banded circle");
            var describeShape = assembly.GetType("InkboundAccess.Combat.ZoneShapeText").GetMethod("Describe", Static);
            set("Kind", Enum.Parse(kindType, "Circle")); set("Outer", 5.0); set("Inner", 0.0);
            Check((string)describeShape.Invoke(null, new object[] { shape, null, true, true }) == "Aura\nRadius 5 meters", "Active totem aura retains semantic name");

            var library = new ItemFixtureLibrary(); library.Initialize();
            var itemData = new Data.EquipmentData();
            typeof(Data.EquipmentData).GetField("description", Instance).SetValue(itemData, "buffer-fixture:item-description");
            var tryLocalize = typeof(LocalizationSystem.State).GetMethods().Single(method => method.Name == "TryLocalize" && method.GetParameters().Length == 6);
            Patch(harmony, tryLocalize, "ItemTranslation");
            GameText.Localization = new LocalizationSystem.State();
            var describeItem = assembly.GetType("InkboundAccess.Exploration.WorldModel").GetMethod("DescribeItem", Static);
            var itemText = (string)describeItem.Invoke(null, new object[] { new EntityHandle(80004), itemData, player, fixture, library });
            Check(itemText == "Consume: Gain 12 Shield.", "Native item action parameter resolves in world/scanner descriptions");
            Check(!itemText.Contains("[action."), "Raw action parameter cannot reach item buffers");
            return "PASS: " + Checks + " review buffer checks; UI gestures, live text, no focus movement, source fallback, speech policy, lifecycle and native shape readouts. Speech intercepted; no world commands.";
        }
        finally
        {
            manager.Destroy();
            GameText.Localization = previousLocalization;
            typeof(UIManager).GetField("<Instance>k__BackingField", Static).SetValue(null, previous);
            harmonyType.GetMethod("UnpatchSelf").Invoke(harmony, null);
        }
    }

    public static bool Say(string text) { Spoken.Add(text); return false; }
    public static bool Silence() { Stops++; return false; }
    public static bool Unavailable(ref bool __result) { __result = false; return false; }
    public static bool NoEventBuffers(ref IEnumerable<ReviewBuffer> __result) { __result = Array.Empty<ReviewBuffer>(); return false; }
    public static bool ItemTranslation(string locKey, ref string locText, ref bool __result)
    {
        if (locKey != "buffer-fixture:item-description") return true;
        locText = "Consume: Gain [action.Jo2d59nU.paramInt] Shield."; __result = true; return false;
    }
    private sealed class ItemFixtureLibrary : AssetLibrary
    {
        public ItemFixtureLibrary() : base(true) { }
        protected override AssetLibraryManifest CreateManifest()
        {
            var action = new Data.ActionData();
            typeof(Data.ActionData).GetField("paramInt", Instance).SetValue(action, 12);
            return new AssetLibraryManifest { entries = new List<AssetLibraryManifest.Entry>
            {
                new AssetLibraryManifest.Entry { assetID = new AssetID(11400000, "buffer-fixture:action"),
                    name = "buffer-fixture:action", dataId = "Jo2d59nU", className = typeof(Data.ActionData).FullName,
                    classType = typeof(Data.ActionData), asset = action },
            } };
        }
        protected override YamlTextResult LoadYamlTextOrBinary(AssetLibraryManifest.Entry entry) => throw new InvalidOperationException("Unexpected fixture load");
    }
    static string Last() => Spoken.Last();
    static void Check(bool condition, string message) { if (!condition) throw new Exception(message); Checks++; }
    static void Tap(UIManager manager, Key key) { Dispatch(manager, key, InputPhase.Press, false); Dispatch(manager, key, InputPhase.Release, false); }
    static void Dispatch(UIManager manager, Key key, InputPhase phase, bool repeat)
    {
        var input = new KeyboardInput();
        foreach (var value in new Dictionary<string, object> { ["Key"] = key, ["Phase"] = phase, ["Alt"] = true, ["IsRepeat"] = repeat })
            typeof(KeyboardInput).GetProperty(value.Key).GetSetMethod(true).Invoke(input, new[] { value.Value });
        manager.Dispatch(input);
    }
    static void Patch(object harmony, MethodInfo original, string prefix)
    {
        var type = harmony.GetType(); var methodType = type.Assembly.GetType("HarmonyLib.HarmonyMethod");
        var patch = type.GetMethods().First(m => m.Name == "Patch" && !m.IsStatic && m.GetParameters().Length >= 2 && m.GetParameters()[1].ParameterType == methodType);
        var args = new object[patch.GetParameters().Length]; args[0] = original;
        args[1] = Activator.CreateInstance(methodType, new object[] { typeof(InkboundProbe).GetMethod(prefix) }); patch.Invoke(harmony, args);
    }
}
