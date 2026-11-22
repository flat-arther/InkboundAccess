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
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using UnityEngine.InputSystem;
using InputBinding = InkboundAccess.Input.InputBinding;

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
            var e = new InputEvent(); SetInput(e, "Key", key); SetInput(e, "Phase", phase); manager.Dispatch(e);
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
        var locale = (Dictionary<string, object>)Json.Parse(File.ReadAllText(Path.Combine(repository, "assets/locale/en-US/ui.json")));
        tables["ui"] = locale.ToDictionary(p => p.Key, p => (string)p.Value);
        Message.LocalizationResolver = LocalizationManager.Get;
        string prefix = Path.Combine(repository, "tests/UI/bin/settings-" + Guid.NewGuid().ToString("N"));
        var config = new ConfigFile(prefix + ".cfg", false);
        var preferences = typeof(Plugin).Assembly.GetType("InkboundAccess.UI.UIPreferences");
        Call(preferences, "Initialize", config);
        void Set(string section, string key, object value) => config[new ConfigDefinition(section, key)].BoxedValue = value;
        try
        {
            var manager = new UIManager();
            var root = new Panel("settings-checks");
            var button = root.Add(new Button("button") { Label = "Label", Description = "Tooltip", Value = "Value" });
            var slider = root.Add(new Slider("slider") { Label = "Amount", Description = "Slider tooltip" });
            manager.Add(root, announce: false);
            Check(button.BuildSpeech().Contains("button") && button.BuildSpeech().Contains("Tooltip"), "Default announcements");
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
            var category = tree.Add(new TreeItem("category") { Label = "Group" });
            var first = category.Add(new Button("first") { Label = "Alpha" });
            var second = category.Add(new Button("second") { Label = "Beta", Description = "Distinctive tooltip" });
            var other = tree.Add(new TreeItem("other") { Label = "Alpine" });
            manager.SetFocus(category, announce: false, exact: true);
            Set("UI navigation", "SimplifyTreeNavigation", true);
            tree.ExpandCurrent(); Check(manager.FocusedWidget == first && category.Expanded, "Simplified expand enters");
            tree.CollapseCurrent(); Check(manager.FocusedWidget == category && !category.Expanded, "Simplified left collapses parent");
            Set("UI navigation", "SimplifyTreeNavigation", false);
            tree.ExpandCurrent(); Check(manager.FocusedWidget == category && category.Expanded, "Standard expand stays on category");
            Check(category.GetValue().Contains("2"), "Child count enabled");
            Set("UI navigation", "SpeakTreeItemCount", false);
            Check(!category.GetValue().Contains("2"), "Child count disabled");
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
            var controls = new Panel("fixture:controls");
            Call(settings, "BuildControls", controls);
            var actionRow = controls.Children.First(w => w.Id == "modsettings:binding:ScannerMoveToTarget");
            Check(actionRow.GetLabel() == "Place cursor on scanner target:\nPrimary binding: Home\nSecondary binding: Slash",
                "Action labels include both current bindings");
            Check(actionRow.Children[0].GetLabel() == "Primary binding" && actionRow.Children[1].GetLabel() == "Secondary binding",
                "Slot rows use primary and secondary names");
            Check(UIManager.KeyName(Key.Backslash) == "Backslash" && UIManager.KeyName(Key.LeftBracket) == "Left bracket"
                && UIManager.KeyName(Key.RightBracket) == "Right bracket", "Symbol keys use localized words");
            Check((string)Call(settings, "ChordText", new InputBinding { Key = Key.Numpad1, Ctrl = true }) == "Control+Numpad 1",
                "Modified numpad chords retain the keypad distinction");
            File.WriteAllText(prefix + ".json", "{\"metadata\":\"keep\",\"GameActions\":{\"UnknownAction\":false,\"ScannerMoveToTarget\":false,\"ScannerJumpToTarget\":{\"Key\":\"F7\"}}}");
            ModInput.LoadGameBindings();
            Check(Binding("ScannerMoveToTarget", 0) == null && Binding("ScannerMoveToTarget", 1).Key == Key.F7, "Legacy scanner remaps preserved");
            Save("ScannerMoveToTarget", Key.F11, 1);
            Check(Binding("ScannerMoveToTarget", 0) == null && Binding("ScannerMoveToTarget", 1).Key == Key.F11, "Secondary save keeps primary unbound");
            Check(!File.ReadAllText(prefix + ".json").Contains("ScannerJumpToTarget"), "Old scanner alias migrated");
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
            Check((int)Call(sonar, "CategoryOf", Zone("travel.passages")) == 6, "Passage zones use travel sonar");
            Check((int)Call(sonar, "CategoryOf", Zone("environment.rooms")) == -1, "Room zones remain silent");
            Check((int)Call(sonar, "CategoryOf", Zone("combat.areas")) == -1, "Combat zones remain outside object sonar");
            CheckPositionSettings(config, root);
            CheckSonar(config, manager, root, prefix);
            CheckSonarPlayback(repository);
            Check((string)Call(sonar, "ResolveCue", "Travel", "Door") == "Transition", "Removed cue falls back to category default");
            Check((string)Call(sonar, "ResolveCue", "Travel", "SILENT") == "silent", "Silent selection remains silent");
            CheckEventSettings(config, prefix, root, manager);
            CheckHazardSettings(config, root, manager);
            return "PASS: " + Checks + " settings, announcement, navigation and dual-binding checks; no game launch or speech.";
        }
        finally
        {
            foreach (string extension in new[] { ".cfg", ".json", ".json.bak", ".json.tmp" }) if (File.Exists(prefix + extension)) File.Delete(prefix + extension);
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
        Check(dropdown.GetLabel() == "Cardinal directions"
            && dropdown.Options.Select(option => option.Id).SequenceEqual(new[] { "Off", "GridAimingOnly", "Always" }),
            "Cardinal directions offers the three modes in order");
        Check(dropdown.GetValue() == "Grid aiming only" && checkbox.IsChecked && Read().EndsWith(" NW") && Read(true) == "5 N, 4 W",
            "Cardinal offsets initially apply only to grid aiming");
        Check(dropdown.SetSelected("Off") && dropdown.GetValue() == "Off" && Read().EndsWith(" NW") && Read(true).EndsWith(" NW"),
            "Off uses compass and distance in both contexts");
        Check(dropdown.SetSelected("Always") && dropdown.GetValue() == "Always" && Read() == "5 N, 4 W" && Read(true) == "5 N, 4 W",
            "Always uses cardinal offsets in both contexts");
        Check(checkbox.Toggle() && Read() == "5 north, 4 west", "Direction checkbox changes the selected mode independently");
        cardinal.BoxedValue = cardinal.DefaultValue;
        shorten.BoxedValue = shorten.DefaultValue;
        Check(dropdown.GetValue() == "Grid aiming only" && checkbox.IsChecked && Read().EndsWith(" NW") && Read(true) == "5 N, 4 W",
            "Mounted settings and readouts reflect reset values");
    }

    static void CheckHazardSettings(ConfigFile config, Panel root, UIManager manager)
    {
        var assembly = typeof(Plugin).Assembly;
        var system = assembly.GetType("InkboundAccess.Exploration.HazardAudioSystem");
        var screen = assembly.GetType("InkboundAccess.Screens.ModSettingsScreen");
        Call(system, "Initialize", config);
        ConfigEntryBase Entry(string key) => config[new ConfigDefinition("Hazard audio", key)];
        Check(Entry("OutsideMode").BoxedValue.ToString() == "Tones", "Hazard outside defaults to sizzles");
        Check(Entry("InsideMode").BoxedValue.ToString() == "Nearest", "Hazard inside defaults to nearest clear point");
        Check((bool)Entry("InsideBed").BoxedValue && (float)Entry("BedVolume").BoxedValue == 1f, "Inside bed defaults to enabled with a full-volume ceiling");
        Check((float)Entry("ExitPulsePeriod").BoxedValue == .2f && (float)Entry("ExitRoundGap").BoxedValue == .35f, "Exit cadence defaults match Grimdark");
        var tree = root.Add(new Tree("hazard-settings-checks"));
        foreach (var entry in config.Where(p => p.Key.Section == "Hazard audio").Select(p => p.Value).ToArray())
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
        Check(Entry("InsideMode").BoxedValue.ToString() == "Nearest", "Legacy inside tones clamp to nearest clear point");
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

    static void CheckSonarPlayback(string repository)
    {
        var sonar = typeof(Plugin).Assembly.GetType("InkboundAccess.Exploration.SonarSystem");
        var settings = typeof(Plugin).Assembly.GetType("InkboundAccess.Exploration.SonarSettings");
        var itemType = typeof(Plugin).Assembly.GetType("InkboundAccess.Exploration.ScanItem");
        var sourceType = sonar.GetNestedType("Source", BindingFlags.NonPublic);
        var audioField = typeof(Plugin).GetField("Audio", Static);
        var previous = audioField.GetValue(null);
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
                var first = Source(70001, "Rewards", "WallNorth");
                var second = Source(70002, "Rewards", "WallSouth");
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
                field.GetType().GetMethod("Played", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(field, new object[] { 70001, "WallNorth", 1d, 25d, 0d, "Rewards" });
                Call(sonar, "Suspend");
                Check(!audio.IsVoicePlaying("sonar:70001") && ((IDictionary)slots.GetValue(field)).Count == 1,
                    "Temporary presentation gates silence playback while retaining the pulse schedule");
                Call(sonar, "Reset");
                Check(((IDictionary)slots.GetValue(field)).Count == 0, "Actual context reset clears the schedule");
                var rewards = Call(settings, "Find", "Rewards", Enum.Parse(typeof(Plugin).Assembly.GetType("InkboundAccess.Exploration.SonarProfile"), "Combat"));
                var loop = (ConfigEntryBase)rewards.GetType().GetField("Loop", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(rewards);
                loop.BoxedValue = Enum.Parse(loop.DefaultValue.GetType(), "On");
                Check((bool)Call(sonar, "PlayTracking", first), "Tracking overlay plays when category loops");
                var records = (IDictionary)typeof(InkboundAccess.Audio.AudioManager).GetField("_voices", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(audio);
                string Cue(string voice) => ((InkboundAccess.Audio.SoundDefinition)records[voice].GetType().GetField("Definition").GetValue(records[voice])).Id;
                Check(Cue("sonar-track:70001") == "ObjectTracking", "Looping category uses dedicated tracking cue");
                Check((bool)Call(sonar, "Play", first), "Ordinary loop can play under tracking overlay");
                Hold(70001);
                sonar.GetField("_trackedId", Static).SetValue(null, (int?)70001);
                Call(sonar, "StopTracking");
                Check(audio.IsVoicePlaying("sonar:70001") && !records.Contains("sonar-track:70001"), "Stopping tracking preserves ordinary loop voices");
                loop.BoxedValue = Enum.Parse(loop.DefaultValue.GetType(), "Off");
                Check((bool)Call(sonar, "PlayTracking", first) && Cue("sonar-track:70001") == "WallNorth", "Tracking without looping uses the object sound");
                sonar.GetField("_trackedId", Static).SetValue(null, (int?)70001);
                Call(sonar, "SettingsChanged");
                Check((int?)sonar.GetField("_trackedId", Static).GetValue(null) == 70001 && records.Count == 0, "Settings refresh retains scanner target and releases old voices");
                int beforeFocus = (int)sonar.GetProperty("PingCount", Static).GetValue(null);
                Call(sonar, "Focus", first, 0d, true);
                Check((int?)sonar.GetField("_trackedId", Static).GetValue(null) == 70001, "Scanner focus automatically selects tracking target");
                Check((int)sonar.GetProperty("PingCount", Static).GetValue(null) == beforeFocus + 1 && Cue("sonar-track:70001") == "WallNorth",
                    "Focus sound is one immediate tracking pulse without duplicate playback");
                Call(sonar, "Focus", second, .1d, true);
                Check((int?)sonar.GetField("_trackedId", Static).GetValue(null) == 70002 && !records.Contains("sonar-track:70001"),
                    "Browsing replaces target and releases previous tracking voices");
                var tracking = (ConfigEntryBase)rewards.GetType().GetField("Tracking", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(rewards);
                tracking.BoxedValue = Enum.Parse(tracking.DefaultValue.GetType(), "Off");
                beforeFocus = (int)sonar.GetProperty("PingCount", Static).GetValue(null);
                Call(sonar, "Focus", first, .2d, true);
                Check(sonar.GetField("_trackedId", Static).GetValue(null) == null && records.Contains("sonar:70001")
                    && (int)sonar.GetProperty("PingCount", Static).GetValue(null) == beforeFocus + 1,
                    "Tracking off retains a single scanner focus cue and clears old tracking");
                tracking.BoxedValue = Enum.Parse(tracking.DefaultValue.GetType(), "On");
                Call(sonar, "Focus", first, .3d, false);
                Check((int?)sonar.GetField("_trackedId", Static).GetValue(null) == 70001 && records.Count == 0,
                    "Out-of-range scanner focus selects target without playing");
                Call(sonar, "Reset");
                Check(sonar.GetField("_trackedId", Static).GetValue(null) == null, "World reset clears tracked identity");
            }
            finally { Call(sonar, "Reset"); audioField.SetValue(null, previous); }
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
        Check(Category("Enemies", "Atheneum") == null && Category("Enemies", "Run") == null, "Enemies only configurable globally and in combat");
        Check(Category("Enemies", "Global") != null && Category("Enemies", "Combat") != null, "Enemy global fallback and combat settings exist");
        var enemy = Category("Enemies", "Combat");
        Check((bool)Get(enemy, "FocusEnabled") && !(bool)Get(enemy, "LoopEnabled") && (bool)Get(enemy, "TrackingEnabled"), "Default focus and tracking without looping");
        Switch(global + " Enemies", "Loop", "On");
        Check((bool)Get(enemy, "LoopEnabled"), "Category inherits global looping live");
        Switch(combat + " Enemies", "Loop", "Off");
        Check(!(bool)Get(enemy, "LoopEnabled"), "Combat category overrides global looping independently");
        Switch(combat + " Enemies", "FocusCue", "Off");
        Check(!(bool)Get(enemy, "FocusEnabled") && (bool)Get(enemy, "TrackingEnabled"), "Focus and tracking independent");
        Entry(global, "Volume").BoxedValue = .3f;
        Check(Math.Abs((float)Get(enemy, "EffectiveVolume") - .3f) < .001, "Volume follows global profile");
        Entry(global + " Enemies", "Volume").BoxedValue = .4f;
        Check(Math.Abs((float)Get(enemy, "EffectiveVolume") - .4f) < .001, "Global category override inherited");
        Entry(combat, "Volume").BoxedValue = .5f;
        Check(Math.Abs((float)Get(enemy, "EffectiveVolume") - .5f) < .001, "Context volume overrides fallback category");
        Entry(combat + " Enemies", "Volume").BoxedValue = .7f;
        Check(Math.Abs((float)Get(enemy, "EffectiveVolume") - .7f) < .001, "Context category has final priority");
        Entry(global + " Enemies", "Sound").BoxedValue = "LootChest";
        Check((string)Get(enemy, "EffectiveSound") == "LootChest", "Context inherits global sound");
        Entry(combat + " Enemies", "Sound").BoxedValue = "UnitsEnemy";
        Check((string)Get(enemy, "EffectiveSound") == "UnitsEnemy", "Context sound override");
        var sonarTree = root.Add(new Tree("sonar-checks"));
        Call(screen, "BuildSonar", sonarTree);
        var selector = (Dropdown)sonarTree.Children[0];
        Check(selector.Options.Count == 4 && sonarTree.Children.Skip(1).Take(5).All(c => c is Slider), "One profile dropdown followed by that profile's controls");
        manager.SetFocus(selector, announce: false);
        selector.SetValue(Profile("Combat"));
        Check(sonarTree.Children[0] == selector && !selector.Destroyed && manager.FocusedWidget == selector, "Profile refresh retains selector and focus");
        Check(sonarTree.Children.Count == 17, "Combat profile exposes five shared settings and eleven categories");
        Check(!config.Any(p => p.Key.Key == "TrackingNearDistance" || p.Key.Key == "TrackingFarDistance"), "Tracking thresholds are retired in favor of continuous distance");
        var enemyGroup = (TreeItem)sonarTree.Children[6];
        Check(enemyGroup.Children.Count == 6 && enemyGroup.Children.Take(4).All(c => c is Dropdown), "Category exposes three independent behaviors, sound, volume and range");
        var volume = (Slider)enemyGroup.Children[4];
        enemyGroup.SetExpanded(true, silent: true);
        manager.SetFocus(volume, announce: false);
        SendKey(manager, Key.Delete);
        Check(Entry(combat + " Enemies", "Volume").BoxedValue.Equals(-1f) && Math.Abs(volume.GetRawValue() - 50) < .001, "Delete restores current profile volume");
        var unrelated = root.Add(new Button("sonar-unrelated"));
        manager.SetFocus(unrelated, announce: false);
        selector.SetValue(Profile("Run"), silent: true);
        // A setting change updates live values without rebuilding or stealing focus.
        Entry(global, "Range").BoxedValue = 35f;
        Check(manager.FocusedWidget == unrelated && !enemyGroup.Destroyed, "Background preference changes retain widgets and other focus");
        selector.SetValue(Profile("Atheneum"));
        Check(sonarTree.Children.Count == 16 && !sonarTree.Children.Any(c => c.Id.EndsWith(":Enemies")), "Atheneum page excludes enemies");
        Check(Entry(run + " Pickups", "Loop").BoxedValue.ToString() == "Inherit", "Profile edits leave other contexts unchanged");
        Check(!config.Any(p => p.Key.Section == "Object sonar" || p.Key.Section.StartsWith("Object sonar in combat ")), "Retired settings removed");
        config.Save();
        var reloaded = new ConfigFile(prefix + ".cfg", false); Call(settings, "Initialize", reloaded);
        Check(reloaded[new ConfigDefinition(combat + " Enemies", "FocusCue")].BoxedValue.ToString() == "Off", "Independent category choices survive reload");
        string legacyFile = prefix + ".sonar.cfg";
        try
        {
            File.WriteAllText(legacyFile, "[Object sonar]\nMode = SelectedOnly\nVolume = 0.4\nRange = 30\nNearPulseInterval = 0.7\nFarPulseInterval = 2\n[Object sonar outside combat Pickups]\nMode = Always\nVolume = 0.8\nSound = LootChest\n[Object sonar in combat Enemies]\nMode = Disabled\n[Object sonar profile Run Pickups]\nLoop = Off\n");
            var legacy = new ConfigFile(legacyFile, false); Call(settings, "Initialize", legacy);
            object Value(string section, string key) => legacy[new ConfigDefinition(section, key)].BoxedValue;
            Check((float)Value(global, "Volume") == .4f && (float)Value(global, "Range") == 30f, "Migration preserves shared volume and range");
            Check((float)Value(global, "TrackingNearInterval") == .7f && (float)Value(global, "TrackingFarInterval") == 2f, "Migration preserves tracking cadence");
            Check(Value("Object sonar profile Atheneum Pickups", "Loop").ToString() == "On", "Outside-combat looping migrates to Atheneum");
            Check(Value(run + " Pickups", "Loop").ToString() == "Off", "Explicit new profile value wins migration");
            Check((float)Value(run + " Pickups", "Volume") == .8f && (string)Value(run + " Pickups", "Sound") == "LootChest", "Outside-combat sound and volume migrate to run");
            Check(Value(combat + " Enemies", "FocusCue").ToString() == "Off" && Value(combat + " Enemies", "Tracking").ToString() == "Off", "Disabled categories remain silent");
            var again = new ConfigFile(legacyFile, false); Call(settings, "Initialize", again);
            Check(again[new ConfigDefinition(run + " Pickups", "Loop")].BoxedValue.ToString() == "Off", "Migration stable on restart");
        }
        finally { if (File.Exists(legacyFile)) File.Delete(legacyFile); }
        Call(settings, "Initialize", config);
        screen.GetField("_sonarProfile", Static).SetValue(null, Profile("Global"));
    }
    static void CheckEventSettings(ConfigFile config, string prefix, Panel root, UIManager manager)
    {
        config.Bind("Events log", "AutomaticSpeech", false, "Legacy speech choice");
        config.Bind("Events log", "Binding", false, "Legacy category choice");
        config.Bind("Events log", "Enemies", false, "Legacy participant choice");
        var log = typeof(Plugin).Assembly.GetType("InkboundAccess.Events.GameEventLog");
        Call(log, "InitializeSettings", config);
        ConfigEntryBase Category(string key) => config[new ConfigDefinition("Events log categories", key)];
        ConfigEntryBase Person(string key) => config[new ConfigDefinition("Events log participants", key)];
        void Set(ConfigEntryBase entry, string mode) => entry.BoxedValue = Enum.Parse(entry.DefaultValue.GetType(), mode);
        Check(Category("Combat").BoxedValue.ToString() == "LogOnly", "Legacy speech-off migrates enabled categories to log only");
        Check(Category("Actions").BoxedValue.ToString() == "Disabled", "Legacy disabled category stays disabled");
        Check(Person("Enemies").BoxedValue.ToString() == "Disabled", "Legacy disabled participant stays disabled");
        Check(Category("Actions").DefaultValue.ToString() == "LogAndSpeech", "Reset defaults independent of migrated saved values");
        Check(!config.Any(p => p.Key.Section == "Events log"), "Legacy booleans retired");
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
        Check(loaded[new ConfigDefinition("Events log categories", "Combat")].BoxedValue.ToString() == "LogAndSpeech"
            && loaded[new ConfigDefinition("Events log categories", "Actions")].BoxedValue.ToString() == "Disabled", "Saved delivery modes survive restart without remigration");
        Check(loaded.Count(p => p.Key.Section == "Events log categories") == 10
            && !loaded.Any(p => p.Key.Section == "Events log categories" && new[] { "Binding", "Consumable", "Equipment", "Status", "Quests", "Stats" }.Contains(p.Key.Key)),
            "Migration removes retired event types and exposes the agreed ten types");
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
            history.Add(Row(500, "Combat", "Recorded combat")); history.Add(Row(501, "Actions", "Recorded action"));
            Call(screen, "Open");
            var eventRoot = manager.Get("events");
            var actionRow = manager.Get("events:entry:501");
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
