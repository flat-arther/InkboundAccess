using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using FixedPointy;
using InkboundAccess;
using InkboundAccess.Screens;
using ShinyShoe;
using ShinyShoe.Ares;
using ShinyShoe.Ares.WorldHandle;
using ShinyShoe.EcsEventSystem;
using Data = ShinyShoe.Ares.SharedSOs;

// Isolated native worlds; temporarily intercept mod reads and announcements. No game commands or desktop input.
public static class InkboundProbe
{
    const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static WorldState Fixture;
    static EntityHandle Player = new EntityHandle(870001);
    static bool Ready = true;
    static int Checks;
    static readonly List<string> Spoken = new List<string>();
    static EventSystemState LiveEvents, CapturedEvents;
    static EventAbilityDeactivate LastDeactivate;
    public static bool CaptureDeactivate(EventSystemState __instance, Event eventNew, ref int __result)
    {
        if (!ReferenceEquals(__instance, LiveEvents) || !(eventNew is EventAbilityDeactivate)) return true;
        LastDeactivate = (EventAbilityDeactivate)eventNew;
        __result = CapturedEvents.AddEvent(eventNew);
        return false;
    }
    public static bool Yes(ref bool __result) { __result = true; return false; }
    public static bool ReadyValue(ref bool __result) { __result = Ready; return false; }
    public static bool World(ref WorldState.IReadonly __result) { __result = Fixture; return false; }
    public static bool Local(ref EntityHandle __result) { __result = Player; return false; }
    public static bool AvailableBinding(ref string __result) { __result = null; return false; }
    public static bool Say(string text) { Spoken.Add(text); return false; }
    static void Check(bool condition, string message) { if (!condition) throw new Exception(message); Checks++; }
    public static string Run()
    {
        var assembly = typeof(Plugin).Assembly;
        var model = assembly.GetType("InkboundAccess.Exploration.WorldModel");
        var nav = assembly.GetType("InkboundAccess.Exploration.NavigationCursor");
        var preview = assembly.GetType("InkboundAccess.Combat.BindingPreview");
        var cast = assembly.GetType("InkboundAccess.Combat.CursorTargeting");
        var zones = assembly.GetType("InkboundAccess.Combat.ThreatZones");
        var app = (ClientApplicationState)model.GetField("Application", Static).GetValue(null);
        var targeting = app.Targeting;
        var saved = typeof(TargetingSystem.State).GetFields(Instance).ToDictionary(f => f, f => f.GetValue(targeting));
        var oldLoc = GameText.Localization;
        bool oldSimulationEnabled = app.CombatPreviewState.SimulationIsEnabled;
        var position = nav.GetProperty("Position", Static);
        var oldPosition = position.GetValue(null);
        var harmonyType = typeof(Plugin).GetField("Harmony", Static).FieldType;
        var harmony = Activator.CreateInstance(harmonyType, new object[] { "InkboundAccess.Probe.HazardCast." + Guid.NewGuid() });
        try
        {
            Fixture = new WorldState();
            var owner = new EntityHandle(870002); var arena = new EntityHandle(870003);
            var units = Fixture.GetUnitCombatDB();
            foreach (var entity in new[] { Player, owner })
            {
                units.RegisterEntity(entity); Fixture.GetWorldBoardDB().RegisterEntity(entity);
                units.SetCombatZoneEntityHandle(entity, arena);
                units.SetStat(entity, "VOj3zfre", 100); units.SetStat(entity, "nJj1wHLS", 100);
            }
            Fixture.GetCombatZoneDB().RegisterEntity(arena);
            var combatState = (CombatState)typeof(CombatZoneDB).GetMethod("GetCombatState", Instance).Invoke(Fixture.GetCombatZoneDB(), new object[] { arena });
            ((TurnPhaseStateMachine)combatState.GetTurnPhaseStateMachineRo()).SetState(TurnPhase.PlayerTurn, 1);
            Fixture.GetWorldBoardDB().RegisterEntity(arena);
            units.SetTeam(Player, Team.Friendly); units.SetTeam(owner, Team.Enemy);
            Fixture.GetScriptableObjectDB().RegisterEntity(owner);
            Fixture.GetAIActionIntentDB().RegisterEntity(owner);
            GameText.Localization = app.GetLocalizationRo();
            var ability = app.AssetLibrary.GetDataList<Data.AbilityData>().First(a =>
                a.GetTargetInfo().GetRangeMode() == RangeMode.EnemyRadialDistance && a.GetTargetInfo().GetWidth() > 0
                && (a.GetTargetInfo().GetTeamAlignment() & TeamAlignment.Opponent) != 0
                && a.GetActionDataWrappers().Any(w => !w.GetSelfOnly() && (w.GetTeamAlignment() & TeamAlignment.Opponent) != 0));
            Fixture.GetAIActionIntentDB().SetIntent(owner, AIActionTimingType.OnNextTurn,
                AIActionIntentTargetOnHitBehavior.Fixed, AIActionIntentType.None, ability.Guid, FixVec2.Zero, false, false);
            Func<List<object>> collect = () => ((IEnumerable)zones.GetMethod("Collect", Static).Invoke(null, new object[] { Fixture, Player })).Cast<object>().ToList();
            int groundTypes = 0;
            foreach (var data in app.AssetLibrary.GetDataList<Data.UnitData>().Where(u => u.IsGroundGunk || u.IsCombatZoneBlight))
            {
                Fixture.GetScriptableObjectDB().SetGuid(owner, data.Guid);
                Check(collect().Count == 1, "Unshown hazard with no unit viewer was excluded: " + data.DebugName);
                groundTypes++;
            }
            Check(groundTypes > 0, "No native ground definitions");
            var ground = app.AssetLibrary.GetDataList<Data.UnitData>().First(u => u.IsGroundGunk);
            Fixture.GetScriptableObjectDB().SetGuid(owner, ground.Guid);
            units.SetIsDespawned(owner, true); Check(collect().Count == 0, "Despawned hazard"); units.SetIsDespawned(owner, false);
            units.SetIsUnitSuspended(owner, true); Check(collect().Count == 0, "Suspended hazard"); units.SetIsUnitSuspended(owner, false);
            units.SetCombatZoneEntityHandle(owner, new EntityHandle(999999)); Check(collect().Count == 0, "Different arena hazard"); units.SetCombatZoneEntityHandle(owner, arena);
            units.SetTeam(Player, Team.Enemy); Check(collect().Count == 0, "Friendly ground must not threaten player"); units.SetTeam(Player, Team.Friendly);
            var ordinary = app.AssetLibrary.GetDataList<Data.UnitData>().First(u => !u.IsGroundGunk && !u.IsCombatZoneBlight);
            Fixture.GetScriptableObjectDB().SetGuid(owner, ordinary.Guid); Check(collect().Count == 0, "Hidden ordinary attack leaked");
            Fixture.GetScriptableObjectDB().SetGuid(owner, ground.Guid);

            Patch(harmony, model.GetProperty("Available", Static).GetGetMethod(true), "Yes");
            foreach (string name in new[] { "Active", "Aiming" }) Patch(harmony, nav.GetProperty(name, Static).GetGetMethod(true), "Yes");
            Patch(harmony, nav.GetProperty("World", Static).GetGetMethod(true), "World");
            Patch(harmony, nav.GetProperty("Player", Static).GetGetMethod(true), "Local");
            Patch(harmony, nav.GetMethod("Announce", Static), "Say");
            Patch(harmony, assembly.GetType("InkboundAccess.Combat.BindingAvailability").GetMethod("Failure", Static), "AvailableBinding");
            position.GetSetMethod(true).Invoke(null, new object[] { FixVec2.Zero });
            var audio = assembly.GetType("InkboundAccess.Exploration.HazardAudioSystem");
            var field = Activator.CreateInstance(assembly.GetType("InkboundAccess.Exploration.HazardField"), true);
            audio.GetMethod("CollectField", Static).Invoke(null, new object[] { Fixture, Player, FixVec2.Zero, field, null, false });
            Check(((IList)field.GetType().GetField("Shapes", Instance).GetValue(field)).Count == 1, "Ground missing from audio field");
            var hazardBuffers = assembly.GetType("InkboundAccess.Buffers.HazardBuffers");
            Check(((IList)hazardBuffers.GetMethod("Find", Static).Invoke(null, new object[] { Fixture, true })).Count == 1, "Ground missing from hazard buffers");
            Fixture.GetWorldBoardDB().SetEntityPosition(Player, new FixVec2(1000, 1000));
            Check(((IList)hazardBuffers.GetMethod("Find", Static).Invoke(null, new object[] { Fixture, true })).Count == 0, "Buffer persisted outside hazard");
            Fixture.GetWorldBoardDB().SetEntityPosition(Player, FixVec2.Zero);
            var items = Activator.CreateInstance(typeof(List<>).MakeGenericType(assembly.GetType("InkboundAccess.Exploration.ScanItem")));
            assembly.GetType("InkboundAccess.Exploration.ScannerTelegraphs").GetMethod("Add", Static)
                .Invoke(null, new object[] { items, Fixture, Player, null, false });
            Check(((IList)items).Count == 1, "Ground missing from scanner boundaries");
            app.CombatPreviewState.SimulationIsEnabled = true;
            targeting.IsTargeting = targeting.TargetIsValid = true; targeting.EntityHandle = Player;
            targeting.AbilityHandle = new Handle<AbilityInUse>(870004); targeting.AbilityId = "hazard-cast-fixture";
            targeting.TargetInfo = ability.GetTargetInfo(); targeting.PointerPos = FixVec2.Zero;
            var prediction = new CombatPreviewSystem.State(); Fixture.CopyTo(prediction.simulatedAbilityWorldStateCopy);
            var before = UnitCombatDBHelper.GetHpEnergyShieldStats(Player, units);
            prediction.simulatedAbilityWorldStateCopy.GetUnitCombatDB().SetStat(Player, "nJj1wHLS", 90);
            var after = UnitCombatDBHelper.GetHpEnergyShieldStats(Player, prediction.simulatedAbilityWorldStateCopy.GetUnitCombatDBRo());
            prediction.abilitySimulatedWorldStateChanges.Add(new WorldStateChangeDamageUnit(owner, Player, Team.Friendly, true,
                10, before, after, false, false, false, null, ability, null, null, GameplayChangeContext.DamageResolution));
            var comps = new CombatPreviewSystem.Components { targetingSystemRo = targeting, predictedWorldStateRo = Fixture,
                combatPrediction = prediction, assetLibrary = app.AssetLibrary };
            preview.GetMethod("Capture", Static).Invoke(null, new object[] { comps });
            var simulation = preview.GetField("Simulation", Static).GetValue(null);
            var warningField = simulation.GetType().GetField("Warning", Instance);
            string warning = (string)warningField.GetValue(simulation);
            Check(warning != null && warning.Contains("10"), "Missing reactive damage warning");
            var outcomes = (IDictionary)simulation.GetType().GetField("Outcomes", Instance).GetValue(simulation);
            var reaction = outcomes[Player.Handle];
            Check(reaction != null && !(bool)reaction.GetType().GetField("Hit", Instance).GetValue(reaction)
                && (int)reaction.GetType().GetField("Damage", Instance).GetValue(reaction) == 0
                && ((IDictionary)reaction.GetType().GetField("Consequences", Instance).GetValue(reaction)).Count > 0,
                "Hazard must remain a separate consequence rather than an outgoing binding hit");
            Check((bool)preview.GetProperty("Ready", Static).GetValue(null), "Completed native fixture preview must be ready");
            position.GetSetMethod(true).Invoke(null, new object[] { new FixVec2(1, 0) });
            Check(!(bool)preview.GetProperty("Ready", Static).GetValue(null), "Cursor moved before native pointer update must reject stale preview");
            position.GetSetMethod(true).Invoke(null, new object[] { FixVec2.Zero });
            ((TurnPhaseStateMachine)combatState.GetTurnPhaseStateMachineRo()).SetState(TurnPhase.PlayerTurn, 2);
            Check(!(bool)preview.GetProperty("Ready", Static).GetValue(null), "Different turn must reject stale preview");
            ((TurnPhaseStateMachine)combatState.GetTurnPhaseStateMachineRo()).SetState(TurnPhase.PlayerTurn, 1);
            var stamp = (Func<bool>)preview.GetMethod("CaptureAim", Static).Invoke(null, null);
            Check(stamp(), "Fresh aim"); targeting.PointerPos = new FixVec2(1, 0); Check(!stamp(), "Changed aim invalidates confirmation"); targeting.PointerPos = FixVec2.Zero;
            Patch(harmony, preview.GetProperty("Ready", Static).GetGetMethod(true), "ReadyValue");
            var input = new ShinyShoe.InputSystem.State();
            var castComps = new TargetingSystem.Components { targeting = targeting, input = input };
            Action press = () => { cast.GetMethod("Confirm", Static).Invoke(null, null); cast.GetMethod("Begin", Static).Invoke(null, new object[] { castComps }); };
            Action cancel = () => cast.GetMethod("CancelPending", Static).Invoke(null, null);
            press(); Check(!targeting.ForceClickNextUpdate && Spoken.Last().Contains("Cast ready"), "First Enter must only warn");
            press(); Check(targeting.ForceClickNextUpdate, "Second Enter must cast"); targeting.ForceClickNextUpdate = false;
            press(); cancel(); press(); Check(!targeting.ForceClickNextUpdate, "Cancellation must disarm");
            cast.GetMethod("Activated", Static).Invoke(null, null); press(); Check(!targeting.ForceClickNextUpdate, "Binding selection must disarm");
            Action restoreAim = () =>
            {
                targeting.IsTargeting = targeting.TargetIsValid = true; targeting.EntityHandle = Player;
                targeting.AbilityHandle = new Handle<AbilityInUse>(870004); targeting.AbilityId = "hazard-cast-fixture";
                targeting.TargetInfo = ability.GetTargetInfo(); targeting.PointerPos = FixVec2.Zero;
            };
            cast.GetMethod("Confirm", Static).Invoke(null, null);
            targeting.Clear(castComps);
            Check(cast.GetField("_armedAim", Static).GetValue(null) == null
                && !(bool)cast.GetField("_confirm", Static).GetValue(null), "Actual State.Clear must disarm and drop pending Enter");
            restoreAim(); press(); Check(!targeting.ForceClickNextUpdate, "After native clear first Enter must warn again");

            CapturedEvents = new EventSystemState();
            CapturedEvents.Subscribe<EventAbilityDeactivate>(SystemId.TargetingSystem);
            castComps.events = CapturedEvents; castComps.viewers = new AppViewersDB();
            LiveEvents = app.EventSystemState;
            Patch(harmony, typeof(EventSystemState).GetMethod("AddEvent"), "CaptureDeactivate");
            // Exercise the real mod Escape handler, redirecting its event into the isolated native queue.
            nav.GetMethod("Cancel", Static).Invoke(null, null);
            Check(LastDeactivate != null && LastDeactivate.SimForcedDeactivation
                && !LastDeactivate.DeactivatedBecauseAbilityWasPlayed, "Escape must emit native forced cancellation to clear HUD selection");
            var handleEvents = typeof(TargetingSystem).GetMethod("UpdateHandleEvents", Static);
            handleEvents.Invoke(null, new object[] { castComps });
            Check(!targeting.IsTargeting && targeting.AbilityHandle.IsInvalid, "Escape native event must clear binding targeting");
            CapturedEvents.GetEventDB().RemoveAllEvents();
            restoreAim(); press(); Check(!targeting.ForceClickNextUpdate, "After Escape first Enter must warn again");
            // AbilityHandScreen's selected-binding click emits this same event, without activation.
            CapturedEvents.AddEvent(EventAbilityDeactivate.Create(simForcedDeactivation: false));
            handleEvents.Invoke(null, new object[] { castComps });
            Check(!targeting.IsTargeting && cast.GetField("_armedAim", Static).GetValue(null) == null,
                "Selected-binding click event must clear targeting and disarm immediately");
            CapturedEvents.GetEventDB().RemoveAllEvents();
            restoreAim(); press(); Check(!targeting.ForceClickNextUpdate, "After selected-binding cancellation first Enter must warn again");
            targeting.PointerPos = new FixVec2(1, 0); press(); Check(!targeting.ForceClickNextUpdate, "Changed aim must rearm");
            warningField.SetValue(simulation, warning + " changed"); press(); Check(!targeting.ForceClickNextUpdate, "Changed danger must rearm");
            cancel(); Ready = false; press(); Check(!targeting.ForceClickNextUpdate && Spoken.Last().Contains("updating"), "Pending preview must not cast");
            Ready = true; warningField.SetValue(simulation, null); press(); Check(targeting.ForceClickNextUpdate, "Safe cast needs one Enter");
            targeting.ForceClickNextUpdate = false;
            Ready = false; app.CombatPreviewState.SimulationIsEnabled = false;
            press(); Check(!targeting.ForceClickNextUpdate && Spoken.Last().Contains("unavailable"), "Disabled simulation must warn on ground");
            press(); Check(targeting.ForceClickNextUpdate, "Disabled simulation confirmation must allow cast"); targeting.ForceClickNextUpdate = false;
            Fixture.GetWorldBoardDB().SetEntityPosition(Player, new FixVec2(1000, 1000));
            cancel(); press(); Check(targeting.ForceClickNextUpdate, "Disabled simulation must allow safe casts");
            return "PASS: " + Checks + " checks; " + groundTypes + " native ground types without unit viewers; inactive/team/arena filters; native reactive-damage attribution; first/second Enter, cancel, changed aim/damage, pending and safe casts. No world commands; speech intercepted.";
        }
        finally
        {
            cast.GetMethod("CancelPending", Static).Invoke(null, null);
            cast.GetMethod("End", Static).Invoke(null, null);
            preview.GetMethod("Invalidate", Static).Invoke(null, null);
            foreach (var item in saved) item.Key.SetValue(targeting, item.Value);
            position.GetSetMethod(true).Invoke(null, new[] { oldPosition });
            GameText.Localization = oldLoc;
            app.CombatPreviewState.SimulationIsEnabled = oldSimulationEnabled;
            harmonyType.GetMethod("UnpatchSelf").Invoke(harmony, null);
        }
    }
    static void Patch(object harmony, MethodInfo original, string prefix)
    {
        var type = harmony.GetType(); var methodType = type.Assembly.GetType("HarmonyLib.HarmonyMethod");
        var method = type.GetMethods().First(m => m.Name == "Patch" && !m.IsStatic && m.GetParameters().Length >= 2 && m.GetParameters()[1].ParameterType == methodType);
        var args = new object[method.GetParameters().Length]; args[0] = original;
        args[1] = Activator.CreateInstance(methodType, new object[] { typeof(InkboundProbe).GetMethod(prefix) }); method.Invoke(harmony, args);
    }
}
