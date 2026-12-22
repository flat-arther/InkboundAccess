using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx.Configuration;
using InkboundAccess;
using InkboundAccess.Input;
using InkboundAccess.Speech;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using UnityEngine.InputSystem;
using InputBinding = InkboundAccess.Input.InputBinding;

// Runs on Unity's thread in a hidden, muted dev session. Restores changed preferences and bindings.
public static class InkboundQuery
{
    const BindingFlags Static = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
    static int Checks;
    static UIManager M => UIManager.Instance;
    static Type Settings => typeof(Plugin).Assembly.GetType("InkboundAccess.Screens.ModSettingsScreen");
    static Type Speech => typeof(ScreenReader);
    static void Check(bool condition, string message) { if (!condition) throw new Exception(message); Checks++; }
    static void Invoke(Type type, string method, params object[] args) => type.GetMethod(method, Static).Invoke(null, args);
    static void Tick() { Invoke(Settings, "Tick"); M.BeginTick(); M.EndTick(); M.BeginTick(); M.EndTick(); }
    static void Tap(Key key)
    {
        Invoke(typeof(ModInput), "InjectTransition", key, true);
        Invoke(typeof(ModInput), "InjectTransition", key, false);
        Tick();
    }
    static void TapChord(InputBinding binding)
    {
        var modifiers = new List<Key>();
        if (binding.Ctrl) modifiers.Add(Key.LeftCtrl);
        if (binding.Alt) modifiers.Add(Key.LeftAlt);
        if (binding.Shift) modifiers.Add(Key.LeftShift);
        if (binding.Gui) modifiers.Add(Key.LeftMeta);
        foreach (var key in modifiers) Invoke(typeof(ModInput), "InjectTransition", key, true);
        Tap(binding.Key);
        foreach (var key in modifiers) Invoke(typeof(ModInput), "InjectTransition", key, false);
        Tick();
    }
    static T Widget<T>(string id) where T : Widget => (T)M.Get(id);
    static void Focus(string id) { Check(M.SetFocus(M.Get(id), announce: false, exact: true), "Cannot focus " + id); }
    static void Click(string id) { Focus(id); Tap(Key.Enter); }
    static void Output(string name)
    {
        Widget<Dropdown>("modsettings:speech:output").SetValue(name);
        Tick();
    }

    public static object Run()
    {
        Check((bool)typeof(Plugin).Assembly.GetType("InkboundAccess.Diagnostics.DebugTestMute").GetField("Muted", Static).GetValue(null), "Run muted");
        var config = (ConfigFile)Settings.GetField("_config", Static).GetValue(null);
        var saved = config.ToDictionary(p => p.Value, p => p.Value.BoxedValue);
        string path = ModInput.GameBindingsFile;
        string bindings = File.Exists(path) ? File.ReadAllText(path) : null;
        string backup = File.Exists(path + ".bak") ? File.ReadAllText(path + ".bak") : null;
        string originalOutput = (string)Speech.GetProperty("Output", Static).GetValue(null, null);
        if (M.Get("modsettings") != null) Invoke(Settings, "Close");
        string previousFocus = M.FocusedWidget.Id;
        try
        {
            TapChord(new InputBinding { Key = Key.M, Ctrl = true });
            Check(M.FocusedWidget.Id == "modmenu:settings", "Ctrl+M opens on Settings");
            Click("modmenu:glossary");
            Check(M.ActiveRoot == Widget<Panel>("modsettings:glossary") && M.ActiveRoot.Children[0] is Tree && M.ActiveRoot.Children[1] is ListWidget, "Glossary opens separately");
            Check(M.ActiveRoot.Walk().OfType<Button>().All(w => w.GetLabel().Length > 0)
                && M.ActiveRoot.Walk().OfType<TreeItem>().All(w => w.GetDescription().Length > 0), "Glossary labels and group explanations");
            for (int step = 0; step < 4 && M.FocusedWidget is TreeItem; step++) Tap(Key.RightArrow);
            Check(M.FocusedWidget.Id == "modsettings:glossary:WallNorth", "First wall tone");
            Tap(Key.Enter); Tap(Key.Escape);
            Check(M.Get("modsettings:glossary:tree") == null && M.FocusedWidget.Id == "modmenu:glossary", "Glossary closes and returns focus");

            Click("modmenu:bindings");
            Check(M.ActiveRoot is Tree && M.ActiveRoot.Id == "inputhelp", "Key bindings opens input help");
            Tap(Key.Escape);
            Check(M.FocusedWidget.Id == previousFocus, "Input help returns to the original control");
            TapChord(new InputBinding { Key = Key.M, Ctrl = true });
            Click("modmenu:settings");
            var root = M.Get("modsettings");
            Check(root is Panel, "Settings panel");
            Check(root.Children.Count == 2 && root.Children[0] is Tree && string.IsNullOrEmpty(root.Children[0].GetLabel()), "Unlabelled tree and Reset");
            Check(M.Get("modsettings:tree:sonar") == null && M.Get("modsettings:tree:audio:sonar")?.Parent == M.Get("modsettings:tree:audio"), "Object sonar is inside Audio cues");
            Check(M.Get("modsettings:tree").Children.All(w => w.GetDescription().Length > 0), "Every top-level category has a description");
            Check(M.Get("modsettings:tree:audio").Children.OfType<TreeItem>().All(w => w.GetDescription().Length > 0), "Audio subcategories have descriptions");
            Check(M.Get("modsettings:speech:active") == null && M.Get("modsettings:speech:output").GetDescription().Contains(ScreenReader.ActiveReader), "Current output is in dropdown tooltip");
            Check(Widget<Checkbox>("modsettings:value:Speech:SpeakWhileUnfocused").IsChecked, "Background speech enabled by default");
            var roles = Widget<TreeItem>("modsettings:tree:ui:roles");
            Check(roles.Children[0] is Checkbox && roles.Children.Count == 23, "Role announcements have Enabled followed by each role");
            Check(M.Get("modsettings:value:UI Description:Enabled") is Checkbox && M.Get("modsettings:value:UI Position:Enabled") is Checkbox,
                "Tooltips and positions are global checkboxes");
            Check(M.Get("modsettings:tree:ui:tooltips") == null && M.Get("modsettings:tree:ui:positions") == null,
                "No tooltip or position role subtrees");
            var ui = M.Get("modsettings:tree:ui");
            Check(!ui.Children.Any(w => w.Id.Contains("Search")), "No search options in settings");
            Check(ui.Children.Count == 9 && !ui.Children.Any(w => w.Id.EndsWith(":ui_navigation") || w.Id.EndsWith(":ui_announcements")), "UI settings are flat apart from Roles");
            foreach (string section in new[] { "Sonar in combat", "Sonar out of combat" })
            {
                Check((bool)config[new ConfigDefinition(section, "SelectedOnly")].DefaultValue, "Selected-only defaults on for " + section);
                Check(Widget<Checkbox>("modsettings:value:" + section + ":SelectedOnly").IsChecked, "Selected-only installed preference on for " + section);
            }
            foreach (string section in new[] { "Sonar in combat categories", "Sonar out of combat categories", "Sonar selection categories" })
            {
                Check((bool)config[new ConfigDefinition(section, "Destructibles")].DefaultValue, "Destructibles default on for " + section);
                Check(Widget<Checkbox>("modsettings:value:" + section + ":Destructibles").IsChecked, "Destructibles installed preference on for " + section);
            }
            foreach (string key in new[] { "Combat", "Status", "Binding", "Consumable", "Equipment", "Resources", "Progression", "Quests", "Self", "Allies", "Enemies" })
            {
                string section = key == "Self" || key == "Allies" || key == "Enemies" ? "Events log participants" : "Events log categories";
                var setting = Widget<Dropdown>("modsettings:value:" + section + ":" + key);
                Check(setting.GetDescription().Length > 0, "Event explanation for " + key);
                Check(setting.Options.Select(o => o.Label.Get()).SequenceEqual(new[] { "Disabled", "Log only", "Log and speech" }), "Event delivery options for " + key);
            }
            Check(M.Get("modsettings:value:Events log:AutomaticSpeech") == null, "No redundant automatic-speech switch");
            int unmounts = 0;
            root.OnUnmounted.Subscribe(e => unmounts++);
            TapChord(new InputBinding { Key = Key.M, Ctrl = true });
            Check(M.Get("modsettings") == root, "Ctrl+M must not duplicate the panel");
            Check(M.FocusedWidget.Id == "modsettings:tree:audio", "Initial focus on first category");
            Tap(Key.RightArrow); Tap(Key.RightArrow);
            Check(M.FocusedWidget is Slider, "Tree enters real slider");
            var master = (Slider)M.FocusedWidget;
            var originalMaster = master.GetRawValue();
            master.SetValue(originalMaster == 100 ? 99 : originalMaster + 1);
            Check(Math.Abs(config[new ConfigDefinition("Mod audio", "MasterVolume")].BoxedValue is float n ? n * 100 - master.GetRawValue() : 999) < .01, "Slider persists same setting");
            Tap(Key.Tab); Check(M.FocusedWidget.Id == "modsettings:reset", "Tab to Reset");
            Check(M.Get("modsettings:close") == null, "No redundant Close control");
            Click("modsettings:reset");
            Check(M.ActiveRoot.Id == "modsettings:dialog", "Reset requires confirmation");
            Check(M.ActiveRoot.GetLabel() == "Reset mod settings" && M.Get("modsettings:dialog:explanation").GetLabel().Contains("Keyboard bindings are kept"), "Reset title and explanation are separate");
            Tap(Key.Escape);
            Check(M.FocusedWidget.Id == "modsettings:reset" && Math.Abs(master.GetRawValue() - originalMaster) > .5, "Cancel preserves settings and focus");
            master.SetValue(originalMaster);
            var speechGroup = Widget<TreeItem>("modsettings:tree:speech");
            speechGroup.Expand(silent: true);
            Focus("modsettings:speech:output");
            Check(Widget<Dropdown>("modsettings:speech:output").Options.Any(o => o.Id == "SAPI"), "SAPI available");
            Output("SAPI");
            Check(ScreenReader.ActiveReader == "SAPI", "SAPI selection applies immediately");
            var sapi = new Dictionary<string, object>();
            foreach (var key in new[] { "Volume", "Rate" })
            {
                var slider = Widget<Slider>("modsettings:speech:param:" + key);
                Check(slider != null, "SAPI " + key + " control");
                double old = slider.GetRawValue();
                slider.SetValue(old == 50 ? 51 : 50);
                var entry = (ConfigEntry<float>)Speech.GetProperty(key == "Volume" ? "VolumeSetting" : "RateSetting", Static).GetValue(null, null);
                Check(Math.Abs(entry.Value * 100 - slider.GetRawValue()) < .01, "SAPI persisted " + key);
                object[] args = { Speech.GetField("_backend", Static).GetValue(null), 0f };
                var native = typeof(Plugin).Assembly.GetType("InkboundAccess.Speech.Prism");
                var error = native.GetMethod("prism_backend_get_" + (key == "Volume" ? "volume" : "rate"), Static).Invoke(null, args);
                Check(Convert.ToInt32(error) == 0 && Math.Abs((float)args[1] - entry.Value) < .06, "Native SAPI " + key + " changed");
                slider.SetValue(old);
                sapi[key] = slider.GetRawValue();
            }
            var voices = Widget<Dropdown>("modsettings:speech:param:voice");
            Check(voices != null && voices.Options.Count > 0, "SAPI voice choices");
            var originalVoice = voices.RawValue;
            if (voices.Options.Count > 1)
            {
                voices.SetSelectedIndex(voices.SelectedIndex == 0 ? 1 : 0);
                Check((string)Speech.GetProperty("VoiceSetting", Static).GetValue(null, null).GetType().GetProperty("Value").GetValue(Speech.GetProperty("VoiceSetting", Static).GetValue(null, null), null) == (string)voices.RawValue, "Voice stored by name");
                voices.SetValue(originalVoice);
            }
            var volumeWidget = M.Get("modsettings:speech:param:Volume");
            Speech.GetField("_availabilityDirty", Static).SetValue(null, 1);
            Invoke(Speech, "Tick"); Tick();
            Check(M.Get("modsettings:speech:param:Volume") == volumeWidget && M.Get("modsettings:speech:param:voice") == voices,
                "Availability refresh retains unchanged backend widgets");
            Output("auto");
            Check(ScreenReader.ActiveReader == "NVDA", "Automatic returns to running screen reader");
            Check(M.Get("modsettings:speech:param:Volume") == null && M.Get("modsettings:speech:param:voice") == null, "Screen reader hides unsupported TTS controls");
            var backend = Speech.GetField("_backend", Static).GetValue(null);
            Speech.GetField("_availabilityDirty", Static).SetValue(null, 1);
            Invoke(Speech, "Tick"); Tick();
            Check(Equals(backend, Speech.GetField("_backend", Static).GetValue(null)), "Availability refresh retains unchanged backend");
            Check(M.FocusedWidget.Id == "modsettings:speech:output", "Output refresh preserves focus");

            var controlGroup = Widget<TreeItem>("modsettings:tree:controls");
            controlGroup.Expand(silent: true);
            var definition = ModInput.GetGameBindings().First();
            var actionGroup = Widget<TreeItem>("modsettings:binding:" + definition.Id);
            actionGroup.Expand(silent: true);
            var bindingGroup = Widget<TreeItem>(actionGroup.Id + ":slot:0");
            bindingGroup.Expand(silent: true);
            Click(bindingGroup.Id + ":change");
            Check(M.ActiveRoot.Id == "modsettings:capture", "Binding capture");
            TapChord(new InputBinding { Key = Key.M, Ctrl = true });
            Check(M.ActiveRoot.Id == "modsettings:capture" && M.FocusedWidget.GetDescription().Contains("reserved"), "Reserved global chord stays in capture");
            var conflict = ModInput.GetGameBindings().First(b => b.Id != definition.Id && b.Key != Key.Escape);
            TapChord(conflict);
            Check(M.ActiveRoot.Id == "modsettings:capture" && M.FocusedWidget.GetDescription().Contains("Already bound"), "Conflicting chord rejected");
            Tap(Key.Escape); Check(M.FocusedWidget.Id == bindingGroup.Id + ":change", "Cancel binding capture");
            var unused = new[] { Key.F10, Key.F11, Key.F9 }.First(k => !ModInput.GetGameBindings().Any(b => b.Key == k && !b.Ctrl && !b.Alt && !b.Shift && !b.Gui));
            Click(bindingGroup.Id + ":change"); Tap(unused);
            Check(ModInput.GetGameBindings().First(b => b.Id == definition.Id).Key == unused, "Rebinding applies immediately");
            ModInput.LoadGameBindings();
            Check(ModInput.GetGameBindings().First(b => b.Id == definition.Id).Key == unused, "Rebinding persists");
            Click(bindingGroup.Id + ":unbind");
            Check(!ModInput.GetGameBindings().Any(b => b.Id == definition.Id), "Unbind applies");
            Click(bindingGroup.Id + ":reset");
            Check(ModInput.GetGameBindings().Any(b => b.Id == definition.Id), "Restore default binding");
            var secondSlot = Widget<TreeItem>(actionGroup.Id + ":slot:1");
            secondSlot.Expand(silent: true);
            Click(secondSlot.Id + ":change"); Tap(unused);
            Check(ModInput.GetGameBindings().Count(b => b.Id == definition.Id) == 2, "Secondary UI binding applies");
            Check(controlGroup.Children.Last().Id == "modsettings:controls:reset", "Controls reset is last");
            master.SetValue(42);
            Click("modsettings:controls:reset");
            Check(M.ActiveRoot.GetLabel() == "Reset controls", "Controls have separate reset confirmation");
            Click("modsettings:confirm:yes");
            Check(ModInput.GetGameBindings().Count(b => b.Id == definition.Id) == 1 && Math.Abs(master.GetRawValue() - 42) < .01, "Controls reset keeps mod settings");
            var scannerChords = ModInput.GetGameBindings().Where(b => b.Id == "ScannerMoveToTarget").Select(b => b.Key).ToArray();
            Check(scannerChords.SequenceEqual(new[] { Key.Home, Key.Slash }) && M.Get("modsettings:binding:ScannerJumpToTarget") == null, "Scanner Home and Slash share one action");
            string beforeResetBindings = File.ReadAllText(path);
            master.SetValue(42);
            Click("modsettings:reset");
            Click("modsettings:confirm:yes");
            Check(Math.Abs(master.GetRawValue() - 100) < .01, "Confirmed reset applies defaults");
            Check(File.ReadAllText(path) == beforeResetBindings, "Settings reset keeps keyboard bindings");
            Check(M.FocusedWidget.Id == "modsettings:reset", "Confirmed reset returns to its button");
            Click("modsettings:reset");
            string dialogFocus = M.FocusedWidget.Id;
            Speech.GetField("_availabilityDirty", Static).SetValue(null, 1);
            Invoke(Speech, "Tick"); Tick();
            Check(M.FocusedWidget.Id == dialogFocus && M.ActiveRoot.Id == "modsettings:dialog", "Background speech refresh never steals modal focus");
            Tap(Key.Escape);
            Check(M.Get("modsettings") == root && unmounts == 0, "Changes never remount panel");
            Tap(Key.Escape);
            Check(M.FocusedWidget.Id == "modmenu:settings", "Return to Settings");
            Tap(Key.Escape);
            Check(M.Get("modsettings") == null && M.FocusedWidget.Id == previousFocus, "Close restores previous screen focus");
            return new Dictionary<string, object> { ["checks"] = Checks, ["sapi"] = sapi, ["result"] = "PASS" };
        }
        finally
        {
            foreach (var pair in saved) pair.Key.BoxedValue = pair.Value;
            Invoke(Speech, "SetOutput", originalOutput);
            Invoke(Speech, "ApplyParameters");
            if (M.Get("modsettings") != null) Invoke(Settings, "Close");
            Invoke(Settings, "CloseGlossary");
            if (M.Get("modmenu") != null) M.Remove("modmenu", destroy: true);
            if (bindings == null) { if (File.Exists(path)) File.Delete(path); }
            else File.WriteAllText(path, bindings);
            ModInput.LoadGameBindings();
            if (backup == null) { if (File.Exists(path + ".bak")) File.Delete(path + ".bak"); }
            else File.WriteAllText(path + ".bak", backup);
        }
    }
}
