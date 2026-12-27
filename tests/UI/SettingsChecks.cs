using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx.Configuration;
using BepInEx.Logging;
using InkboundAccess;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using NodeUI;
using NodeUI.Widgets;
using UnityEngine.InputSystem;
using InputBinding = NodeUI.InputBinding;

internal static class SettingsBootstrap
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
        try { Console.WriteLine(Assembly.GetExecutingAssembly().GetType("SettingsChecks").GetMethod("Run").Invoke(null, new object[] { args[1] })); }
        catch (Exception error) { Console.Error.WriteLine(error); Environment.ExitCode = 1; }
    }
}

public static class SettingsChecks
{
    const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
    static int Checks;
    static void Check(bool condition, string message) { if (!condition) throw new Exception(message); Checks++; }
    static object Call(Type type, string method, params object[] args) => type.GetMethod(method, Static).Invoke(null, args);
    static InputBinding Binding(string id, int slot) => (InputBinding)Call(typeof(ModInput), "GetActionBinding", id, slot);
    static void Save(string id, Key key, int slot) => Call(typeof(ModInput), "SaveBinding", id, key == Key.None ? null : new InputBinding { Key = key }, false, slot);
    static void SetInput(object input, string property, object value) => input.GetType().GetProperty(property).GetSetMethod(true).Invoke(input, new[] { value });
    static void SendKey(UIManager manager, Key key)
    {
        foreach (var phase in new[] { InputPhase.Press, InputPhase.Release })
        {
            var e = new KeyboardInput(); SetInput(e, "Key", key); SetInput(e, "Phase", phase); manager.Dispatch(e);
        }
    }
    static void Char(UIManager manager, string text)
    {
        var e = new CharInputEvent(); SetInput(e, "Text", text); manager.DispatchChar(e);
    }

    public static string Run(string repository)
    {
        var logField = typeof(Plugin).GetField("Log", Static);
        logField.SetValue(null, new ManualLogSource("SettingsChecks"));
        var tables = (Dictionary<string, Dictionary<string, string>>)typeof(LocalizationManager).GetField("_fallbackTables", Static).GetValue(null);
        tables["ui"] = Directory.GetFiles(Path.Combine(repository, "assets/locale/en-US"), "*.json")
            .SelectMany(file => (Dictionary<string, object>)Json.Parse(File.ReadAllText(file)))
            .ToDictionary(p => p.Key, p => (string)p.Value);
        Message.LocalizationResolver = LocalizationManager.Get;
        typeof(Plugin).Assembly.GetType("InkboundAccess.UI.NodeAdapter").GetMethod("Initialize",
            BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
        string prefix = Path.Combine(repository, "tests/UI/bin/settings-" + Guid.NewGuid().ToString("N"));
        var config = new ConfigFile(prefix + ".cfg", false);
        var preferences = typeof(Plugin).Assembly.GetType("InkboundAccess.UI.UIPreferences");
        Call(preferences, "Initialize", config);
        Check(config[new ConfigDefinition("UI navigation", "TokenSplitLength")].DefaultValue.Equals(120),
            "Review sections default to 120 characters");
        void Set(string section, string key, object value) => config[new ConfigDefinition(section, key)].BoxedValue = value;
        try
        {
            var manager = new UIManager();
            var root = new Panel("settings-checks");
            var button = root.Add(new Button("button") { Label = "Label", Description = "Tooltip", Value = "Value" });
            var slider = root.Add(new Slider("slider") { Label = "Amount", Description = "Slider tooltip" });
            manager.Add(root, announce: false);
            Check(button.BuildSpeech().Contains("button") && button.BuildSpeech().Contains("Tooltip"), "Default announcements");
            button.QuickNav(Key.A);
            var shortcut = new[] { SpeechElement.Shortcut };
            Check(button.BuildSpeech(shortcut) == "Alt+A", "Quick Nav shortcut speech defaults on");
            Set("UI Shortcut", "Enabled", false);
            Check(button.BuildSpeech(shortcut) == "" && root.GetBinding("QuickNav.A") != null,
                "Turning off shortcut speech must preserve the binding");
            Set("UI Shortcut", "Enabled", true);
            button.ClearQuickNav();
            Set("UI Role", "button", false);
            Check(!button.BuildSpeech().Contains("button") && slider.BuildSpeech().Contains("slider"), "Role override scoped by control type");
            Check(!config.Any(p => p.Key.Section == "UI Description" && p.Key.Key != "Enabled"), "Tooltip preference is global only");
            Set("UI Description", "Enabled", false);
            Check(!slider.BuildSpeech().Contains("Slider tooltip"), "Global tooltip gate");
            Set("UI Description", "Enabled", true);
            Set("UI Role", "Enabled", false);
            Check(!slider.BuildSpeech().Contains("slider"), "Global role gate");
            Set("UI Role", "Enabled", true);
            button.Speech.Role = false; Set("UI Role", "button", true);
            Check(!button.BuildSpeech().Contains("button"), "Keep widget-specific speech defaults");
            var list = root.Add(new ListWidget("positions"));
            var positioned = list.Add(new Button("positioned") { Label = "Positioned" });
            list.Add(new Slider("position-other"));
            Check(positioned.BuildSpeech(new[] { SpeechElement.Position }) == "1 of 2", "Default position announcement");
            Check(!config.Any(p => p.Key.Section == "UI Position" && p.Key.Key != "Enabled"), "Position preference is global only");
            Set("UI Position", "Enabled", false);
            Check(list.Children[1].BuildSpeech(new[] { SpeechElement.Position }) == "", "Global position gate");

            var tree = root.Add(new Tree("tree"));
            var category = tree.Add(new Item("category") { Label = "Group" });
            var first = category.Add(new Button("first") { Label = "Alpha" });
            var second = category.Add(new Button("second") { Label = "Beta", Description = "Distinctive tooltip" });
            var other = tree.Add(new Item("other") { Label = "Alpine" });
            manager.SetFocus(category, announce: false, exact: true);
            Set("UI navigation", "SimplifyTreeNavigation", true);
            tree.ExpandCurrent(); Check(manager.FocusedWidget == first && category.Expanded, "Simplified expand enters");
            tree.CollapseCurrent(); Check(manager.FocusedWidget == category && !category.Expanded, "Simplified left collapses parent");
            Set("UI navigation", "SimplifyTreeNavigation", false);
            tree.ExpandCurrent(); Check(manager.FocusedWidget == category && category.Expanded, "Standard expand stays on category");
            Check(category.GetState().Contains("2"), "Child count enabled");
            Set("UI navigation", "SpeakTreeItemCount", false);
            Check(!category.GetState().Contains("2"), "Child count disabled");
            manager.SetFocus(first, announce: false);
            tree.NavigateToLast(); Check(manager.FocusedWidget == second, "Level End");
            Set("UI navigation", "TreeHomeEndCurrentDepth", false);
            tree.NavigateToLast(); Check(manager.FocusedWidget == other, "Whole-tree End");
            tree.NavigateTreeEdge(1); Check(manager.FocusedWidget == category, "Control+Home semantics");
            var tabs = root.Add(new TabControl("tabs"));
            var page = tabs.AddPage(new TabPage("page")); page.Add(new Button("pagebutton"));
            Check(tabs.GetDefaultChild() == page, "Civ default enters page");
            Set("UI navigation", "FocusTabStripOnFirstEntry", true);
            Check(tabs.GetDefaultChild() == tabs.TabStrip, "Tab-strip preference");
            manager.SetFocus(page.Children[0], announce: false, exact: true);
            Check(manager.FocusedWidget == page.Children[0], "Explicit page target keeps precedence over tab-entry preference");

            manager.SetFocus(category, announce: false, exact: true);
            Char(manager, "b"); Check(manager.FocusedWidget == second, "Type-to-find labels");
            SendKey(manager, Key.Backspace); manager.SetFocus(category, announce: false, exact: true); Char(manager, "a");
            Check(manager.FocusedWidget == first, "Reference focus-depth ranking precedes breadth-first order");
            Char(manager, "a"); Check(manager.FocusedWidget == second, "Repeated-letter cycling keeps weaker matches reachable");
            SendKey(manager, Key.UpArrow); Check(manager.FocusedWidget == first, "Arrow result navigation");
            Check(!config.Any(p => p.Key.Section == "UI navigation" && p.Key.Key.Contains("Search")), "No search settings registered");
            for (int i = 0; i < 120; i++) { manager.BeginTick(); manager.EndTick(); }
            SendKey(manager, Key.DownArrow); Check(manager.FocusedWidget == second, "Search remains active until manually cleared");
            int closes = 0;
            root.Bind(new InputBinding { Id = "FixtureClose", Key = Key.Escape, Action = e => { e.Prevent(); closes++; } });
            SendKey(manager, Key.Escape); Check(closes == 0, "Escape clears query before closing UI");
            SendKey(manager, Key.Escape); Check(closes == 1, "Next Escape reaches normal close binding");
            Char(manager, "Distinctive");
            Check(manager.FocusedWidget == second, "Tooltip matches");
            SendKey(manager, Key.Escape);
            manager.SetFocus(first, announce: false);
            Char(manager, "b"); Check(manager.FocusedWidget == second, "New query starts after manual clearing");
            SendKey(manager, Key.Backspace);
            SendKey(manager, Key.UpArrow); Check(manager.FocusedWidget == first, "Empty query restores normal row navigation");
            Check(TextUtil.ReviewSections("First sentence. Second sentence.\nThird line.", 20).SequenceEqual(new[] { "First sentence.", "Second sentence.", "Third line." }), "Sentence-preserving review sections");

            var speech = typeof(InkboundAccess.Speech.ScreenReader);
            Check((IntPtr)speech.GetField("_context", Static).GetValue(null) == IntPtr.Zero, "Speech fixture has no Prism context");
            Call(speech, "InitializeSettings", config);
            Check((string)Call(speech, "get_Output") == "auto", "Speech settings load without a Prism context");
            var background = config.Bind("Speech", "SpeakWhileUnfocused", true, "");
            speech.GetField("SpeakWhileUnfocused", Static).SetValue(null, background);
            Check((bool)Call(speech, "CanSpeak", false), "Background speech defaults on");
            background.Value = false;
            Check(!(bool)Call(speech, "CanSpeak", false) && (bool)Call(speech, "CanSpeak", true), "Focus speech gate");
            background.Value = true;

            typeof(ModInput).GetProperty("GameBindingsFile").GetSetMethod(true).Invoke(null, new object[] { prefix + ".json" });
            ModInput.RegisterGameAction(new InputBinding { Id = "ScannerMoveToTarget", Description = "scanner.action.ScannerMoveToTarget",
                Key = Key.Home, AlternateKey = Key.Slash, Action = e => { } });
            ModInput.LoadGameBindings();
            Check(Binding("ScannerMoveToTarget", 0).Key == Key.Home && Binding("ScannerMoveToTarget", 1).Key == Key.Slash, "Default scanner chords");
            var settings = typeof(Plugin).Assembly.GetType("InkboundAccess.Screens.ModSettingsScreen");
            Set("Speech", "Output", "Unavailable reader");
            var speechGroup = new Item("fixture:speech");
            settings.GetField("_speech", Static).SetValue(null, speechGroup);
            Call(settings, "BuildSpeech");
            var output = (Dropdown)speechGroup.Children.First();
            Check(output.GetDescription() == "" && string.IsNullOrEmpty(output.Options.Single(o => o.Id == "Unavailable reader").Description.Get()),
                "Named output and saved unavailable option omit repeated help");
            speechGroup.SetExpanded(true, silent: true);
            Check(output.SetSelected("auto"), "Switch from a named output to Automatic");
            Check(output.GetDescription().StartsWith("Current output:") && !string.IsNullOrEmpty(output.Options.First().Description.Get()),
                "Automatic reports current output and retains its option explanation");
            settings.GetField("_speech", Static).SetValue(null, null);
            settings.GetField("_output", Static).SetValue(null, null);
            var controls = new Panel("fixture:controls");
            Call(settings, "BuildControls", controls);
            var actionRow = controls.Children.First(w => w.Id == "modsettings:binding:ScannerMoveToTarget");
            Check(actionRow.GetLabel() == "Place cursor on scanner target:\nPrimary binding: Home\nSecondary binding: Slash",
                "Action labels include both current bindings");
            Check(actionRow.Children[0].GetLabel() == "Primary binding" && actionRow.Children[1].GetLabel() == "Secondary binding",
                "Slot rows use primary and secondary names");
            string KeyName(Key key) => (string)Call(typeof(KeyboardInput).Assembly.GetType("NodeUI.KeyboardScope"), "KeyName", key);
            Check(KeyName(Key.Backslash) == "Backslash" && KeyName(Key.LeftBracket) == "Left bracket"
                && KeyName(Key.RightBracket) == "Right bracket", "Symbol keys use localized words");
            Check((string)Call(typeof(KeyboardInput).Assembly.GetType("NodeUI.KeyboardScope"), "ChordText", new InputBinding { Key = Key.Numpad1, Ctrl = true }) == "Control+Numpad 1",
                "Modified numpad chords retain the keypad distinction");
            File.WriteAllText(prefix + ".json", "{\"metadata\":\"keep\",\"GameActions\":{\"UnknownAction\":false,\"ScannerMoveToTarget\":{\"Binding1\":false,\"Binding2\":{\"Key\":\"F7\"}}}}");
            ModInput.LoadGameBindings();
            Check(Binding("ScannerMoveToTarget", 0) == null && Binding("ScannerMoveToTarget", 1).Key == Key.F7, "Both current binding slots load");
            Save("ScannerMoveToTarget", Key.F11, 1);
            Check(Binding("ScannerMoveToTarget", 0) == null && Binding("ScannerMoveToTarget", 1).Key == Key.F11, "Secondary save keeps primary unbound");
            ModInput.LoadGameBindings(); Check(Binding("ScannerMoveToTarget", 1).Key == Key.F11, "Secondary persists");
            Save("ScannerMoveToTarget", Key.F10, 0);
            var delegated = root.Add(new Button("delegated"));
            int activated = 0;
            delegated.BindGameAction("ScannerMoveToTarget", e => { e.Prevent(); activated++; });
            manager.SetFocus(delegated, announce: false);
            SendKey(manager, Key.F10); SendKey(manager, Key.F11); Check(activated == 2, "Both delegated chords dispatch");
            Save("ScannerMoveToTarget", Key.F9, 1);
            SendKey(manager, Key.F11); Check(activated == 2, "Old secondary disappears from mounted scope");
            SendKey(manager, Key.F9); Check(activated == 3, "New secondary applies to mounted scope");
            Save("ScannerMoveToTarget", Key.None, 1);
            Check(Binding("ScannerMoveToTarget", 1) == null && Binding("ScannerMoveToTarget", 0).Key == Key.F10, "Unbind only selected slot");
            Check(actionRow.GetLabel().Contains("Primary binding: F10\nSecondary binding: Unbound"),
                "Existing action labels follow changed and cleared bindings");
            Call(typeof(ModInput), "ResetBindings");
            Check(Binding("ScannerMoveToTarget", 0).Key == Key.Home && Binding("ScannerMoveToTarget", 1).Key == Key.Slash, "Reset both defaults");
            Check(actionRow.GetLabel().Contains("Primary binding: Home\nSecondary binding: Slash"), "Existing action labels follow reset");
            var stored = (Dictionary<string, object>)Json.Parse(File.ReadAllText(prefix + ".json"));
            Check((string)stored["metadata"] == "keep" && ((Dictionary<string, object>)stored["GameActions"]).ContainsKey("UnknownAction"), "Reset preserves unknown data");
            File.WriteAllText(prefix + ".json", "invalid");
            bool refused = false; try { Save("ScannerMoveToTarget", Key.F9, 1); } catch { refused = true; }
            Check(refused && File.ReadAllText(prefix + ".json") == "invalid", "Malformed bindings not overwritten");
            var sonar = typeof(Plugin).Assembly.GetType("InkboundAccess.Exploration.SonarSystem");
            var scanItemType = typeof(Plugin).Assembly.GetType("InkboundAccess.Exploration.ScanItem");
            object Zone(string node)
            {
                var item = Activator.CreateInstance(scanItemType, true);
                scanItemType.GetField("IsZone").SetValue(item, true);
                ((List<string>)scanItemType.GetField("Nodes").GetValue(item)).Add(node);
                return item;
            }
            Check((string)Call(sonar, "CategoryOf", Zone("travel.passages")) == "Travel", "Passage zones use travel sonar");
            Check((string)Call(sonar, "CategoryOf", Zone("environment.rooms")) == null, "Room zones remain silent");
            Check((string)Call(sonar, "CategoryOf", Zone("combat.areas")) == null, "Combat zones remain outside object sonar");
            CheckPositionSettings(config, root);
            CheckSonar(config, manager, root, prefix);
            CheckSonarPlayback(repository, config);
            CheckEventSettings(config, prefix, root, manager);
            CheckHazardSettings(config, root, manager);
            CheckCategoryResets(config, settings);
            CheckLogging(config, settings, prefix);
            return "PASS: " + Checks + " settings, announcement, navigation and dual-binding checks; no game launch or speech.";
        }
        finally
        {
            foreach (string extension in new[] { ".cfg", ".json", ".json.bak", ".json.tmp" }) if (File.Exists(prefix + extension)) File.Delete(prefix + extension);
        }
    }

    static void CheckLogging(ConfigFile config, Type settings, string prefix)
    {
        var logger = typeof(Plugin).Assembly.GetType("InkboundAccess.ModLog");
        using var host = new ManualLogSource("LoggingChecks");
        var output = new List<string>();
        host.LogEvent += (sender, args) => output.Add(args.Data.ToString());
        string directory = prefix + "-logs";
        string current = Path.Combine(directory, "current.log");
        Directory.CreateDirectory(directory);
        using (var file = File.Create(current)) file.SetLength(5 * 1024 * 1024);
        try
        {
            var source = (ManualLogSource)Call(logger, "Start", host, config, directory);
            Call(logger, "WatchSettings");
            var entry = config[new ConfigDefinition("Diagnostics", "LoggingLevel")];
            var tree = new Tree("logging");
            Call(settings, "AddEntry", tree, entry);
            var level = (Dropdown)tree.Children.Single();
            Check(level.GetLabel() == "Logging level" && level.GetValue() == "Trace", "Beta logging default");
            int count = 0;
            foreach (string name in new[] { "Error", "Warning", "Info", "Debug", "Trace" })
            {
                Check(level.SetSelected(name) && entry.BoxedValue.ToString() == name, "Set logging to " + name);
                output.Clear();
                source.LogError("error" + name);
                source.LogWarning("warning" + name);
                source.LogInfo("info");
                source.LogDebug("debug");
                Call(logger, "Trace", "trace");
                Check(output.Count == ++count, "Cumulative threshold " + name);
            }
            source.LogDebug("Say: private message");
            source.LogWarning("repeat");
            source.LogWarning("repeat");
            Check(output.Count(line => line == "repeat") == 1, "Repeated warning suppressed");
            Call(logger, "Stop");
            var text = File.ReadAllText(current);
            Check(text.Contains("[Trace] trace") && text.Contains("Suppressed 1") && !text.Contains("private message")
                && !output.Any(line => line.Contains("private message")), "Trace, duplicate summary and speech privacy");
            Check(File.Exists(Path.Combine(directory, "previous-1.log")), "Full log rotated");
        }
        finally
        {
            Call(logger, "Stop");
            File.Delete(current);
            File.Delete(Path.Combine(directory, "previous-1.log"));
            Directory.Delete(directory);
        }
    }

    static void CheckPositionSettings(ConfigFile config, Panel root)
    {
        var assembly = typeof(Plugin).Assembly;
        var settings = assembly.GetType("InkboundAccess.Exploration.PositionReadout");
        var screen = assembly.GetType("InkboundAccess.Screens.ModSettingsScreen");
        Call(settings, "Initialize", config);
        var tree = root.Add(new Tree("position-settings-checks"));
        var cardinal = config[new ConfigDefinition("Navigation", "CardinalDirections")];
        var shorten = config[new ConfigDefinition("Navigation", "ShortenDirections")];
        Call(screen, "AddEntry", tree, cardinal);
        Call(screen, "AddEntry", tree, shorten);
        var dropdown = (Dropdown)tree.Children[0];
        var checkbox = (Checkbox)tree.Children[1];
        var describe = settings.GetMethod("Describe", Static, null, new[] { typeof(double), typeof(double), typeof(bool) }, null);
        string Read(bool gridAiming = false) => (string)describe.Invoke(null, new object[] { -4d, 5d, gridAiming });
        Check(dropdown.GetLabel() == "Relative coordinates"
            && dropdown.Options.Select(option => option.Id).SequenceEqual(new[] { "Off", "GridAimingOnly", "Always" }),
            "Relative coordinates offers the three modes in order");
        Check(dropdown.GetValue() == "Always" && checkbox.IsChecked && Read() == "-4, 5" && Read(true) == "-4, 5",
            "Coordinates initially apply in both contexts");
        Check(dropdown.SetSelected("GridAimingOnly") && Read().EndsWith(" NW") && Read(true) == "-4, 5",
            "Grid aiming only preserves compass readouts outside grid aiming");
        Check(dropdown.SetSelected("Off") && dropdown.GetValue() == "Off" && Read().EndsWith(" NW") && Read(true).EndsWith(" NW"),
            "Off uses compass and distance in both contexts");
        Check(dropdown.SetSelected("Always") && dropdown.GetValue() == "Always" && Read() == "-4, 5" && Read(true) == "-4, 5",
            "Always uses coordinates in both contexts");
        Check(checkbox.Toggle() && Read() == "-4, 5", "Shorten directions does not affect coordinates");
        Check(dropdown.SetSelected("Off") && Read().EndsWith(" northwest"), "Shorten directions still affects compass readouts");
        cardinal.BoxedValue = cardinal.DefaultValue;
        shorten.BoxedValue = shorten.DefaultValue;
        Check(dropdown.GetValue() == "Always" && checkbox.IsChecked && Read() == "-4, 5" && Read(true) == "-4, 5",
            "Mounted settings and readouts reflect reset values");
    }

    static void CheckCategoryResets(ConfigFile config, Type screen)
    {
        var manager = new UIManager();
        Call(screen.Assembly.GetType("InkboundAccess.Events.GameEventLog"), "InitializeSettings", config);
        Call(screen.Assembly.GetType("InkboundAccess.Exploration.SonarSettings"), "Initialize", config);
        Call(screen.Assembly.GetType("InkboundAccess.Screens.ChatScreen"), "InitializeSettings", config);
        screen.GetField("_config", Static).SetValue(null, config);
        screen.GetField("_master", Static).SetValue(null, config.Bind("Mod audio", "MasterVolume", 1f,
            new ConfigDescription("", new AcceptableValueRange<float>(0, 1))));
        var movement = screen.Assembly.GetType("InkboundAccess.Exploration.NavigationCursor")
            .GetNestedType("MovementSettings", BindingFlags.NonPublic);
        void BindSecondary(ConfigFile file) => Activator.CreateInstance(movement,
            BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { file, "CursorFine", false }, null);
        Activator.CreateInstance(movement, BindingFlags.Instance | BindingFlags.NonPublic, null,
            new object[] { config, "Cursor", true }, null);
        var primaryExplore = config[new ConfigDefinition("Navigation", "CursorExplorationSpeed")];
        var primaryCombat = config[new ConfigDefinition("Navigation", "CursorCombatSpeed")];
        Check(primaryExplore.BoxedValue.Equals(6f) && primaryCombat.BoxedValue.Equals(4f),
            "Primary movement defaults to 6 m/s exploring and 4 m/s in combat");
        primaryExplore.BoxedValue = 2f;
        primaryCombat.BoxedValue = 1f;
        config.Bind("Navigation", "CursorFineSpeed", 1.7f);
        BindSecondary(config);
        var explore = new ConfigDefinition("Navigation", "CursorFineExplorationSpeed");
        var combat = new ConfigDefinition("Navigation", "CursorFineCombatSpeed");
        Check(config[explore].BoxedValue.Equals(1.7f) && config[combat].BoxedValue.Equals(1.7f),
            "Existing secondary speed initializes both contexts");
        config[combat].BoxedValue = 2f;
        config.Save();
        var restored = new ConfigFile(config.ConfigFilePath, false);
        BindSecondary(restored);
        Check(restored[explore].BoxedValue.Equals(1.7f) && restored[combat].BoxedValue.Equals(2f),
            "Independent secondary speeds survive reload");
        Call(screen, "Open");
        var tree = manager.Get("modsettings:tree");
        foreach (var group in tree.Walk().OfType<Item>())
            Check(group.Children.Last() is Button button && button.GetLabel() == "Reset to defaults", "Missing reset in " + group.Id);

        void Reset(Widget group, bool cancel = false)
        {
            var reset = group.Children.Last();
            manager.SetFocus(reset, announce: false);
            SendKey(manager, Key.Enter);
            manager.BeginTick(); manager.EndTick();
            Check(manager.ActiveRoot.Id == "modsettings:dialog", "Confirm reset for " + group.Id + " got " + manager.FocusedWidget.Id);
            SendKey(manager, cancel ? Key.Escape : Key.Enter);
            manager.BeginTick(); manager.EndTick();
            Check(manager.FocusedWidget == reset, "Focus returns to " + reset.Id);
        }
        var navigation = (Item)manager.Get("modsettings:tree:navigation");
        navigation.SetExpanded(true, silent: true);
        var continuous = (Checkbox)manager.Get("modsettings:value:Navigation:CursorFineContinuous");
        var outside = manager.Get("modsettings:value:Navigation:CursorFineExplorationSpeed");
        var inside = manager.Get("modsettings:value:Navigation:CursorFineCombatSpeed");
        Check(outside.IsHidden() && inside.IsHidden(), "Stepped secondary movement hides both speeds");
        Check(continuous.Toggle() && !outside.IsHidden() && !inside.IsHidden(),
            "Continuous secondary movement exposes both speeds");
        Reset(navigation);
        Check(primaryExplore.BoxedValue.Equals(6f) && primaryCombat.BoxedValue.Equals(4f),
            "Navigation restores primary exploration and combat speeds");
        Check(config[explore].BoxedValue.Equals(1f) && config[combat].BoxedValue.Equals(1f),
            "Navigation resets both secondary speeds to one meter per second");
        var announcements = (Item)manager.Get("modsettings:tree:announcements");
        var events = (Item)manager.Get(announcements.Id + ":events");
        announcements.SetExpanded(true, silent: true);
        events.SetExpanded(true, silent: true);
        var details = config[new ConfigDefinition("Events log", "PanelDetails")];
        var chat = config.First(p => p.Key.Section == "Chat announcements").Value;
        var audio = config[new ConfigDefinition("Chat audio", "ChatLocalVolume")];
        details.BoxedValue = false;
        chat.BoxedValue = Enum.Parse(chat.DefaultValue.GetType(), "Disabled");
        audio.BoxedValue = .3f;
        Reset(events, cancel: true);
        Check(!(bool)details.BoxedValue, "Cancel keeps edits");
        Reset(events);
        Check((bool)details.BoxedValue && chat.BoxedValue.ToString() == "Disabled", "Events reset keeps chat");
        details.BoxedValue = false;
        Reset(announcements);
        Check((bool)details.BoxedValue && chat.BoxedValue.Equals(chat.DefaultValue) && audio.BoxedValue.Equals(.3f),
            "Announcements reset includes both branches and keeps audio");

        var cues = (Item)manager.Get("modsettings:tree:audio");
        var sonar = (Item)manager.Get(cues.Id + ":sonar");
        cues.SetExpanded(true, silent: true);
        sonar.SetExpanded(true, silent: true);
        var selector = (Dropdown)sonar.Children[0];
        selector.SetSelected("Combat");
        var enemies = (Item)manager.Get("modsettings:sonar:Combat:Enemies");
        enemies.SetExpanded(true, silent: true);
        ConfigEntryBase Volume(string section) => config[new ConfigDefinition("Object sonar profile " + section, "Volume")];
        Volume("Combat Enemies").BoxedValue = .7f;
        Volume("Combat").BoxedValue = .4f;
        Volume("Run").BoxedValue = .2f;
        Reset(enemies);
        Check(Volume("Combat Enemies").BoxedValue.Equals(-1f) && Volume("Combat").BoxedValue.Equals(.4f),
            "Sonar category returns to inherited volume without changing the profile");
        Reset(sonar);
        Check(Volume("Combat").BoxedValue.Equals(Volume("Combat").DefaultValue) && Volume("Run").BoxedValue.Equals(.2f),
            "Sonar resets only the selected profile");
        Reset(cues);
        Check(Volume("Run").BoxedValue.Equals(Volume("Run").DefaultValue) && audio.BoxedValue.Equals(1f),
            "Audio resets all profiles and chat volumes");

        File.WriteAllText(ModInput.GameBindingsFile, "{}");
        Save("ScannerMoveToTarget", Key.F10, 0);
        Save("ScannerMoveToTarget", Key.None, 1);
        var controls = (Item)manager.Get("modsettings:tree:controls");
        controls.SetExpanded(true, silent: true);
        var action = (Item)manager.Get("modsettings:binding:ScannerMoveToTarget");
        action.SetExpanded(true, silent: true);
        Reset(action);
        Check(Binding("ScannerMoveToTarget", 0).Key == Key.Home && Binding("ScannerMoveToTarget", 1).Key == Key.Slash,
            "Action reset restores both slots");
        Call(screen, "Close");
    }

    static void CheckHazardSettings(ConfigFile config, Panel root, UIManager manager)
    {
        var assembly = typeof(Plugin).Assembly;
        var system = assembly.GetType("InkboundAccess.Exploration.HazardAudioSystem");
        var screen = assembly.GetType("InkboundAccess.Screens.ModSettingsScreen");
        Call(system, "Initialize", config);
        ConfigEntryBase Entry(string key) => config[new ConfigDefinition("Hazard audio", key)];
        Call(assembly.GetType("InkboundAccess.Exploration.WallToneSystem"), "Initialize", config);
        var wallMode = config[new ConfigDefinition("Wall tones", "WallToneMode")];
        var walls = root.Add(new Tree("wall-settings-checks"));
        Call(screen, "AddEntry", walls, wallMode);
        Check(wallMode.BoxedValue.ToString() == "WhileMoving" && walls.Children.Single() is Dropdown modes
            && modes.Options.Count == 3, "Wall tones default to movement with three choices");
        var wallRange = config[new ConfigDefinition("Wall tones", "Range")];
        Check(wallRange.BoxedValue.Equals(6.072f) && wallRange.DefaultValue.Equals(6.072f), "Wall tone range matches saved audio tuning");
        Check(config[new ConfigDefinition("Wall tones", "Volume")].DefaultValue.Equals(.4f), "Walls start at 40 percent");
        Check(Entry("Volume").DefaultValue.Equals(1f) && Entry("TransitionVolume").DefaultValue.Equals(.75f)
            && Entry("OutsideGuidanceVolume").DefaultValue.Equals(.35f) && Entry("InsideGuidanceVolume").DefaultValue.Equals(1f),
            "Hazard mix preserves inside guidance and reduces continuous sounds");
        Check(Entry("OutsideMode").BoxedValue.ToString() == "Tones", "Hazard outside defaults to sizzles");
        Check(Entry("InsideMode").BoxedValue.ToString() == "Nearest", "Hazard inside defaults to nearest clear point");
        Check((bool)Entry("InsideBed").BoxedValue && (float)Entry("BedVolume").BoxedValue == .35f, "Inside bed defaults to enabled at thirty-five percent volume");
        Check(Entry("Range").BoxedValue.Equals(15f) && Entry("NearPeriod").BoxedValue.Equals(.2f), "Hazard range and near cadence match the saved audio defaults");
        Check((float)Entry("ExitPulsePeriod").BoxedValue == .2f && (float)Entry("ExitRoundGap").BoxedValue == .35f, "Exit cadence defaults match Grimdark");
        var tree = root.Add(new Tree("hazard-settings-checks"));
        var settings = (ConfigEntryBase[])system.GetProperty("Settings", Static).GetValue(null);
        Check(!config.Any(p => p.Key.Section == "Hazard audio" && p.Key.Key == "GroundHazards"),
            "Ground hazards are always included");
        Check(settings.First(e => e is ConfigEntry<float>).Definition.Key == "Volume",
            "Overall hazard volume is the first slider");
        foreach (var entry in settings)
            Call(screen, "AddEntry", tree, entry);
        Check(tree.Children.Count == config.Count(p => p.Key.Section == "Hazard audio"), "Every hazard preference is exposed");
        Widget Widget(string key) => tree.Children.Single(w => w.Id == "modsettings:value:Hazard audio:" + key);
        var inside = (Dropdown)Widget("InsideMode"); var outside = (Dropdown)Widget("OutsideMode");
        Check(inside.Options.Count == 3 && inside.Options.All(o => o.Id != "Tones") && outside.Options.Count == 3
            && outside.Options.All(o => o.Id != "Nearest"), "Inside exposes nearest, sweep and off; outside retains its modes");
        Check(inside.GetValue() == "Nearest clear point" && outside.GetValue() == "Four tones", "Localized mode values");
        inside.SetValue(inside.Options.Single(o => o.Id == "Pulse").Value);
        Check(Entry("InsideMode").BoxedValue.ToString() == "Pulse", "Four-area sweep remains selectable");
        var tones = outside.Options.Single(o => o.Id == "Tones").Value;
        Entry("InsideMode").BoxedValue = tones;
        Check(Entry("InsideMode").BoxedValue.ToString() == "Nearest", "Invalid inside mode falls back to nearest clear point");
        Check(Entry("OutsideMode").BoxedValue.ToString() == "Tones", "Inside changes preserve outside choice");
        var disabled = inside.Options.Single(o => o.Id == "Disabled").Value;
        inside.SetValue(disabled);
        Check(Entry("InsideMode").BoxedValue.ToString() == "Disabled", "Inside dropdown persists off");
        Check((bool)Entry("InsideBed").BoxedValue, "Disabling inside guidance preserves independent bed");
        var gap = (Slider)Widget("ExitRoundGap"); gap.SetValue(.5, announce: false);
        Check(gap.GetValue().Contains("seconds"), "Exit round pause uses seconds rather than meters");
        var bed = (Slider)Widget("BedVolume"); Entry("BedVolume").BoxedValue = .25f;
        Check(bed.GetRawValue() == 25, "Bed volume has its own percentage slider");
        foreach (var widget in tree.Children)
            Check(!widget.GetLabel().StartsWith("modsettings."), "Hazard control label is localized");
        var exposed = (IList)screen.GetField("Exposed", Static).GetValue(null);
        Check(config.Where(p => p.Key.Section == "Hazard audio").All(p => exposed.Contains(p.Value)), "Reset includes all hazard preferences");
        tree.Destroy();
    }

    static void CheckSonarPlayback(string repository, ConfigFile config)
    {
        var sonar = typeof(Plugin).Assembly.GetType("InkboundAccess.Exploration.SonarSystem");
        var settings = typeof(Plugin).Assembly.GetType("InkboundAccess.Exploration.SonarSettings");
        var itemType = typeof(Plugin).Assembly.GetType("InkboundAccess.Exploration.ScanItem");
        var sourceType = sonar.GetNestedType("Source", BindingFlags.NonPublic);
        var audioField = typeof(Plugin).GetField("Audio", Static);
        var previous = audioField.GetValue(null);
        // Playback needs a listener but this offline fixture has no native world/player.
        var cursor = typeof(Plugin).Assembly.GetType("InkboundAccess.Exploration.NavigationCursor");
        var followsCursor = cursor.GetField("_cameraFollow", Static);
        var previousFollow = followsCursor.GetValue(null);
        var arrows = (bool[])cursor.GetField("CursorHeld", Static).GetValue(null);
        var walking = (bool[])cursor.GetField("Walking", Static).GetValue(null);
        var keys = (Key[])cursor.GetField("WalkKeys", Static).GetValue(null);
        var held = (IDictionary)typeof(InkboundAccess.Input.ModInput).GetField("_held", Static).GetValue(null);
        var modeType = cursor.Assembly.GetType("InkboundAccess.Exploration.AudioLoopMode");
        bool Allows(string mode) => (bool)Call(cursor, "AllowsLoop", Enum.Parse(modeType, mode));
        Call(cursor, "InitializeCameraFollow", config);
        var cameraFollow = config[new ConfigDefinition("Navigation", "FollowCursor")];
        var cameraTree = new Tree("camera-settings-checks");
        Call(typeof(Plugin).Assembly.GetType("InkboundAccess.Screens.ModSettingsScreen"), "AddEntry", cameraTree, cameraFollow);
        var camera = (Checkbox)cameraTree.Children[0];
        Check(camera.GetLabel() == "Camera follows cursor" && !camera.IsChecked, "Camera checkbox defaults to character follow");
        Check(camera.Toggle() && (bool)cameraFollow.BoxedValue && camera.Toggle() && !camera.IsChecked,
            "Camera checkbox updates the saved setting");
        Check(!Allows("WhileMoving") && Allows("Always"), "Idle movement mode is quiet");
        arrows[0] = true;
        Check(!Allows("WhileMoving"), "Arrows alone do not count at the character");
        Call(cursor, "ToggleCameraFollow");
        Check(camera.IsChecked, "Shift+C updates the camera checkbox");
        Check(Allows("WhileMoving") && !Allows("Off"), "Cursor follow counts held arrows");
        arrows[0] = false;
        walking[0] = true;
        keys[0] = Key.J;
        held[Key.J] = 0d;
        Check(Allows("WhileMoving"), "Rebound movement counts even with cursor follow");
        held.Remove(Key.J);
        Check(!Allows("WhileMoving"), "Releasing movement silences loops during tap travel");
        walking[0] = false;
        keys[0] = Key.None;
        using (var audio = new InkboundAccess.Audio.AudioManager())
        {
            audio.MasterVolume = 0;
            audio.Listener = () => new UnityEngine.Vector3(0, 0, 0);
            Check(audio.Load(InkboundAccess.Audio.AudioSounds.All, Path.Combine(repository, "assets/audio"), out string error), error);
            audioField.SetValue(null, audio);
            object Source(int id, string category, string cue)
            {
                var item = Activator.CreateInstance(itemType, true);
                itemType.GetField("Id").SetValue(item, id);
                var source = Activator.CreateInstance(sourceType, true);
                const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
                sourceType.GetField("Item", fields).SetValue(source, item);
                sourceType.GetField("Cue", fields).SetValue(source, cue);
                sourceType.GetField("Category", fields).SetValue(source, Call(settings, "Find", category, Enum.Parse(typeof(Plugin).Assembly.GetType("InkboundAccess.Exploration.SonarProfile"), "Combat")));
                return source;
            }
            void Hold(int id)
            {
                var voices = (IDictionary)typeof(InkboundAccess.Audio.AudioManager).GetField("_voices", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(audio);
                var record = voices["sonar:" + id];
                ((InkboundAccess.Audio.AudioSound)record.GetType().GetField("Sound").GetValue(record)).Looping = true;
            }
            try
            {
                var first = Source(70001, "Loot", "WallNorth");
                var second = Source(70002, "Loot", "WallSouth");
                var other = Source(70003, "Healing", "WallEast");
                var sameCue = Source(70004, "Travel", "WallNorth");
                Check((bool)Call(sonar, "Play", first), "First group voice plays"); Hold(70001);
                Check((bool)Call(sonar, "Play", second), "Same-category tails may overlap after scheduled starts"); Hold(70002);
                Check((bool)Call(sonar, "Play", sameCue), "Shared cue does not impose a completion lock"); Hold(70004);
                Check((bool)Call(sonar, "Play", other), "Different categories may overlap"); Hold(70003);
                Check((bool)Call(sonar, "Play", first) && audio.IsVoicePlaying("sonar:70001:1"), "Same entity gets an independent overlapping pulse");
                Check(audio.IsVoicePlaying("sonar:70001") && audio.IsVoicePlaying("sonar:70003"), "New pulse preserves previous tails");
                audio.StopVoice("sonar:70002");
                Check((bool)Call(sonar, "Play", second), "Completed entity voice is reused"); Hold(70002);
                var field = sonar.GetField("Field", Static).GetValue(null);
                var slots = field.GetType().GetField("_slots", BindingFlags.Instance | BindingFlags.NonPublic);
                var candidateType = field.GetType().GetNestedType("Candidate", BindingFlags.NonPublic);
                var candidateList = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(candidateType));
                var candidate = Activator.CreateInstance(candidateType);
                candidateType.GetField("Id", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(candidate, 70001);
                candidateType.GetField("Interval", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(candidate, .8d);
                candidateList.Add(candidate);
                field.GetType().GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(field, new object[] { candidateList, 0d });
                var combat = Enum.Parse(typeof(Plugin).Assembly.GetType("InkboundAccess.Exploration.SonarProfile"), "Combat");
                var originalSlot = ((IDictionary)slots.GetValue(field))[70001];
                var due = originalSlot.GetType().GetField("Due", BindingFlags.Instance | BindingFlags.NonPublic);
                double originalDue = (double)due.GetValue(originalSlot);
                var sources = (IDictionary)sonar.GetField("Sources", Static).GetValue(null);
                Call(settings, "CycleLoop", "Loot", combat);
                var released = Source(-42, "Loot", "WallNorth");
                sources[-42] = released;
                Check((bool)Call(sonar, "Play", released), "Start a movement pulse at a fixed position");
                Call(sonar, "UpdateVoicePositions");
                Check(!(bool)Call(sonar, "LoopAudible", released) && audio.IsVoicePlaying("sonar:-42"),
                    "Key release blocks new pulses while the current one finishes");
                sources.Remove(-42);
                sources[70001] = first;
                sources[70003] = other;
                Call(settings, "CycleLoop", "Healing", combat);
                Call(settings, "CycleLoop", "Healing", combat);
                Call(settings, "CycleLoop", "Healing", combat);
                Call(sonar, "PruneVoices", new UnityEngine.Vector3(0, 0, 0));
                Check(((IDictionary)slots.GetValue(field))[70001] == originalSlot && (double)due.GetValue(originalSlot) == originalDue,
                    "Toggling another category preserves the existing loop deadline");
                Check(audio.IsVoicePlaying("sonar:70001") && !audio.IsVoicePlaying("sonar:70003"),
                    "Only disabled background loops are silenced");
                Call(sonar, "Suspend");
                Check(!audio.IsVoicePlaying("sonar:70001") && ((IDictionary)slots.GetValue(field)).Count == 1,
                    "Temporary presentation gates silence playback while retaining the pulse schedule");
                var resumed = (IList)field.GetType().GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(field, new object[] { candidateList, 30d });
                Check(resumed.Count == 0, "Returning to game view does not play overdue loop pulses");
                Call(sonar, "Reset");
                Check(((IDictionary)slots.GetValue(field)).Count == 0, "Actual context reset clears the schedule");
                var rewards = Call(settings, "Find", "Loot", Enum.Parse(typeof(Plugin).Assembly.GetType("InkboundAccess.Exploration.SonarProfile"), "Combat"));
                var loop = (ConfigEntryBase)rewards.GetType().GetField("Loop", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(rewards);
                loop.BoxedValue = Enum.Parse(loop.DefaultValue.GetType(), "Always");
                audio.Listener = () => new UnityEngine.Vector3(10, 0, 0);
                Check((bool)Call(sonar, "PlayTracking", first), "Tracking overlay plays when category loops");
                var records = (IDictionary)typeof(InkboundAccess.Audio.AudioManager).GetField("_voices", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(audio);
                Check(Math.Abs((float)records["sonar-track:70001"].GetType().GetField("DistanceGain").GetValue(records["sonar-track:70001"]) - .375) < .001,
                    "Combat tracking uses 6 m reference gain independently of loop range");
                string Cue(string voice) => ((InkboundAccess.Audio.SoundDefinition)records[voice].GetType().GetField("Definition").GetValue(records[voice])).Id;
                Check(Cue("sonar-track:70001") == "ObjectTracking", "Looping category uses dedicated tracking cue");
                Check((bool)Call(sonar, "Play", first), "Ordinary loop can play under tracking overlay");
                Hold(70001);
                float Level(string key) => (float)records[key].GetType().GetField("Volume").GetValue(records[key]);
                float normal = Level("sonar:70001");
                Check(normal > 0 && Level("sonar-track:70001") == normal / 2, "Repeating tracking starts at half the category level");
                Call(sonar, "Play", second); Hold(70002);
                Call(sonar, "StartTracking", first, 0d);
                Check(Level("sonar:70001") == normal / 2 && Level("sonar:70002") == normal,
                    "Tracking lowers only the selected object's playing loop");
                Call(sonar, "Play", first);
                Check(Level("sonar:70001:1") == normal / 2, "New overlapping loop inherits the reduced level");
                Call(sonar, "Pulse", first, .01d, false);
                Check(Level("sonar-focus:70001") == normal, "Requested ping stays at normal level while tracking");
                Call(sonar, "StopTracking");
                Check(Level("sonar:70001") == normal && Level("sonar:70001:1") == normal, "Stopping restores all overlapping loop levels");
                Check(audio.IsVoicePlaying("sonar:70001") && !records.Contains("sonar-track:70001"), "Stopping tracking preserves ordinary loop voices");
                loop.BoxedValue = Enum.Parse(loop.DefaultValue.GetType(), "Off");
                Check((bool)Call(sonar, "PlayTracking", first) && Cue("sonar-track:70001") == "ObjectTracking", "Tracking without looping uses the dedicated tracking cue");
                sonar.GetField("_trackedId", Static).SetValue(null, (int?)70001);
                Call(sonar, "SettingsChanged");
                Check((int?)sonar.GetField("_trackedId", Static).GetValue(null) == 70001 && records.Count == 0, "Settings refresh retains scanner target and releases old voices");
                var tracking = (ConfigEntryBase)rewards.GetType().GetField("AutoTrack", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(rewards);
                Call(sonar, "StopTracking");
                loop.BoxedValue = Enum.Parse(loop.DefaultValue.GetType(), "Always");
                Call(sonar, "Focus", first, 0d, true);
                Check(sonar.GetField("_trackedId", Static).GetValue(null) == null && Cue("sonar-focus:70001") == "ObjectTracking",
                    "Looping object plays one dedicated beacon without starting tracking");
                Call(sonar, "Suspend");
                loop.BoxedValue = Enum.Parse(loop.DefaultValue.GetType(), "Off");
                Call(sonar, "Focus", first, .005d, true);
                Check(Cue("sonar-focus:70001") == "WallNorth", "Ordinary non-looping focus retains the object cue");
                Call(sonar, "Suspend");
                Call(sonar, "Pulse", first, .01d, false);
                Check(sonar.GetField("_trackedId", Static).GetValue(null) == null && Cue("sonar-focus:70001") == "ObjectTracking",
                    "Semicolon plays the tracking sound once with looping and tracking off");
                Call(sonar, "StartTracking", first, .02d);
                Call(sonar, "Pulse", first, .02d, true);
                Check((int?)sonar.GetField("_trackedId", Static).GetValue(null) == 70001 && Cue("sonar-track:70001") == "ObjectTracking",
                    "Manual tracking works with automatic tracking disabled");
                Call(sonar, "StopTracking");
                loop.BoxedValue = Enum.Parse(loop.DefaultValue.GetType(), "Off");
                tracking.BoxedValue = Enum.Parse(tracking.DefaultValue.GetType(), "On");
                int beforeFocus = (int)sonar.GetProperty("PingCount", Static).GetValue(null);
                field.GetType().GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(field, new object[] { candidateList, 0d });
                var emitter = ((IDictionary)slots.GetValue(field))[70001];
                double deadline = (double)emitter.GetType().GetField("Due", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(emitter);
                Call(sonar, "Focus", first, 0d, true);
                Check((double)emitter.GetType().GetField("Due", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(emitter) == deadline,
                    "Scanner tracking leaves an existing emitter deadline untouched");
                Check((int?)sonar.GetField("_trackedId", Static).GetValue(null) == 70001, "Scanner focus automatically selects tracking target");
                Check((int)sonar.GetProperty("PingCount", Static).GetValue(null) == beforeFocus + 1 && Cue("sonar-track:70001") == "ObjectTracking",
                    "Focus sound is one immediate tracking pulse without duplicate playback");
                Call(sonar, "Focus", second, .1d, true);
                Check((int?)sonar.GetField("_trackedId", Static).GetValue(null) == 70002 && !records.Contains("sonar-track:70001"),
                    "Browsing replaces target and releases previous tracking voices");
                tracking.BoxedValue = Enum.Parse(tracking.DefaultValue.GetType(), "Off");
                beforeFocus = (int)sonar.GetProperty("PingCount", Static).GetValue(null);
                Call(sonar, "Focus", first, .2d, true);
                Check(sonar.GetField("_trackedId", Static).GetValue(null) == null && records.Contains("sonar-focus:70001")
                    && (int)sonar.GetProperty("PingCount", Static).GetValue(null) == beforeFocus + 1,
                    "Tracking off retains a single scanner focus cue and clears old tracking");
                tracking.BoxedValue = Enum.Parse(tracking.DefaultValue.GetType(), "On");
                Call(sonar, "Focus", first, .3d, false);
                Check((int?)sonar.GetField("_trackedId", Static).GetValue(null) == 70001 && records.Count == 0,
                    "Out-of-range scanner focus selects target without playing");
                Call(sonar, "Reset");
                Check(sonar.GetField("_trackedId", Static).GetValue(null) == null, "World reset clears tracked identity");
            }
            finally { Call(sonar, "Reset"); audioField.SetValue(null, previous); followsCursor.SetValue(null, previousFollow); }
        }
    }

    static void CheckSonar(ConfigFile config, UIManager manager, Panel root, string prefix)
    {
        var settings = typeof(Plugin).Assembly.GetType("InkboundAccess.Exploration.SonarSettings");
        var screen = typeof(Plugin).Assembly.GetType("InkboundAccess.Screens.ModSettingsScreen");
        var profileType = typeof(Plugin).Assembly.GetType("InkboundAccess.Exploration.SonarProfile");
        Call(settings, "Initialize", config);
        ConfigEntryBase Entry(string section, string key) => config[new ConfigDefinition(section, key)];
        object Profile(string id) => Enum.Parse(profileType, id);
        object Category(string name, string id) => Call(settings, "Find", name, Profile(id));
        object Get(object obj, string key) => obj.GetType().GetProperty(key, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(obj);
        void Switch(string section, string key, string value) { var e = Entry(section, key); e.BoxedValue = Enum.Parse(e.DefaultValue.GetType(), value); }
        const string global = "Object sonar profile Global", combat = "Object sonar profile Combat", run = "Object sonar profile Run";
        Check(Entry(global, "LoopRange").BoxedValue.Equals(25f), "Fresh loop detection range is 25 meters");
        Check(Entry(global, "Volume").BoxedValue.Equals(.8f) && Entry(global, "TrackingNearInterval").BoxedValue.Equals(.2f)
            && Entry(global, "TrackingResponseDistance").BoxedValue.Equals(40f), "Fresh installs use tuned defaults");
        Check(Entry(combat, "TrackingNearInterval").DefaultValue.Equals(.25f) && Entry(combat, "TrackingResponseDistance").DefaultValue.Equals(20f),
            "Reset defaults retain the separate combat tracking tuning");
        Check(Entry(run + " Allies", "Loop").DefaultValue.ToString() == "Off"
            && Entry(run + " Allies", "ItemLoop").DefaultValue.ToString() == "WhileMoving",
            "Run allies loop only for item targets");
        Check((float)settings.GetField("TrackingRange", Static).GetRawConstantValue() >= 162.5f, "Internal tracking range covers the authored hub diagonal");
        var names = ((Array)settings.GetField("Definitions", Static).GetValue(null)).Cast<object>()
            .Select(d => (string)d.GetType().GetField("Name", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(d)).ToArray();
        Check(names.Length == 11 && !names.Contains("Rewards") && !names.Contains("Pickups"), "One Loot category covers rewards and drops");
        Check(Entry(global, "LoopInterval").BoxedValue.Equals(.59f), "Shared fixed loop interval");
        Check(config.Count(p => p.Key.Key == "LoopInterval") == 1, "Only one loop interval across all profiles");
        foreach (string id in new[] { "Atheneum", "Run", "Combat" })
            foreach (string name in names)
            {
                var category = Category(name, id);
                if (category != null) Check((bool)Get(category, "LoopEnabled") == (id == "Run" && name != "Allies" && name != "Characters" || id == "Atheneum" && name == "QuestObjectives"),
                    "Context-specific loop default: " + id + " " + name);
            }
        Check(!config.Any(p => p.Key.Section.StartsWith("Object sonar profile ") && p.Key.Key == "Sound"), "No profile binds a sound picker");
        var sonarType = typeof(Plugin).Assembly.GetType("InkboundAccess.Exploration.SonarSystem");
        var itemType = typeof(Plugin).Assembly.GetType("InkboundAccess.Exploration.ScanItem");
        var worldModel = typeof(Plugin).Assembly.GetType("InkboundAccess.Exploration.WorldModel");
        string Container(string id, string machine = null) => (string)Call(worldModel, "ContainerCue", id, machine);
        string ObjectCue(string detail, params string[] tags)
        {
            var item = Activator.CreateInstance(itemType, true);
            ((List<string>)itemType.GetField("Nodes").GetValue(item)).AddRange(tags);
            itemType.GetField("LootCue", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(item, detail);
            return (string)Call(sonarType, "CueFor", Call(sonarType, "SettingsFor", item, Profile("Run")), item);
        }
        foreach (string id in new[] { "YLTF4N73", "LEAbLA7L" })
            Check(ObjectCue(Container(id), "items.chests", "quests") == "LootGlyphs", "Marked Glyph Globule " + id);
        foreach (string id in new[] { "24MjE8pY", "o4lOBBD8", "x4a2jsN5", "wdvOMdFJ" })
            Check(ObjectCue(Container(id), "items.chests") == "LootKwillings", "Kwilling Cage " + id);
        foreach (string id in new[] { "85XMqpeF", "6EyXKDCv", "vk8eg0sh", "WKw0v7Pf" })
            Check(ObjectCue(Container(id), "items.services", "quests") == "LootFishingSpot", "Fishing spot " + id);
        Check(ObjectCue("LootFish", "items.loot") == "LootFish", "Loose fish use their own cue");
        Check(ObjectCue(Container("OuIdGq3C"), "travel.choices") == "Transition", "Fishing event route stays travel");
        Check(ObjectCue(Container("supply", "Potion_Interactable_FSM"), "items.chests") == "LootPotionStand"
            && ObjectCue("LootPotion", "items.loot") == "LootPotion", "Potion supplies and individual potions differ");
        Check(ObjectCue(null, "items.vestiges", "items.chests") == "LootVault"
            && ObjectCue("LootVestige", "items.loot") == "LootVestige", "Vestige drafts and loose Vestiges differ");
        Check(ObjectCue(null, "items.bindings") == "LootBinding" && ObjectCue(null, "items.stats") == "LootLoose"
            && ObjectCue(null, "items.loot") == "LootLoose", "Binding rewards, stats and loose currency");
        Check(ObjectCue(null, "items.orbs") == "LootCombat" && ObjectCue(null, "items.pickups") == "LootCombat",
            "Combat pickups use their own cue");
        Check(ObjectCue("LootPotion", "items.loot", "quests") == "LootPotion"
            && ObjectCue(null, "items.bindings", "quests") == "LootBinding", "Marked loot keeps object-specific cues");
        Check(ObjectCue(null, "travel.passages") == "Passage", "Travel distinguishes open passages");
        Switch(run + " Loot", "Loop", "Off");
        Check(!(bool)Get(Category("Loot", "Run"), "LoopEnabled") && (bool)Get(Category("CombatPickups", "Run"), "LoopEnabled"),
            "Combat pickups have independent loops");
        var marked = Activator.CreateInstance(itemType, true);
        var nodes = (List<string>)itemType.GetField("Nodes").GetValue(marked);
        nodes.Add("units.characters"); nodes.Add("quests");
        Check((string)Call(sonarType, "CategoryOf", marked) == "QuestObjectives", "Quest and dialogue markers select quest sonar settings");
        Check((string)Call(sonarType, "CueFor", Category("QuestObjectives", "Combat"), marked) == "UnitsNeutral", "Quest sonar retains the object's base sound");
        Check(Get(Call(sonarType, "SoundCategory", Category("QuestObjectives", "Combat"), marked), "Name").Equals("Characters"),
            "Quest marker staggers with its ordinary category");
        nodes.Remove("quests");
        itemType.GetField("QuestMarker").SetValue(marked, "Interaction available");
        Check((string)Call(sonarType, "CategoryOf", marked) == "Characters", "Cleared quest markers and generic interaction prompts use the ordinary category");
        nodes.Clear(); nodes.Add("items.services");
        Check((string)Call(sonarType, "CategoryOf", marked) == "Services", "Other services use the Services category");
        Check(Category("Mechanisms", "Run") == null && !config.Any(p => p.Key.Section.EndsWith(" Mechanisms")), "Separate Mechanisms settings are retired");
        var breakable = Activator.CreateInstance(itemType, true);
        var breakableNodes = (List<string>)itemType.GetField("Nodes").GetValue(breakable);
        breakableNodes.Add("items.chests"); breakableNodes.Add("environment.destructibles");
        Check((string)Call(sonarType, "CategoryOf", breakable) == "Destructibles",
            "Breakables with loot tables use Destructibles instead of Other loot");
        var breakableSettings = Call(sonarType, "SettingsFor", breakable, Profile("Run"));
        Check((string)Call(sonarType, "CueFor", breakableSettings, breakable) == "LootEnvironment", "Loot-bearing breakables use the breakables sound");
        breakableNodes.Add("quests");
        var markedBreakableSettings = Call(sonarType, "SettingsFor", breakable, Profile("Run"));
        Check((string)Call(sonarType, "CueFor", markedBreakableSettings, breakable) == "LootEnvironment"
            && Get(Call(sonarType, "SoundCategory", markedBreakableSettings, breakable), "Name").Equals("Destructibles"),
            "Quest-marked loot-bearing breakables retain destructible sound and timing");
        breakableNodes.Remove("quests"); breakableNodes.Remove("environment.destructibles");
        Check((string)Call(sonarType, "CategoryOf", breakable) == "Loot", "Chests use Loot");
        Check(Category("Enemies", "Atheneum") != null && Category("Enemies", "Run") != null, "Every gameplay profile has an enemy switch");
        Check(Category("Enemies", "Global") != null && Category("Enemies", "Combat") != null, "Enemy global fallback and combat settings exist");
        foreach (string name in new[] { "Enemies", "Allies", "Loot", "Characters", "Travel", "QuestObjectives" })
        {
            var saved = Entry(run + " " + name, "Loop").BoxedValue;
            Switch(run + " " + name, "Loop", "Off");
            foreach (string expected in new[] { "WhileMoving", "Always", "Off" })
                Check(Call(settings, "CycleLoop", name, Profile("Run")).ToString() == expected
                    && Get(Category(name, "Run"), "EffectiveLoop").ToString() == expected
                    && !(bool)Get(Category(name, "Run"), "AutoTrackEnabled")
                    && !(bool)Get(Category(name, "Combat"), "LoopEnabled")
                    && !(bool)Get(Category(name, "Global"), "LoopEnabled"), "Active profile cycle only: " + name);
            Entry(run + " " + name, "Loop").BoxedValue = saved;
        }
        bool ItemLoops(string profile, params string[] tags)
        {
            var item = Activator.CreateInstance(itemType, true);
            ((List<string>)itemType.GetField("Nodes").GetValue(item)).AddRange(tags);
            var category = Call(sonarType, "SettingsFor", item, Profile(profile));
            return (bool)category.GetType().GetMethod("LoopsFor", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(category, new[] { item });
        }
        Check(Call(sonarType, "CycleItemLoops", Profile("Run")).ToString() == "Off", "Mixed item switches turn off together");
        foreach (string tag in new[] { "items.loot", "items.chests", "items.bindings", "items.vestiges", "items.stats",
            "items.merchants", "items.modifications", "items.services", "items.healing", "items.revival", "items.orbs", "items.pickups" })
            Check(!ItemLoops("Run", tag), "M shortcut silences " + tag);
        Check(!ItemLoops("Run", "items.services", "quests") && ItemLoops("Run", "units.characters", "quests"),
            "Quest-marked services follow M without muting quest characters");
        Check(!ItemLoops("Run", "items.chests", "environment.destructibles") && ItemLoops("Run", "environment.destructibles"),
            "Only loot-bearing breakables follow M");
        Check(ItemLoops("Run", "travel.portals") && !ItemLoops("Run", "units.characters"), "M leaves exits on and characters off");
        Check(Call(sonarType, "CycleItemLoops", Profile("Run")).ToString() == "WhileMoving" && ItemLoops("Run", "items.services")
            && ItemLoops("Run", "items.loot") && ItemLoops("Run", "items.orbs") && ItemLoops("Run", "items.revival")
            && !ItemLoops("Combat", "items.services"), "M enables all item groups in the current profile only");
        Check(Call(sonarType, "CycleItemLoops", Profile("Combat")).ToString() == "WhileMoving"
            && ItemLoops("Combat", "items.merchants", "quests") && !ItemLoops("Combat", "units.characters", "quests"),
            "M can enable quest items independently");
        Call(settings, "CycleLoop", "QuestObjectives", Profile("Combat"));
        Call(settings, "CycleLoop", "QuestObjectives", Profile("Combat"));
        Call(settings, "CycleLoop", "QuestObjectives", Profile("Combat"));
        Check(!ItemLoops("Combat", "items.merchants", "quests"), "Quest shortcut regains control over marked items");
        Check(Call(sonarType, "CycleItemLoops", Profile("Combat")).ToString() == "Always"
            && Get(Category("Healing", "Combat"), "EffectiveLoop").ToString() == "Always", "Items cycle to Always together");
        Check(Call(sonarType, "CycleItemLoops", Profile("Combat")).ToString() == "Off", "Items wrap to Off");
        var enemy = Category("Enemies", "Combat");
        Check((bool)Get(enemy, "FocusEnabled") && !(bool)Get(enemy, "LoopEnabled") && !(bool)Get(enemy, "AutoTrackEnabled"), "Focus alone is on by default in combat");
        Switch(combat + " Enemies", "Loop", "Inherit");
        Switch(global + " Enemies", "Loop", "WhileMoving");
        Check((bool)Get(enemy, "LoopEnabled"), "Category inherits global looping live");
        Switch(combat + " Enemies", "Loop", "Off");
        Check(!(bool)Get(enemy, "LoopEnabled"), "Combat category overrides global looping independently");
        Switch(combat + " Enemies", "AutoTrack", "On");
        Switch(combat + " Enemies", "FocusCue", "Off");
        Check(!(bool)Get(enemy, "FocusEnabled") && (bool)Get(enemy, "AutoTrackEnabled"), "Focus and tracking independent");
        Check(Entry(combat, "Volume").DefaultValue.Equals(.5f) && Entry("Object sonar profile Atheneum", "Volume").DefaultValue.Equals(.5f)
            && Entry(run, "Volume").DefaultValue.Equals(-1f), "Combat and hub start at 50 percent and run inherits Global");
        Entry(combat, "Volume").BoxedValue = -1f;
        Entry(global, "Volume").BoxedValue = .3f;
        Check(Math.Abs((float)Get(enemy, "EffectiveVolume") - .3f) < .001, "Volume follows global profile");
        Entry(global + " Enemies", "Volume").BoxedValue = .4f;
        Check(Math.Abs((float)Get(enemy, "EffectiveVolume") - .4f) < .001, "Global category override inherited");
        Entry(combat, "Volume").BoxedValue = .5f;
        Check(Math.Abs((float)Get(enemy, "EffectiveVolume") - .5f) < .001, "Context volume overrides fallback category");
        Entry(combat + " Enemies", "Volume").BoxedValue = .7f;
        Check(Math.Abs((float)Get(enemy, "EffectiveVolume") - .7f) < .001, "Context category has final priority");
        var sonarTree = root.Add(new Tree("sonar-checks"));
        Call(screen, "BuildSonar", sonarTree);
        var selector = (Dropdown)sonarTree.Children[0];
        var interval = (Slider)sonarTree.Children[3];
        Check(interval.GetLabel() == "Loop interval", "Global has a single loop control");
        interval.SetValue(.72, announce: false);
        Check(Entry(global, "LoopInterval").BoxedValue.Equals(.72f), "Global loop slider updates the shared interval");
        interval.SetValue(.59, announce: false);
        Check(sonarTree.Walk().OfType<Dropdown>().Any(c => c.Id.EndsWith(":Loop") && c.Options.Count == 3), "Global loop dropdown has three modes");
        Check(selector.Options.Count == 4 && sonarTree.Children.Skip(1).Take(5).All(c => c is Slider), "One profile dropdown followed by that profile's controls");
        manager.SetFocus(selector, announce: false);
        selector.SetValue(Profile("Combat"));
        Check(sonarTree.Children[0] == selector && !selector.Destroyed && manager.FocusedWidget == selector, "Profile refresh retains selector and focus");
        Check(sonarTree.Children.Count == 9 + names.Length, "Combat profile exposes seven shared settings and eleven categories");
        var supply = (Container)sonarTree.Children.Single(c => c.Id.EndsWith(":Loot"));
        Check(supply.Children.OfType<Dropdown>().Any(c => c.Id.EndsWith(":Loop") && c.Options.Count == 4), "Profile loop dropdown includes inheritance");
        Check(supply.GetLabel() == "Loot" && supply.Children.Count == 6
            && supply.Children.All(c => !c.Id.EndsWith(":Sound")), "Loot omits the sound dropdown");
        var questGroup = (Container)sonarTree.Children.OfType<Item>().Last();
        Check(sonarTree.Children.Count(c => c.GetLabel() == "Services") == 1, "Settings expose one Services group");
        Check(questGroup.Children.Count == 6 && !questGroup.Children.Any(c => c.Id.EndsWith(":Sound")), "Quest objective UI omits a sound dropdown");
        Check(!sonarTree.Walk().Any(c => c.Id.StartsWith("modsettings:sonar:tracking-range:")), "Internal detection range is absent from settings");
        var trackingLevel = (Slider)sonarTree.Children[6];
        var loopLevel = (Slider)sonarTree.Children[7];
        Check(trackingLevel.GetLabel() == "Repeating tracking volume" && loopLevel.GetLabel() == "Tracked object's loop volume"
            && trackingLevel.GetRawValue() == 50 && loopLevel.GetRawValue() == 50, "Tracking sliders inherit half volume");
        trackingLevel.SetValue(0, announce: false);
        Check(trackingLevel.GetRawValue() == 0 && loopLevel.GetRawValue() == 50, "Tracking slider can mute repeats independently");
        Entry(combat, "TrackingVolume").BoxedValue = -1f;
        var response = (Slider)sonarTree.Children[5];
        Check(Math.Abs(response.GetRawValue() - 20) < .001, "Tracking response distance defaults to twenty meters");
        response.SetValue(10, announce: false);
        var enemySettingsForResponse = Category("Enemies", "Combat");
        var combatProfile = enemySettingsForResponse.GetType().GetField("Profile", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(enemySettingsForResponse);
        double combatCadence = (double)Call(sonarType, "TrackingPeriod", combatProfile, 8d);
        var runCategoryForResponse = Category("CombatPickups", "Run");
        var runProfile = runCategoryForResponse.GetType().GetField("Profile", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(runCategoryForResponse);
        double runCadence = (double)Call(sonarType, "TrackingPeriod", runProfile, 8d);
        Check(combatCadence > runCadence && Entry(run, "TrackingResponseDistance").BoxedValue.Equals(-1f), "Combat response distance changes independently of run tracking");
        Entry(global, "TrackingResponseDistance").BoxedValue = 30f;
        Check(Math.Abs(response.GetRawValue() - 10) < .001, "Explicit response distance ignores changes to Global");
        manager.SetFocus(response, announce: false); SendKey(manager, Key.Delete);
        Check(Math.Abs(response.GetRawValue() - 30) < .001 && response.GetValue().StartsWith("Default"), "Delete restores inherited tracking response distance");
        Check(!config.Any(p => p.Key.Key == "TrackingNearDistance" || p.Key.Key == "TrackingFarDistance"), "Tracking thresholds are retired in favor of continuous distance");
        var enemyGroup = (Item)sonarTree.Children.Single(c => c.Id.EndsWith(":Enemies"));
        Check(enemyGroup.Children.Count == 6 && enemyGroup.Children.Take(3).All(c => c is Dropdown), "Category exposes three independent behaviors, volume and range");
        var volume = (Slider)enemyGroup.Children[3];
        enemyGroup.SetExpanded(true, silent: true);
        manager.SetFocus(volume, announce: false);
        SendKey(manager, Key.Delete);
        Check(Entry(combat + " Enemies", "Volume").BoxedValue.Equals(-1f) && Math.Abs(volume.GetRawValue() - 50) < .001, "Delete restores current profile volume");
        var unrelated = root.Add(new Button("sonar-unrelated"));
        manager.SetFocus(unrelated, announce: false);
        selector.SetValue(Profile("Run"), silent: true);
        // A setting change updates live values without rebuilding or stealing focus.
        Entry(global, "LoopRange").BoxedValue = 35f;
        Check(manager.FocusedWidget == unrelated && !enemyGroup.Destroyed, "Background preference changes retain widgets and other focus");
        selector.SetValue(Profile("Atheneum"));
        Check(sonarTree.Children.Count == 9 + names.Length && sonarTree.Children.Any(c => c.Id.EndsWith(":Enemies")), "Atheneum page includes enemies");
        Check(Entry(run + " CombatPickups", "Loop").BoxedValue.ToString() == "WhileMoving", "Profile edits leave other contexts unchanged");
        Check(!config.Any(p => p.Key.Section == "Object sonar" || p.Key.Section.StartsWith("Object sonar in combat ")), "Retired settings removed");
        config.Save();
        var reloaded = new ConfigFile(prefix + ".cfg", false); Call(settings, "Initialize", reloaded);
        Check(reloaded[new ConfigDefinition(global, "TrackingResponseDistance")].BoxedValue.Equals(30f), "Tracking response distance survives reload");
        Check(reloaded[new ConfigDefinition(combat + " Enemies", "FocusCue")].BoxedValue.ToString() == "Off", "Independent category choices survive reload");
        string legacyPath = prefix + "-old-sonar.cfg";
        try
        {
            File.WriteAllText(legacyPath, "[Object sonar profile Global]\nLoopNearInterval = 0.45\nLoopFarInterval = 1.6\n[Object sonar profile Global Rewards]\nSound = ByObject\nLoopInterval = 0.8\nVolume = 0.35\n"
                + "[Object sonar profile Atheneum FishingSpots]\nLoopRange = 19\n[Object sonar profile Global Fish]\nSound = LootFish\nLoopInterval = 2.25\n"
                + "[Object sonar profile Global Travel]\nSound = SILENT\n[Object sonar profile Run Characters]\nSound = WallNorth\n"
                + "[Object sonar profile Global Pickups]\nSound = LootGeneric\nLoopInterval = 0.45\n"
                + "[Object sonar profile Combat Enemies]\nLoop = On\n"
                + "[Object sonar profile Combat Rewards]\nSound = silent\nLoopInterval = 2.2\n"
                + "[Object sonar profile Run Pickups]\nSound = WallNorth\nLoop = Off\nLoopRange = 17\n");
            var legacy = new ConfigFile(legacyPath, false);
            Call(settings, "Initialize", legacy);
            Check(Get(Category("Enemies", "Combat"), "EffectiveLoop").ToString() == "WhileMoving",
                "Legacy enabled sonar migrates to movement mode");
            Check(File.ReadAllLines(legacyPath).Count(line => line.StartsWith("LoopInterval =")) == 1
                && !File.ReadAllText(legacyPath).Contains("LoopNearInterval")
                && !File.ReadAllText(legacyPath).Contains("LoopFarInterval")
                && (float)Get(Category("Loot", "Global"), "EffectiveVolume") == .35f,
                "Legacy defaults keep object sounds and shared volume");
            Check(!(bool)Get(Category("Loot", "Combat"), "FocusEnabled")
                && !(bool)Get(Category("Loot", "Combat"), "AutoTrackEnabled"),
                "Legacy silence survives removal of category intervals");
            Check(!(bool)Get(Category("CombatPickups", "Run"), "LoopEnabled")
                && (float)Get(Category("Loot", "Run"), "EffectiveRange") == 17f,
                "Custom pickup settings survive consolidation");
            Check((float)Get(Category("Loot", "Atheneum"), "EffectiveRange") == 19f, "Split settings migrate without forcing one cue");
            Check(!(bool)Get(Category("Travel", "Run"), "LoopEnabled")
                && !(bool)Get(Category("Travel", "Run"), "FocusEnabled")
                && !(bool)Get(Category("Travel", "Run"), "AutoTrackEnabled"), "Inherited Silent disables all behaviors");
            Check(ObjectCue(null, "units.characters") == "UnitsNeutral", "Obsolete sound overrides are removed");
            legacy.Save();
            Call(settings, "Initialize", new ConfigFile(legacyPath, false));
            Check(!File.ReadAllText(legacyPath).Contains("Sound =")
                && !File.ReadAllText(legacyPath).Contains(" Rewards]") && !File.ReadAllText(legacyPath).Contains(" Pickups]"),
                "Retired sections are removed and cannot overwrite later choices");
        }
        finally { if (File.Exists(legacyPath)) File.Delete(legacyPath); }
        Call(settings, "Initialize", config);
        screen.GetField("_sonarProfile", Static).SetValue(null, Profile("Global"));
    }
    static void CheckEventSettings(ConfigFile config, string prefix, Panel root, UIManager manager)
    {
        var log = typeof(Plugin).Assembly.GetType("InkboundAccess.Events.GameEventLog");
        Call(log, "InitializeSettings", config);
        ConfigEntryBase Category(string key) => config[new ConfigDefinition("Events log categories", key)];
        ConfigEntryBase Person(string key) => config[new ConfigDefinition("Events log participants", key)];
        void Set(ConfigEntryBase entry, string mode) => entry.BoxedValue = Enum.Parse(entry.DefaultValue.GetType(), mode);
        Check(Category("Combat").BoxedValue.ToString() == "LogAndSpeech"
            && Person("Enemies").BoxedValue.ToString() == "LogAndSpeech", "Current event delivery defaults to log and speech");
        Check(!config.Any(p => p.Key.Section == "Events log migration"), "Current settings do not register migration flags");
        var panelKey = new ConfigDefinition("Events log", "PanelDetails");
        var bufferKey = new ConfigDefinition("Events log", "BufferDetails");
        Check((bool)config[panelKey].BoxedValue && (bool)config[bufferKey].BoxedValue, "Both review surfaces include details by default");
        config[panelKey].BoxedValue = false;
        Set(Category("Combat"), "LogOnly");
        Set(Category("Actions"), "Disabled");
        var entryType = typeof(Plugin).Assembly.GetType("InkboundAccess.Events.LogEntry");
        var entry = Activator.CreateInstance(entryType, true);
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
        var categoryField = entryType.GetField("Category", fields);
        categoryField.SetValue(entry, Enum.Parse(categoryField.FieldType, "Combat"));
        var peopleField = entryType.GetField("People", fields);
        peopleField.SetValue(entry, Enum.Parse(peopleField.FieldType, "Self"));
        Check((bool)Call(log, "Visible", entry) && !(bool)Call(log, "Spoken", entry), "Log-only entry remains reviewable without automatic speech");
        Set(Category("Combat"), "LogAndSpeech");
        Check((bool)Call(log, "Visible", entry) && (bool)Call(log, "Spoken", entry), "Log-and-speech entry is visible and spoken");
        Set(Person("Self"), "LogOnly");
        Check((bool)Call(log, "Visible", entry) && !(bool)Call(log, "Spoken", entry), "Participant can limit category to log only");
        Set(Person("Self"), "Disabled");
        Check(!(bool)Call(log, "Visible", entry) && !(bool)Call(log, "Spoken", entry), "Disabled participant excludes both outputs");
        Set(Person("Self"), "LogAndSpeech");
        Set(Category("Combat"), "Disabled");
        Check(!(bool)Call(log, "Visible", entry) && !(bool)Call(log, "Spoken", entry), "Disabled category excludes both outputs");
        var controls = typeof(Plugin).Assembly.GetType("InkboundAccess.Screens.EventOutputControls");
        var dropdown = (Dropdown)Call(controls, "Create", "event-output", Category("Combat"), new Dynamic<string>(() => "Combat"));
        root.Add(dropdown);
        Check(dropdown.Options.Select(o => o.Label.Get()).SequenceEqual(new[] { "Disabled", "Log only", "Log and speech" }), "Delivery dropdown has three localized choices");
        Set(Category("Combat"), "LogOnly");
        Check(dropdown.GetValue() == "Log only", "External setting changes update collapsed dropdown");
        manager.SetFocus(dropdown, announce: false);
        dropdown.Open();
        Check(dropdown.SelectedId == "LogOnly", "Opening dropdown syncs current saved mode");
        dropdown.SetSelected("LogAndSpeech");
        Check(Category("Combat").BoxedValue.ToString() == "LogAndSpeech", "Dropdown writes shared event preference");
        config.Save();
        var loaded = new ConfigFile(prefix + ".cfg", false);
        Call(log, "InitializeSettings", loaded);
        Check(!(bool)loaded[panelKey].BoxedValue && (bool)loaded[bufferKey].BoxedValue, "Independent detail settings survive reload");
        Check(loaded[new ConfigDefinition("Events log categories", "Combat")].BoxedValue.ToString() == "LogAndSpeech"
            && loaded[new ConfigDefinition("Events log categories", "Actions")].BoxedValue.ToString() == "Disabled", "Saved delivery modes survive restart");
        Check(loaded.Count(p => p.Key.Section == "Events log categories") == 10
            && !loaded.Any(p => p.Key.Section == "Events log categories" && new[] { "Binding", "Consumable", "Equipment", "Status", "Quests", "Stats" }.Contains(p.Key.Key)),
            "Current settings expose the agreed ten types");
        var screen = typeof(Plugin).Assembly.GetType("InkboundAccess.Screens.EventLogScreen");
        var journal = log.GetField("Journal", Static).GetValue(null);
        var history = (System.Collections.IList)journal.GetType().GetField("Entries", fields).GetValue(journal);
        var saved = history.Cast<object>().ToArray(); history.Clear();
        object Row(long id, string type, string text)
        {
            var row = Activator.CreateInstance(entryType, true);
            entryType.GetField("Id", fields).SetValue(row, id);
            entryType.GetField("Text", fields).SetValue(row, text);
            categoryField.SetValue(row, Enum.Parse(categoryField.FieldType, type));
            peopleField.SetValue(row, Enum.Parse(peopleField.FieldType, "Self"));
            return row;
        }
        try
        {
            var combat = Row(500, "Combat", "Recorded combat");
            entryType.GetField("Detail", fields).SetValue(combat, "Description");
            history.Add(combat); history.Add(Row(501, "Actions", "Recorded action"));
            Call(screen, "Open");
            var eventRoot = manager.Get("events");
            var actionRow = manager.Get("events:entry:501");
            var widget = manager.Get("events:entry:500");
            var buffer = ((System.Collections.Generic.IEnumerable<InkboundAccess.Buffers.ReviewBuffer>)Call(log, "Buffers")).Single();
            foreach (bool panel in new[] { false, true })
            foreach (bool details in new[] { true, false })
            {
                loaded[panelKey].BoxedValue = panel;
                loaded[bufferKey].BoxedValue = details;
                const string expanded = "Recorded combat\nDescription";
                Check(widget.GetLabel() == (panel ? expanded : "Recorded combat")
                    && buffer.GetLines().Single() == (details ? expanded : "Recorded combat"),
                    "Panel and buffer follow independent detail settings");
                Check(buffer.GetLineKeys().Single() == "500" && manager.Get("events:entry:500") == widget
                    && actionRow.GetLabel() == "Recorded action" && (string)entryType.GetField("Text", fields).GetValue(combat) == "Recorded combat",
                    "Review settings preserve identity, plain rows and announcement text");
            }
            var checkbox = (Checkbox)manager.Get("events:filter:Combat");
            Check(checkbox.IsChecked && manager.Get("events:filter:Currency") is Checkbox,
                "Event review exposes type checkboxes rather than delivery dropdowns");
            var outputChoice = loaded[new ConfigDefinition("Events log categories", "Combat")].BoxedValue;
            manager.SetFocus(checkbox, announce: false);
            checkbox.SetChecked(false, announce: false); Call(screen, "Tick");
            Check(manager.Get("events:entry:500") == null && manager.Get("events:entry:501") == actionRow,
                "Review checkbox hides only matching rows and retains unaffected widgets");
            Check(manager.FocusedWidget == checkbox && manager.Get("events") == eventRoot,
                "Review filtering retains its root and checkbox focus");
            Check(loaded[new ConfigDefinition("Events log categories", "Combat")].BoxedValue.Equals(outputChoice)
                && history.Count == 2, "UI filtering neither writes output settings nor deletes history");
            checkbox.SetChecked(true, announce: false); Call(screen, "Tick");
            Check(manager.Get("events:entry:500") != null && manager.FocusedWidget == checkbox,
                "Rechecking restores recorded rows without moving focus");
            Set(loaded[new ConfigDefinition("Events log categories", "Combat")], "Disabled"); Call(screen, "Tick");
            Check(checkbox.IsChecked && manager.Get("events:entry:500") != null,
                "Mod delivery changes do not alter review checkboxes or hide retained history");
        }
        finally
        {
            Call(screen, "Close"); history.Clear(); foreach (var row in saved) history.Add(row);
        }
    }
}
