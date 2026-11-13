using System;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx.Configuration;
using System.Collections.Generic;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using InkboundAccess.Localization;

public static class IsolationChecks
{
    public static void Run(string repository)
    {
        var assembly = typeof(InkboundAccess.Plugin).Assembly;
        var type = assembly.GetType("InkboundAccess.Diagnostics.TutorialTestProfile", true);
        var field = type.GetField("<Root>k__BackingField", BindingFlags.Static | BindingFlags.NonPublic);
        object original = field.GetValue(null);
        int checks = 0;
        try
        {
            string root = Path.Combine(repository, "tests", "Tutorials", "bin", "isolated");
            foreach (var pair in new[] { new[] { "PlayerSaves", "latest-player-save" }, new[] { "Backups", "backup-player-save" },
                new[] { "RunSaves", "save-game" }, new[] { "Preferences", "" } })
            {
                var method = type.GetMethod(pair[0], BindingFlags.Static | BindingFlags.NonPublic);
                field.SetValue(null, null);
                var args = new object[] { "normal-sentinel" };
                if (!(bool)method.Invoke(null, args) || (string)args[0] != "normal-sentinel") throw new Exception("Normal path changed");
                checks++;
                field.SetValue(null, root); args[0] = null;
                if ((bool)method.Invoke(null, args) || (string)args[0] != Path.Combine(root, pair[1])) throw new Exception("Test path escaped isolation");
                checks++;
            }
            var offline = type.GetMethod("Offline", BindingFlags.Static | BindingFlags.NonPublic);
            var offlineArgs = new object[] { false };
            if ((bool)offline.Invoke(null, offlineArgs) || !(bool)offlineArgs[0]) throw new Exception("Test profile does not force offline");
            checks++;
            var mode = type.GetMethod("NoModeSwitch", BindingFlags.Static | BindingFlags.NonPublic);
            if ((bool)mode.Invoke(null, null)) throw new Exception("Test profile can switch online");
            checks++;
            foreach (var patched in new[] { type, assembly.GetType("InkboundAccess.Screens.ModTutorialScreen", true) })
                foreach (var method in patched.GetMethods(BindingFlags.Static | BindingFlags.NonPublic))
                    foreach (var attribute in CustomAttributeData.GetCustomAttributes(method)
                        .Where(a => a.AttributeType.FullName == "HarmonyLib.HarmonyPatch"))
                    {
                        var target = attribute.ConstructorArguments.Select(a => a.Value).OfType<Type>().FirstOrDefault();
                        var name = attribute.ConstructorArguments.Select(a => a.Value).OfType<string>().FirstOrDefault();
                        if (target == null || name == null) continue;
                        if (!target.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static
                            | BindingFlags.Instance | BindingFlags.DeclaredOnly).Any(m => m.Name == name))
                            throw new Exception("Undeclared Harmony target: " + target + "." + name);
                        checks++;
                    }
            checks += CheckPendingExplanation(assembly, repository);
            checks += CheckMovementGates(assembly);
            checks += CheckFirstUseDialogs(assembly, repository);
            checks += CheckLogbookTutorials(assembly, repository);
            checks += CheckRoomTopics(assembly);
            checks += CheckResultsState(assembly);
            checks += CheckSharedLives(assembly);
            Console.WriteLine("PASS: " + checks + " isolated-save, native target and pending explanation checks");
        }
        finally { field.SetValue(null, original); }
    }

    private static int CheckRoomTopics(Assembly assembly)
    {
        var type = assembly.GetType("InkboundAccess.Screens.RoomTutorials", true);
        var flags = BindingFlags.Static | BindingFlags.NonPublic;
        var current = type.GetField("_current", flags);
        var select = type.GetMethod("SelectPending", flags);
        var ready = type.GetMethod("IsReady", flags);
        var original = current.GetValue(null);
        var pending = new[] { "carver", "crit", "seabreaches", "atheneum" };
        try
        {
            current.SetValue(null, null);
            if ((string)select.Invoke(null, new object[] { pending }) != "crit")
                throw new Exception("A deferred room topic blocked an available combat explanation");
            if (select.Invoke(null, new object[] { new[] { "carver", "seabreaches", "atheneum" } }) != null)
                throw new Exception("A room lesson appeared away from its encounter");
            current.SetValue(null, "seabreaches");
            if ((string)select.Invoke(null, new object[] { pending }) != "seabreaches")
                throw new Exception("Entering a Sea Breach did not prioritize its introduction");
            if ((bool)ready.Invoke(null, new object[] { "carver" }) || !(bool)ready.Invoke(null, new object[] { "seabreaches" }))
                throw new Exception("Changing rooms retained the wrong encounter lesson");
            current.SetValue(null, "carver");
            if ((string)select.Invoke(null, new object[] { pending }) != "carver")
                throw new Exception("The Carver introduction was displaced by another encounter");
            if ((bool)ready.Invoke(null, new object[] { "atheneum" }))
                throw new Exception("The Atheneum introduction appeared in a run room");
            current.SetValue(null, "atheneum");
            if ((string)select.Invoke(null, new object[] { pending }) != "atheneum")
                throw new Exception("Entering the hub did not prioritize its introduction");
            if ((bool)ready.Invoke(null, new object[] { "carver" }) || (bool)ready.Invoke(null, new object[] { "seabreaches" }))
                throw new Exception("Hub arrival allowed an unrelated run-room introduction");
            return 8;
        }
        finally { current.SetValue(null, original); }
    }

    private static int CheckSharedLives(Assembly assembly)
    {
        var type = assembly.GetType("InkboundAccess.Buffers.GameBufferSources", true);
        var read = type.GetMethod("SharedLives", BindingFlags.Static | BindingFlags.NonPublic);
        var units = new ShinyShoe.Ares.UnitCombatDB();
        var resolver = Message.LocalizationResolver;
        Message.LocalizationResolver = (table, key) => key == "buffers.shared_lives" ? "Shared lives remaining: {count}" : key;
        try
        {
            foreach (int count in new[] { 4, 2, 0 })
            {
                units.SetLifePoints(count);
                if ((string)read.Invoke(null, new object[] { units }) != "Shared lives remaining: " + count)
                    throw new Exception("Run details retained a stale life count or omitted zero");
            }
            return 3;
        }
        finally { Message.LocalizationResolver = resolver; }
    }

    private static int CheckResultsState(Assembly assembly)
    {
        var type = assembly.GetType("InkboundAccess.Screens.TutorialExplanations", true);
        var method = type.GetMethod("SupportsNonWorldScreen", BindingFlags.Static | BindingFlags.NonPublic);
        var stateType = method.GetParameters()[0].ParameterType;
        var cases = new[] { new[] { "EndRun", "endrun" }, new[] { "EndRun", "endrun:partydetails" },
            new[] { "EndRun", "endrun:card" }, new[] { "EndRunTransitionIn", "endrun" }, new[] { "MainMenu", "endrun" } };
        for (int i = 0; i < cases.Length; i++)
            if ((bool)method.Invoke(null, new object[] { Enum.Parse(stateType, cases[i][0]), cases[i][1] }) != (i == 0))
                throw new Exception("Results tutorial used an incorrect non-world state/root: " + string.Join("/", cases[i]));
        return cases.Length;
    }

    private static int CheckFirstUseDialogs(Assembly assembly, string repository)
    {
        var type = assembly.GetType("InkboundAccess.Screens.TutorialExplanations", true);
        var flags = BindingFlags.Static | BindingFlags.NonPublic;
        var set = type.GetMethod("SetProfile", flags);
        var next = type.GetMethod("TryScreenTutorial", flags);
        var close = type.GetMethod("Close", flags);
        var key = type.GetField("_key", flags);
        var resolver = Message.LocalizationResolver;
        var log = assembly.GetType("InkboundAccess.Plugin").GetField("Log", flags);
        var previousLog = log.GetValue(null);
        log.SetValue(null, new BepInEx.Logging.ManualLogSource("FirstUseChecks"));
        string path = Path.Combine(repository, "tests", "Tutorials", "bin", "first-use-" + Guid.NewGuid().ToString("N") + ".cfg");
        int checks = 0;
        bool refreshed = false;
        Message.LocalizationResolver = (table, id) => id.StartsWith("tutorial.explanation.")
            ? (refreshed ? "Refreshed row\nSecond row" : "First row\nSecond row") : id;
        try
        {
            set.Invoke(null, new object[] { new ConfigFile(path, true), "first-use" });
            var manager = new UIManager();
            Action flush = () => { manager.EndTick(); manager.BeginTick(); manager.EndTick(); manager.BeginTick(); };
            var root = new Panel("stats") { Label = "Native screen title" };
            int actions = 0, unmounts = 0;
            var original = root.Add(new Button("stats:original", () => actions++));
            root.OnUnmounted.Subscribe(e => unmounts++);
            manager.Add(root, announce: false, focusTarget: original);
            if (!(bool)next.Invoke(null, new object[] { root }) || (string)key.GetValue(null) != "screen.stats"
                || manager.ActiveRoot.Label.Get() != "Native screen title")
                throw new Exception("First use did not open the native-titled combined tutorial");
            checks++;
            // Closing before acknowledgement leaves the entire combined tutorial pending.
            set.Invoke(null, new object[] { new ConfigFile(path, false), "first-use" });
            if (!(bool)next.Invoke(null, new object[] { root }) || (string)key.GetValue(null) != "screen.stats")
                throw new Exception("Reload skipped an unacknowledged combined tutorial");
            checks++;
            ((Dialog)manager.ActiveRoot).ButtonRow.Children.OfType<Button>().Single().Activate();
            flush();
            if (manager.ActiveRoot != root || manager.FocusedWidget != original || actions != 0 || unmounts != 0)
                throw new Exception("Continue opened another dialog, lost focus or activated the underlying screen");
            checks++;
            var migration = new ConfigFile(path, false);
            migration.Bind("Tutorial progress", "Explanations2.concept-only", "playerstats");
            set.Invoke(null, new object[] { migration, "concept-only" });
            if (!(bool)next.Invoke(null, new object[] { root }) || (string)key.GetValue(null) != "screen.stats")
                throw new Exception("Legacy concept-only progress skipped the combined tutorial");
            ((Dialog)manager.ActiveRoot).ButtonRow.Children.OfType<Button>().Single().Activate();
            flush();
            if (manager.ActiveRoot != root || (bool)next.Invoke(null, new object[] { root }))
                throw new Exception("Legacy concept-only progress repeated or chained a second dialog");
            checks++;
            set.Invoke(null, new object[] { new ConfigFile(path, false), "first-use" });
            if ((bool)next.Invoke(null, new object[] { root })) throw new Exception("Completed screen tutorials repeated after reload");
            checks++;
            var results = new Panel("endrun") { Label = "Run results", Layer = 50 };
            int resultContinues = 0;
            var summary = results.Add(new Tree("endrun:tree")).Add(new TreeItem("endrun:summary") { Label = "Summary" });
            results.Add(new Button("endrun:continue", () => resultContinues++));
            manager.Add(results, announce: false, focusTarget: summary);
            if (!(bool)next.Invoke(null, new object[] { results }) || (string)key.GetValue(null) != "screen.endrun"
                || manager.ActiveRoot.Label.Get() != "Run results")
                throw new Exception("Results did not receive its own screen-named introduction");
            checks++;
            ((Dialog)manager.ActiveRoot).ButtonRow.Children.OfType<Button>().Single().Activate();
            flush();
            if (manager.ActiveRoot != results || manager.FocusedWidget != summary || resultContinues != 0)
                throw new Exception("Results tutorial Continue advanced the run or lost the summary focus");
            checks++;
            set.Invoke(null, new object[] { new ConfigFile(path, false), "first-use" });
            if ((bool)next.Invoke(null, new object[] { results })) throw new Exception("Acknowledged results introduction repeated after reload");
            checks++;
            results.RemoveFromParent(destroy: true);
            set.Invoke(null, new object[] { new ConfigFile(path, false), "covered" });
            next.Invoke(null, new object[] { root });
            var concept = (Dialog)manager.ActiveRoot;
            var firstRow = concept.GetContent()[0];
            var buttonRow = concept.ButtonRow;
            var cover = new Panel("cover") { Layer = 1000 };
            cover.Add(new Button("cover:button"));
            manager.Add(cover, announce: false);
            var tick = type.GetMethod("Tick", flags);
            tick.Invoke(null, new object[] { false, null });
            concept.ButtonRow.Children.OfType<Button>().Single().Activate();
            flush();
            if (manager.ActiveRoot != cover || (string)key.GetValue(null) != "screen.stats")
                throw new Exception("A covered tutorial advanced or stole modal focus");
            checks++;
            refreshed = true;
            tick.Invoke(null, new object[] { false, null });
            if (manager.ActiveRoot != cover || firstRow.Label.Get() != "First row")
                throw new Exception("A covered tutorial refreshed over its modal");
            checks++;
            manager.Remove(cover.Id, destroy: true, announce: false);
            tick.Invoke(null, new object[] { false, null });
            if (manager.ActiveRoot != concept || concept.GetContent()[0] != firstRow || concept.ButtonRow != buttonRow
                || firstRow.Label.Get() != "Refreshed row") throw new Exception("Returning tutorial remounted or failed to refresh its text in place");
            checks++;
            root.RemoveFromParent(destroy: true);
            if ((bool)tick.Invoke(null, new object[] { false, null }) || manager.ActiveRoot == concept)
                throw new Exception("A tutorial outlived its destroyed screen");
            checks++;
        }
        finally { close.Invoke(null, null); Message.LocalizationResolver = resolver; log.SetValue(null, previousLog); }
        return checks;
    }

    private static int CheckLogbookTutorials(Assembly assembly, string repository)
    {
        var type = assembly.GetType("InkboundAccess.Screens.TutorialExplanations", true);
        var flags = BindingFlags.Static | BindingFlags.NonPublic;
        var set = type.GetMethod("SetProfile", flags);
        var next = type.GetMethod("TryScreenTutorial", flags);
        var tick = type.GetMethod("Tick", flags);
        var close = type.GetMethod("Close", flags);
        var key = type.GetField("_key", flags);
        var seen = type.GetField("_seen", flags);
        var resolver = Message.LocalizationResolver;
        var log = assembly.GetType("InkboundAccess.Plugin").GetField("Log", flags);
        var previousLog = log.GetValue(null);
        string path = Path.Combine(repository, "tests", "Tutorials", "bin", "logbook-" + Guid.NewGuid().ToString("N") + ".cfg");
        log.SetValue(null, new BepInEx.Logging.ManualLogSource("LogbookTutorialChecks"));
        Message.LocalizationResolver = (table, id) => "Introduction\nControls\nActions";
        int checks = 0;
        try
        {
            set.Invoke(null, new object[] { new ConfigFile(path, true), "tabs" });
            var manager = new UIManager();
            Action flush = () => { manager.EndTick(); manager.BeginTick(); manager.EndTick(); manager.BeginTick(); };
            var root = new Panel("logbook") { Label = "Native Logbook" };
            var tabs = root.Add(new TabControl("logbook:tabs"));
            var quests = tabs.AddPage(new TabPage("logbook:Quests") { Label = "Native Quests" });
            var questRow = quests.Add(new Button("quest"));
            var collection = tabs.AddPage(new TabPage("logbook:Collection") { Label = "Native Collection" });
            var milestones = tabs.AddPage(new TabPage("logbook:Milestones") { Label = "Native Milestones" });
            milestones.Add(new Button("milestone"));
            manager.Add(root, announce: false, focusTarget: questRow);
            if (!(bool)next.Invoke(null, new object[] { root }) || (string)key.GetValue(null) != "screen.logbook")
                throw new Exception("Logbook did not introduce its overall screen first");
            checks++;
            ((Dialog)manager.ActiveRoot).ButtonRow.Children.OfType<Button>().Single().Activate(); flush();
            if ((string)key.GetValue(null) != "screen.logbook.Quests" || manager.ActiveRoot.Label.Get() != "Native Quests")
                throw new Exception("Logbook intro did not hand off to the selected tab with its live title");
            checks++;
            ((Dialog)manager.ActiveRoot).ButtonRow.Children.OfType<Button>().Single().Activate(); flush();
            if (manager.ActiveRoot != root || manager.FocusedWidget != questRow || tabs.ActivePage != quests)
                throw new Exception("Tab acknowledgement changed the active tab or lost its original focus");
            checks++;
            tabs.SetActivePage(1, focus: false);
            if ((bool)next.Invoke(null, new object[] { root })) throw new Exception("Unbuilt page received a tab tutorial");
            checks++;
            var collectionRow = collection.Add(new Button("collection"));
            manager.SetFocus(collectionRow, announce: false);
            if (!(bool)next.Invoke(null, new object[] { root }) || (string)key.GetValue(null) != "screen.logbook.Collection")
                throw new Exception("Newly built selected Collection page did not receive its own lesson");
            checks++;
            var cover = new Panel("logbook-cover") { Layer = 1000 };
            cover.Add(new Button("cover")); manager.Add(cover, announce: false);
            tabs.SetActivePage(2, focus: false);
            tick.Invoke(null, new object[] { false, null });
            if (manager.ActiveRoot != cover || key.GetValue(null) != null
                || ((HashSet<string>)seen.GetValue(null)).Contains("screen.logbook.Collection"))
                throw new Exception("A stale tab lesson stole modal focus or acknowledged an unfinished tab");
            checks++;
            manager.Remove(cover.Id, destroy: true, announce: false);
            if (!(bool)next.Invoke(null, new object[] { root }) || (string)key.GetValue(null) != "screen.logbook.Milestones")
                throw new Exception("Newly selected tab did not receive its own lesson after the modal closed");
            ((Dialog)manager.ActiveRoot).ButtonRow.Children.OfType<Button>().Single().Activate(); flush();
            checks++;
            set.Invoke(null, new object[] { new ConfigFile(path, false), "tabs" });
            tabs.SetActivePage(0, focus: false);
            if ((bool)next.Invoke(null, new object[] { root })) throw new Exception("Acknowledged tab repeated after reload");
            checks++;
            tabs.SetActivePage(1, focus: false);
            if (!(bool)next.Invoke(null, new object[] { root }) || (string)key.GetValue(null) != "screen.logbook.Collection")
                throw new Exception("Unacknowledged tab was lost after reload");
            checks++;
            var legacy = new ConfigFile(path, false);
            legacy.Bind("Tutorial progress", "Explanations2.legacy", "screen.logbook|logbook");
            set.Invoke(null, new object[] { legacy, "legacy" });
            if (!(bool)next.Invoke(null, new object[] { root }) || (string)key.GetValue(null) != "screen.logbook.Collection")
                throw new Exception("Old overall Logbook progress skipped the new per-tab lessons");
            checks++;
            tabs.SetActivePage(0, focus: false);
            tick.Invoke(null, new object[] { false, null });
            if (manager.ActiveRoot != root || tabs.ActivePage != quests
                || ((HashSet<string>)seen.GetValue(null)).Contains("screen.logbook.Collection"))
                throw new Exception("Stale lesson closure restored focus into the old tab or acknowledged it");
            checks++;
        }
        finally { close.Invoke(null, null); Message.LocalizationResolver = resolver; log.SetValue(null, previousLog); }
        return checks;
    }

    private static int CheckMovementGates(Assembly assembly)
    {
        var flags = BindingFlags.Static | BindingFlags.NonPublic;
        var tutorial = assembly.GetType("InkboundAccess.Screens.ModTutorialScreen", true);
        var gate = tutorial.GetMethod("BlockCommit", flags);
        if ((bool)gate.Invoke(null, new object[] { false })) throw new Exception("Uninitialized tutorials block ordinary gameplay");
        if ((bool)gate.Invoke(null, new object[] { true })) throw new Exception("Uninitialized tutorials block ordinary End turn");
        foreach (var pair in new[] {
            new[] { "InkboundAccess.Combat.CursorTargeting", "Begin" },
            new[] { "InkboundAccess.Exploration.ScannerMovement", "InteractHere" },
            new[] { "InkboundAccess.Screens.EquipmentHud", "UseConsumable" },
            new[] { "InkboundAccess.Screens.HudMenu", "ToggleTurn" } })
        {
            var method = assembly.GetType(pair[0], true).GetMethod(pair[1], flags);
            if (!Calls(method, gate)) throw new Exception("Committing action bypasses movement gate: " + pair[1]);
        }
        var selection = assembly.GetType("InkboundAccess.Screens.EquipmentHud", true).GetMethod("ActivateBinding", flags);
        if (Calls(selection, gate)) throw new Exception("Selecting/aiming a binding is blocked by the commit gate");
        var endTurn = assembly.GetType("InkboundAccess.Screens.HudMenu", true).GetMethod("ToggleTurn", flags).GetMethodBody().GetILAsByteArray();
        bool endTurnGate = false;
        for (int i = 1; i + 4 < endTurn.Length; i++)
            if (endTurn[i - 1] == 0x17 && endTurn[i] == 0x28 && BitConverter.ToInt32(endTurn, i + 1) == gate.MetadataToken) endTurnGate = true;
        if (!endTurnGate) throw new Exception("End turn does not request the first-binding gate");
        return 8;
    }

    private static bool Calls(MethodInfo method, MethodInfo target)
    {
        var body = method.GetMethodBody().GetILAsByteArray();
        for (int i = 0; i + 4 < body.Length; i++)
            if ((body[i] == 0x28 || body[i] == 0x6f) && BitConverter.ToInt32(body, i + 1) == target.MetadataToken) return true;
        return false;
    }

    private static int CheckPendingExplanation(Assembly assembly, string repository)
    {
        var type = assembly.GetType("InkboundAccess.Screens.TutorialExplanations", true);
        var flags = BindingFlags.Static | BindingFlags.NonPublic;
        var set = type.GetMethod("SetProfile", flags);
        var queue = type.GetMethod("Queue", flags);
        var acknowledge = type.GetMethod("AcknowledgeScreen", flags);
        var pending = type.GetField("Pending", flags);
        string path = Path.Combine(repository, "tests", "Tutorials", "bin", "pending-" + Guid.NewGuid().ToString("N") + ".cfg");
        set.Invoke(null, new object[] { new ConfigFile(path, true), "review-check" });
        queue.Invoke(null, new object[] { "crit" });
        queue.Invoke(null, new object[] { "reviewbuffers" });
        queue.Invoke(null, new object[] { "reviewbuffers" });
        var items = (Queue<string>)pending.GetValue(null);
        if (items.Count != 2) throw new Exception("Repeated aiming duplicated the pending review explanation");
        if (!File.Exists(path)) throw new Exception("Pending explanations were not saved");
        set.Invoke(null, new object[] { new ConfigFile(path, false), "review-check" });
        items = (Queue<string>)pending.GetValue(null);
        if (!items.SequenceEqual(new[] { "crit", "reviewbuffers" })) throw new Exception("Pending review did not survive reload independently");
        acknowledge.Invoke(null, new object[] { "reviewbuffers" });
        set.Invoke(null, new object[] { new ConfigFile(path, false), "review-check" });
        queue.Invoke(null, new object[] { "reviewbuffers" });
        items = (Queue<string>)pending.GetValue(null);
        if (!items.SequenceEqual(new[] { "crit" })) throw new Exception("Acknowledged review reappeared or displaced another pending explanation");
        queue.Invoke(null, new object[] { "bindingtargets" });
        queue.Invoke(null, new object[] { "cooldowns" });
        queue.Invoke(null, new object[] { "bindingtargets" });
        queue.Invoke(null, new object[] { "cooldowns" });
        if (!items.SequenceEqual(new[] { "crit", "bindingtargets", "cooldowns" }))
            throw new Exception("Repeated aiming or binding use duplicated or displaced a second-combat explanation");
        set.Invoke(null, new object[] { new ConfigFile(path, false), "review-check" });
        items = (Queue<string>)pending.GetValue(null);
        if (!items.SequenceEqual(new[] { "crit", "bindingtargets", "cooldowns" }))
            throw new Exception("Second-combat explanations did not survive reload");
        acknowledge.Invoke(null, new object[] { "bindingtargets" });
        set.Invoke(null, new object[] { new ConfigFile(path, false), "review-check" });
        queue.Invoke(null, new object[] { "bindingtargets" });
        items = (Queue<string>)pending.GetValue(null);
        if (!items.SequenceEqual(new[] { "crit", "cooldowns" }))
            throw new Exception("Acknowledging targeting lost the independent cooldown explanation or repeated targeting");
        var topics = new[] { "creepingblight", "groundeffects", "reinforcements", "shields", "statuseffects", "auras", "teamattacks", "consumables", "seabreaches", "carver", "cooprevival", "atheneum" };
        foreach (string topic in topics) { queue.Invoke(null, new object[] { topic }); queue.Invoke(null, new object[] { topic }); }
        set.Invoke(null, new object[] { new ConfigFile(path, false), "review-check" });
        items = (Queue<string>)pending.GetValue(null);
        if (!items.SequenceEqual(new[] { "crit", "cooldowns" }.Concat(topics)))
            throw new Exception("First-encounter combat topics were duplicated, reordered or lost on reload");
        foreach (string topic in topics) acknowledge.Invoke(null, new object[] { topic });
        set.Invoke(null, new object[] { new ConfigFile(path, false), "review-check" });
        foreach (string topic in topics) queue.Invoke(null, new object[] { topic });
        items = (Queue<string>)pending.GetValue(null);
        if (!items.SequenceEqual(new[] { "crit", "cooldowns" })) throw new Exception("Acknowledged combat lessons reappeared");
        var migration = new ConfigFile(Path.ChangeExtension(path, ".migration.cfg"), true);
        migration.Bind("Tutorial progress", "Pending2.migration", "blight|groundeffects|reinforcements|blight");
        set.Invoke(null, new object[] { migration, "migration" });
        items = (Queue<string>)pending.GetValue(null);
        if (!items.SequenceEqual(new[] { "groundeffects", "reinforcements" }))
            throw new Exception("Legacy damage-only ground lesson did not migrate without duplicates");
        migration.Bind("Tutorial progress", "Explanations2.fish", "fish");
        migration.Bind("Tutorial progress", "Pending2.fish", "consumables|reinforcements");
        set.Invoke(null, new object[] { migration, "fish" });
        queue.Invoke(null, new object[] { "consumables" });
        items = (Queue<string>)pending.GetValue(null);
        if (!items.SequenceEqual(new[] { "reinforcements" })) throw new Exception("Fish teaching repeated general consumable controls");
        return 11;
    }
}
