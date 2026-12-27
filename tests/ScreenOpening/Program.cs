using System;
using System.Collections.Generic;
using System.Reflection;
using InkboundAccess.Screens;
using ShinyShoe;

// Exercise the production gate against controlled native-screen stand-ins. No Unity or desktop input.
static class Program
{
    static int checks;
    static void Check(bool value, string message)
    {
        checks++;
        if (!value) throw new Exception(message);
    }

    static void Main()
    {
        var reveal = typeof(ScreenOpening).GetMethod("Reveal", BindingFlags.NonPublic | BindingFlags.Static);
        var loading = new FakeScreen(ScreenName.Loading, true) { Visual = new LoadingScreenVisual() };
        var target = new FakeScreen(ScreenName.Cosmetics, true);
        var world = new FakeScreen(ScreenName.World, false);
        var state = new ScreenSystem.ScreenState();
        var comps = new ScreenSystem.Components { screens = state };
        void Run() { target.Interactable = false; reveal.Invoke(null, new object[] { comps }); }
        state.screens.AddRange(new[] { loading, target, world });
        foreach (LoadingScreen.State phase in Enum.GetValues(typeof(LoadingScreen.State)))
        {
            ((LoadingScreenVisual)loading.Visual).Phase = phase;
            Run();
            Check(target.Interactable == (phase == LoadingScreen.State.FadingOutFromShowing), "Incorrect loading phase bypass: " + phase);
        }
        state.LoadingQueue.Pending = true;
        Run(); Check(!target.Interactable, "Newly queued loading work bypassed");
        state.LoadingQueue.Pending = false; state.LoadingWaits.Pending = true;
        Run(); Check(!target.Interactable, "Outstanding wait bypassed");
        state.LoadingWaits.Pending = false;
        var dialog = new FakeScreen(ScreenName.GeneralDialog, true);
        state.screens.Insert(1, dialog);
        Run(); Check(!target.Interactable && !dialog.Interactable, "Modal ownership bypassed");
        dialog.Open = false;
        Run(); Check(target.Interactable, "Closed modal still blocks reveal");
        Check(!world.Interactable, "Gameplay input was released");
        state.screens.Remove(dialog);
        foreach (var name in new[] { ScreenName.Logbook, ScreenName.LevelPassStore, ScreenName.Store, ScreenName.StoreBuyItem })
        {
            target.Name = name; Run(); Check(target.Interactable, "Supported native layer not released: " + name);
        }
        target.Open = false;
        Run(); Check(!target.Interactable, "Closed screen released");
        target.Open = true;
        state.screens.Remove(loading);
        Run(); Check(!target.Interactable, "Missing loading visual treated as reveal");
        CheckSceneCleanup();
        Console.WriteLine($"PASS: {checks} production reveal/scene-cleanup checks (loading phases, modal ownership, unload ordering and shared store children).");
    }

    static void CheckSceneCleanup()
    {
        var include = typeof(ScreenSceneCleanup).GetMethod("IncludeMissingWorldScreens", BindingFlags.NonPublic | BindingFlags.Static);
        var cleanup = typeof(ScreenSceneCleanup).GetMethod("BeforeOwnSceneCleanup", BindingFlags.NonPublic | BindingFlags.Static);
        foreach (var hook in new[] { include, cleanup })
        {
            WorldScreen.OwnSceneWorldScreens.Clear();
            WorldScreen.OwnSceneWorldScreens.Add(ScreenName.Logbook);
            hook.Invoke(null, null);
            hook.Invoke(null, null);
            Check(WorldScreen.OwnSceneWorldScreens.Count == 3
                && WorldScreen.OwnSceneWorldScreens[0] == ScreenName.Logbook
                && WorldScreen.OwnSceneWorldScreens[1] == ScreenName.DailyChallengeDetails
                && WorldScreen.OwnSceneWorldScreens[2] == ScreenName.RunDetails,
                "Each world cleanup path must include Daily Challenge and Dive Rank exactly once and retain native owners: " + hook.Name);
        }
        var unload = typeof(ScreenSceneCleanup).GetMethod("Unload", BindingFlags.NonPublic | BindingFlags.Static);
        var app = new FakeApp();
        InkboundAccess.Exploration.WorldModel.Application = app;
        var comps = new SceneSystem.Components { screens = app.Screens };
        bool Attempt(string scene) => (bool)unload.Invoke(null, new object[] { comps, scene });
        foreach (var pair in new[] {
            ("Logbook", ScreenName.Logbook), ("Cosmetics", ScreenName.Cosmetics),
            ("Trinkets", ScreenName.Trinkets), ("ClassSelect", ScreenName.ClassSelect),
            ("CharacterCustomization", ScreenName.CharacterCustomization), ("EndRun", ScreenName.EndRun),
            ("DailyChallengeDetails", ScreenName.DailyChallengeDetails),
            ("RunDetails", ScreenName.RunDetails),
            ("LevelPassStore", ScreenName.LevelPassStore) })
        {
            app.Scenes.Loaded.Add(pair.Item1);
            var owner = new FakeScreen(pair.Item2, true);
            app.Screens.screens.Add(owner);
            Check(!Attempt(pair.Item1), "Scene unloaded before owner destruction: " + pair.Item1);
            owner.Open = false;
            ScreenSceneCleanup.Tick();
            Check(app.EventSystemState.Events.Count == 0, "Closed but registered screen lost its scene");
            app.Screens.screens.Remove(owner);
            ScreenSceneCleanup.Tick();
            Check(app.EventSystemState.Events.Count == 1 && app.EventSystemState.Events[0].Name == pair.Item1,
                "Native teardown did not release pending unload: " + pair.Item1);
            Check(Attempt(pair.Item1), "Requeued native unload blocked after owner removal");
            app.EventSystemState.Events.Clear();
        }
        var preview = new FakeScreen(ScreenName.StoreBuyItem, true);
        app.Screens.screens.Add(preview);
        Check(!Attempt("LevelPassStore") && !Attempt("LevelPassStore"), "Shared preview not counted as scene owner");
        ScreenSceneCleanup.Tick();
        Check(app.EventSystemState.Events.Count == 0, "Parent removal unloaded a still-registered preview");
        app.Screens.screens.Remove(preview);
        ScreenSceneCleanup.Tick(); ScreenSceneCleanup.Tick();
        Check(app.EventSystemState.Events.Count == 1, "Repeated unloads were not coalesced");
        app.EventSystemState.Events.Clear();
        Check(Attempt("World"), "Unrelated scene transition intercepted");
        app.Screens.screens.Add(preview);
        Attempt("LevelPassStore");
        app.Scenes.Loaded.Remove("LevelPassStore");
        ScreenSceneCleanup.Tick();
        app.Screens.screens.Remove(preview);
        ScreenSceneCleanup.Tick();
        Check(app.EventSystemState.Events.Count == 0, "Already unloaded scene was queued again");
        app.Scenes.Loaded.Add("LevelPassStore"); app.Screens.screens.Add(preview);
        Attempt("LevelPassStore"); ScreenSceneCleanup.Shutdown();
        app.Screens.screens.Remove(preview); ScreenSceneCleanup.Tick();
        Check(app.EventSystemState.Events.Count == 0, "Shutdown retained pending teardown");
    }
}

namespace HarmonyLib
{
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
    public class HarmonyPatch : Attribute { public HarmonyPatch() {} public HarmonyPatch(Type type, string name) {} public HarmonyPatch(Type type, string name, Type[] args) {} }
    public class HarmonyPrefix : Attribute {}
    public class HarmonyPostfix : Attribute {}
}
namespace InkboundAccess
{
    static class Plugin { internal static readonly Logger Log = new Logger(); }
    sealed class Logger { public void LogDebug(string text) {} public void LogInfo(string text) {} public void LogError(string text) { throw new Exception(text); } }
}
namespace ShinyShoe
{
    public enum ScreenName { Logbook, Cosmetics, LevelPassStore, Store, StoreBuyItem, Loading, World, GeneralDialog,
        LevelPassStoreDecoration, Trinkets, ClassSelect, CharacterCustomization, EndRun, DailyChallengeDetails, RunDetails }
    public class WorldScreen
    {
        public static readonly List<ScreenName> OwnSceneWorldScreens = new List<ScreenName>();
    }
    public class LoadingScreen { public enum State { Hidden, FadingInToShow, FullyShowing, FadingOutFromShowing } }
    public class LoadingScreenVisual { public LoadingScreen.State Phase; public LoadingScreen.State GetState() => Phase; }
    public class WorkQueue { public bool Pending; public bool HasAnyTask() => Pending; public bool IsEmpty() => !Pending; }
    public class FakeScreen
    {
        public ScreenName Name; public bool Open = true, Interactable; public object Visual; readonly bool blocks;
        public FakeScreen(ScreenName name, bool blocks) { Name = name; this.blocks = blocks; }
        public bool IsOpen() => Open;
        public ScreenName GetScreenName() => Name;
        public object GetVisual() => Visual;
        public void SetInteractable(bool value) => Interactable = value;
        public bool DoesBlockInteractions() => blocks;
    }
    public class ScreenSystem
    {
        public class Components { public ScreenState screens; }
        public class State
        {
            public List<FakeScreen> screens = new List<FakeScreen>();
            public WorkQueue LoadingQueue = new WorkQueue(), LoadingWaits = new WorkQueue();
            public FakeScreen FindScreen(ScreenName name) => screens.Find(s => s.Name == name);
        }
        public class ScreenState : State {}
    }
    public class SceneSystem { public class Components { public ScreenSystem.State screens; } }
    public class FakeScenes
    {
        public HashSet<string> Loaded = new HashSet<string>();
        public bool HasScene(string name) => Loaded.Contains(name);
    }
    public class FakeEvents
    {
        public List<EcsEventSystem.EventUnloadScene> Events = new List<EcsEventSystem.EventUnloadScene>();
        public void AddEvent(EcsEventSystem.EventUnloadScene ev) => Events.Add(ev);
    }
    public class FakeApp
    {
        public ScreenSystem.State Screens = new ScreenSystem.State();
        public FakeScenes Scenes = new FakeScenes();
        public FakeEvents EventSystemState = new FakeEvents();
    }
}
namespace ShinyShoe.EcsEventSystem
{
    public class EventUnloadScene { public string Name; public static EventUnloadScene Create(string scene) => new EventUnloadScene { Name = scene }; }
}
namespace InkboundAccess.Exploration
{
    public static class WorldModel { public static ShinyShoe.FakeApp Application; }
}
