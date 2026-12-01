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
            checks += CheckEndTurnGate(assembly);
            checks += CheckDialogs(assembly, repository);
            checks += CheckResultsState(assembly);
            checks += CheckSharedLives(assembly);
            Console.WriteLine("PASS: " + checks + " isolated-save, native target and pending explanation checks");
        }
        finally { field.SetValue(null, original); }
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

    private static int CheckDialogs(Assembly assembly, string repository)
    {
        var type = assembly.GetType("InkboundAccess.Screens.TutorialExplanations", true);
        var flags = BindingFlags.Static | BindingFlags.NonPublic;
        var set = type.GetMethod("SetProfile", flags);
        var queue = type.GetMethod("Queue", flags);
        var tip = type.GetMethod("FocusTip", flags);
        var show = type.GetMethod("Show", flags);
        var tick = type.GetMethod("Tick", flags);
        var close = type.GetMethod("Close", flags);
        var seen = type.GetMethod("Seen", flags);
        var key = type.GetField("_key", flags);
        var resolver = Message.LocalizationResolver;
        var log = assembly.GetType("InkboundAccess.Plugin").GetField("Log", flags);
        var previousLog = log.GetValue(null);
        log.SetValue(null, new BepInEx.Logging.ManualLogSource("TutorialDialogChecks"));
        string path = Path.Combine(repository, "tests", "Tutorials", "bin", "dialogs-" + Guid.NewGuid().ToString("N") + ".cfg");
        bool refreshed = false;
        // Loc.Has reads the loaded tables rather than the resolver.
        var tables = (Dictionary<string, Dictionary<string, string>>)typeof(LocalizationManager)
            .GetField("_fallbackTables", flags).GetValue(null);
        tables.TryGetValue("ui", out var previousTable);
        tables["ui"] = new[] { "panels", "tables", "areaattacks", "aimingmodes" }.ToDictionary(id => "tutorial.text." + id, id => id);
        Message.LocalizationResolver = (table, id) => id == "tutorial.text.panels"
            ? (refreshed ? "Refreshed row\nSecond row" : "First row\nSecond row") : id;
        int checks = 0;
        Action<bool, string> check = (value, reason) => { if (!value) throw new Exception(reason); checks++; };
        try
        {
            set.Invoke(null, new object[] { new ConfigFile(path, true), "dialogs" });
            var manager = new UIManager();
            Action flush = () => { manager.EndTick(); manager.BeginTick(); manager.EndTick(); manager.BeginTick(); };
            Action proceed = () => { ((Dialog)manager.ActiveRoot).ButtonRow.Children.OfType<Button>().Single().Activate(); flush(); };
            var root = new Panel("stats") { Label = "Stats" };
            int actions = 0, unmounts = 0;
            var original = root.Add(new Button("stats:original", () => actions++));
            root.OnUnmounted.Subscribe(e => unmounts++);
            manager.Add(root, announce: false, focusTarget: original);

            check((string)tip.Invoke(null, new object[] { root, original, false }) == "panels", "A game panel did not offer its controls");
            foreach (string id in new[] { "npcdialogue", "mainmenu", "modsettings", "tutorials", "events" })
            {
                var other = new Panel(id);
                check(tip.Invoke(null, new object[] { other, other.Add(new Button(id + ":button")), false }) == null,
                    "The panel tip appeared outside game panels: " + id);
            }
            check(tip.Invoke(null, new object[] { root, null, false }) == null, "The panel tip appeared without focus");

            show.Invoke(null, new object[] { "panels", root });
            var dialog = (Dialog)manager.ActiveRoot;
            var firstRow = dialog.GetContent()[0];
            var buttons = dialog.ButtonRow;
            check((string)key.GetValue(null) == "panels" && dialog.GetContent().Count() == 2 && manager.FocusedWidget == firstRow,
                "The tip did not open on its first row");
            var cover = new Panel("cover") { Layer = 1000 };
            cover.Add(new Button("cover:button"));
            manager.Add(cover, announce: false);
            tick.Invoke(null, new object[] { false });
            buttons.Children.OfType<Button>().Single().Activate(); flush();
            check(manager.ActiveRoot == cover && !(bool)seen.Invoke(null, new object[] { "panels" }), "A covered tutorial was acknowledged");
            refreshed = true;
            tick.Invoke(null, new object[] { false });
            check(firstRow.Label.Get() == "First row", "A covered tutorial refreshed under its modal");
            manager.Remove(cover.Id, destroy: true, announce: false);
            tick.Invoke(null, new object[] { false });
            check(manager.ActiveRoot == dialog && dialog.GetContent()[0] == firstRow && dialog.ButtonRow == buttons
                && firstRow.Label.Get() == "Refreshed row", "Returning to a tutorial did not refresh it in place");
            proceed();
            check(manager.ActiveRoot == root && manager.FocusedWidget == original && actions == 0 && unmounts == 0,
                "Continue lost focus or changed the panel underneath");
            check(tip.Invoke(null, new object[] { root, original, false }) == null, "An acknowledged tip was offered again");
            set.Invoke(null, new object[] { new ConfigFile(path, false), "dialogs" });
            check((bool)seen.Invoke(null, new object[] { "panels" }), "An acknowledged tip was lost on reload");

            var table = root.Add(new DataTable("stats:table"));
            check((string)tip.Invoke(null, new object[] { root, table, false }) == "tables", "A focused table did not offer its controls");
            show.Invoke(null, new object[] { "tables", root });
            proceed();
            check(tip.Invoke(null, new object[] { root, table, false }) == null, "The table tip repeated");

            // Hazard audio follows area attacks directly, and each keeps its own progress.
            queue.Invoke(null, new object[] { "areaattacks" });
            queue.Invoke(null, new object[] { "hazardaudio" });
            show.Invoke(null, new object[] { "areaattacks", root });
            string first = manager.ActiveRoot.EffectiveFocusKey;
            proceed();
            check(manager.ActiveRoot.EffectiveFocusKey != first, "Hazard audio would not speak its title");
            check((string)key.GetValue(null) == "hazardaudio" && manager.ActiveRoot is Dialog, "Hazard audio did not follow area attacks");
            check(manager.FocusedWidget == ((Dialog)manager.ActiveRoot).GetContent()[0], "Hazard audio did not open on its first row");
            set.Invoke(null, new object[] { new ConfigFile(path, false), "dialogs" });
            check((bool)seen.Invoke(null, new object[] { "areaattacks" }) && !(bool)seen.Invoke(null, new object[] { "hazardaudio" }),
                "Quitting between the two lost or skipped one");
            show.Invoke(null, new object[] { "hazardaudio", root });
            proceed();
            check(manager.ActiveRoot == root && (bool)seen.Invoke(null, new object[] { "hazardaudio" }), "Hazard audio did not finish the pair");

            show.Invoke(null, new object[] { "aimingmodes", root });
            root.RemoveFromParent(destroy: true);
            check(!(bool)tick.Invoke(null, new object[] { false }) && key.GetValue(null) == null, "A tutorial outlived its screen");
        }
        finally
        {
            close.Invoke(null, null); Message.LocalizationResolver = resolver; log.SetValue(null, previousLog);
            if (previousTable == null) tables.Remove("ui"); else tables["ui"] = previousTable;
        }
        return checks;
    }

    private static int CheckEndTurnGate(Assembly assembly)
    {
        var flags = BindingFlags.Static | BindingFlags.NonPublic;
        var gate = assembly.GetType("InkboundAccess.Screens.ModTutorialScreen", true).GetMethod("BlockEndTurn", flags);
        if ((bool)gate.Invoke(null, null)) throw new Exception("Uninitialized tutorials block End turn");
        if (!Calls(assembly.GetType("InkboundAccess.Screens.HudMenu", true).GetMethod("ToggleTurn", flags), gate))
            throw new Exception("End turn does not check for a first binding");
        foreach (var pair in new[] {
            new[] { "InkboundAccess.Combat.CursorTargeting", "Begin" },
            new[] { "InkboundAccess.Exploration.ScannerMovement", "InteractHere" },
            new[] { "InkboundAccess.Screens.EquipmentHud", "ConfirmPendingConsumable" },
            new[] { "InkboundAccess.Screens.EquipmentHud", "ActivateBinding" } })
            if (Calls(assembly.GetType(pair[0], true).GetMethod(pair[1], flags), gate))
                throw new Exception("Tutorials block more than End turn: " + pair[1]);
        return 6;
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
        var acknowledge = type.GetMethod("Acknowledge", flags);
        var seen = type.GetMethod("Seen", flags);
        var pending = type.GetField("Pending", flags);
        string path = Path.Combine(repository, "tests", "Tutorials", "bin", "pending-" + Guid.NewGuid().ToString("N") + ".cfg");
        int checks = 0;
        Action<string, string[]> expect = (reason, keys) =>
        {
            if (!((IEnumerable<string>)pending.GetValue(null)).SequenceEqual(keys)) throw new Exception(reason);
            checks++;
        };
        Action reload = () => set.Invoke(null, new object[] { new ConfigFile(path, false), "check" });
        set.Invoke(null, new object[] { new ConfigFile(path, true), "check" });
        foreach (string id in new[] { "crit", "reviewbuffers", "crit", "reviewbuffers" }) queue.Invoke(null, new object[] { id });
        expect("Repeated triggers duplicated a tutorial", new[] { "crit", "reviewbuffers" });
        reload();
        expect("Pending tutorials did not survive reload", new[] { "crit", "reviewbuffers" });
        acknowledge.Invoke(null, new object[] { "reviewbuffers" });
        reload();
        queue.Invoke(null, new object[] { "reviewbuffers" });
        expect("An acknowledged tutorial returned or displaced another", new[] { "crit" });

        var migration = new ConfigFile(Path.ChangeExtension(path, ".migration.cfg"), true);
        migration.Bind("Tutorial progress", "Pending2.old", "creepingblight|groundeffects|attackareas|shields|attackareas|fish");
        set.Invoke(null, new object[] { migration, "old" });
        expect("Old pending tutorials did not migrate", new[] { "areaattacks", "hazardaudio", "fish" });
        migration.Bind("Tutorial progress", "Explanations2.read", "attackareas|groundeffects|screen.stats");
        migration.Bind("Tutorial progress", "Pending2.read", "attackareas|crit");
        for (int i = 0; i < 2; i++)
        {
            set.Invoke(null, new object[] { migration, "read" });
            expect("A tutorial read in the old format returned", new[] { "crit" });
            foreach (string id in new[] { "areaattacks", "hazardaudio", "groundhazards", "stats", "panels", "attackareas", "screen.stats" })
                if (!(bool)seen.Invoke(null, new object[] { id })) throw new Exception("Old acknowledgement was lost: " + id);
        }
        return checks;
    }
}
