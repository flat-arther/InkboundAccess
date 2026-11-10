using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BepInEx.Configuration;
using InkboundAccess.Audio;
using InkboundAccess.Events;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using InkboundAccess.Speech;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using UnityEngine;
using UnityEngine.InputSystem;
using InputBinding = InkboundAccess.Input.InputBinding;
using Tree = InkboundAccess.UI.Widgets.Tree;

namespace InkboundAccess.Screens
{
    /// <summary>One settings tree and an independent, extensible row of actions.</summary>
    internal static class ModSettingsScreen
    {
        private static ConfigFile _config;
        private static ConfigEntry<float> _master;
        private static Panel _root, _glossary, _transient;
        private static Tree _tree;
        private static TreeItem _speech;
        private static Dropdown _output;
        private static Dropdown _voiceChoice;
        private static string _parameterBackend;
        private static string[] _parameterVoices;
        private static Widget _owner;
        private static UIManager.FocusCapture _returnFocus;
        private static int _speechRevision;
        private static string _preview;
        private static float _previewEnd;
        private static readonly List<ConfigEntryBase> Exposed = new List<ConfigEntryBase>();
        private static readonly List<(Dropdown Widget, ConfigEntry<string> Entry)> Choices = new List<(Dropdown, ConfigEntry<string>)>();
        private const string PreviewVoice = "mod-settings:preview";

        private static Dynamic<string> L(string key) => new Dynamic<string>(() => Loc.T("modsettings." + key));
        private static string Id(ConfigEntryBase entry) => "modsettings:value:" + entry.Definition.Section + ":" + entry.Definition.Key;

        internal static void Initialize(ConfigFile config)
        {
            _config = config;
            _master = config.Bind("Mod audio", "MasterVolume", 1f,
                new ConfigDescription("Master volume of mod audio cues, independent of game audio and speech.", new AcceptableValueRange<float>(0, 1)));
            ApplyMaster();
            _master.SettingChanged += (s, e) => ApplyMaster();
            UIManager.Instance.BindGesture(new InputBinding { Id = "ModSettings.Open", Key = Key.F12, Phase = InputPhase.Press,
                Description = "modsettings.open", AllowRepeat = false,
                Action = e => { e.Prevent(); Open(); } });
        }

        private static void ApplyMaster()
        {
            Diagnostics.DebugTestMute.SetAudioVolume(_master.Value);
        }

        internal static void Open()
        {
            if (_root?.Manager != null) return;
            var manager = UIManager.Instance;
            _owner = manager.ActiveRoot;
            _returnFocus = manager.CaptureFocus(_owner);
            _root = new Panel("modsettings") { Label = L("title"), TrapInput = true,
                Layer = manager.GetQueue().Select(w => w.GetLayer()).DefaultIfEmpty(0).Max() + 1 };
            _tree = _root.Add(new Tree("modsettings:tree") { Label = L("title"), ConsumeNavigationAtBoundary = true });
            Exposed.Clear(); Choices.Clear();
            var audio = Group(_tree, "audio");
            AddEntry(audio, _master);
            Section(Group(audio, "walls"), "Wall tones");
            Section(Group(audio, "hazards"), "Hazard audio");
            var sonar = Group(audio, "sonar");
            var combat = Group(sonar, "combat");
            Section(combat, "Sonar in combat");
            Section(Group(combat, "categories"), "Sonar in combat categories");
            var exploration = Group(sonar, "exploration");
            Section(exploration, "Sonar out of combat");
            Section(Group(exploration, "categories"), "Sonar out of combat categories");
            var selection = Group(sonar, "selection");
            Section(selection, "Sonar");
            Section(Group(selection, "categories"), "Sonar selection categories");
            var sounds = Group(sonar, "sounds");
            sounds.Description = L("help.sound");
            Section(sounds, "Sonar sounds");
            Section(Group(_tree, "navigation"), "Navigation");
            var announcements = Group(_tree, "announcements");
            announcements.Description = L("help.event_category");
            foreach (var entry in GameEventLog.OutputSettings) AddEntry(announcements, entry);
            BuildUI(Group(_tree, "ui"));
            BuildControls(Group(_tree, "controls"));
            _speech = Group(_tree, "speech");
            BuildSpeech();
            // Each button is a Tab stop. This row can grow without changing tree navigation.
            _root.Add(new Button("modsettings:glossary", OpenGlossary) { Label = L("glossary") });
            _root.Add(new Button("modsettings:reset", () => Confirm("reset_title", "reset_confirm", Reset)) { Label = L("reset") });
            _root.Add(new Button("modsettings:close", Close) { Label = L("close") });
            _root.Bind(new InputBinding { Id = "Close", Key = Key.Escape, AllowRepeat = false,
                Description = "modsettings.close", Action = e => { e.Prevent(); Close(); } });
            manager.Add(_root, focusTarget: _tree);
        }

        private static TreeItem Group(Container parent, string key)
        {
            var group = parent.Add(new TreeItem(parent.Id + ":" + key) { Label = L(key), Description = L("category." + key) });
            return group;
        }

        private static void Section(Container parent, string section)
        {
            foreach (var pair in _config.Where(p => p.Key.Section == section).ToArray()) AddEntry(parent, pair.Value);
        }

        private static void AddEntry(Container parent, ConfigEntryBase entry)
        {
            Exposed.Add(entry);
            string key = entry.Definition.Key;
            var label = L("key." + key);
            if (entry is ConfigEntry<EventOutput> output)
                parent.Add(EventOutputControls.Create(Id(entry), output, label));
            else if (entry is ConfigEntry<bool> boolean)
            {
                parent.Add(new Checkbox(Id(entry)) { Label = label,
                    Description = entry.Definition.Section == "Events log" && key != "AutomaticSpeech" ? L("help.event." + key) : SettingDescription(key),
                    ValueGetter = () => boolean.Value, ValueSetter = value => boolean.Value = value });
            }
            else if (entry is ConfigEntry<float> number)
            {
                var range = number.Description.AcceptableValues as AcceptableValueRange<float>;
                float min = range?.MinValue ?? 0, max = range?.MaxValue ?? 1;
                bool percentage = max == 1;
                double scale = percentage ? 100 : 1;
                parent.Add(new Slider(Id(entry)) { Label = label, Description = SettingDescription(key),
                    Min = min * scale, Max = max * scale, Step = percentage ? 1 : .1, PageStep = percentage ? 10 : 1,
                    ValueGetter = () => number.Value * scale,
                    ValueSetter = value => { number.Value = (float)(value / scale); ChangedNumber(number); },
                    FormatValue = value => Loc.T("modsettings." + (percentage ? "percent" : key.Contains("Period") ? "seconds" : "meters"),
                        new { value = value.ToString("0.##", CultureInfo.CurrentCulture) }) });
            }
            else if (entry is ConfigEntry<int> integer)
            {
                var range = integer.Description.AcceptableValues as AcceptableValueRange<int>;
                parent.Add(new Slider(Id(entry)) { Label = label, Description = SettingDescription(key),
                    Min = range?.MinValue ?? 0, Max = range?.MaxValue ?? 1000, Step = 5, PageStep = 25,
                    ValueGetter = () => integer.Value, ValueSetter = value => integer.Value = (int)value,
                    FormatValue = value => Loc.T("modsettings.characters", new { value = (int)value }) });
            }
            else if (entry is ConfigEntry<string> sound)
            {
                var options = new List<DropdownOption> { new DropdownOption { Id = "silent", Label = L("silent") } };
                options.AddRange(AudioSounds.All.GroupBy(s => s.Tag + "/" + s.File).Select(g => g.First()).Select(s =>
                    new DropdownOption { Id = s.Id, Label = new Dynamic<string>(() => Loc.T(s.Name)),
                        Description = new Dynamic<string>(() => Loc.T(s.Description)) }));
                var choice = parent.Add(new Dropdown(Id(entry), options) { Label = label,
                    ValueSetter = value => { sound.Value = (string)value; Preview(sound.Value, .6f); } });
                choice.SetValue(Exploration.SonarSystem.ResolveCue(sound.Definition.Key, sound.Value), silent: true);
                Choices.Add((choice, sound));
            }
        }

        private static Dynamic<string> SettingDescription(string key)
        {
            // Explain consequences and unfamiliar navigation only; names and units speak for themselves.
            switch (key)
            {
                case "MasterVolume": case "GroundHazards": case "SelectedOnly": case "SelectionPings":
                case "AimRelativeWalking": case "PolarCursor": case "TreeHomeEndCurrentDepth":
                case "SimplifyTreeNavigation": case "FocusTabStripOnFirstEntry": case "TokenSplitLength":
                    return L("help." + key);
                default: return default;
            }
        }

        private static void BuildUI(Container parent)
        {
            foreach (var item in new[] { (SpeechElement.Description, "tooltips"), (SpeechElement.Position, "positions"), (SpeechElement.Role, "roles") })
            {
                if (item.Item1 != SpeechElement.Role)
                {
                    var toggle = UIPreferences.Announcements[item.Item1];
                    Exposed.Add(toggle);
                    parent.Add(new Checkbox(Id(toggle)) { Label = L(item.Item2),
                        ValueGetter = () => toggle.Value, ValueSetter = value => toggle.Value = value });
                    continue;
                }
                var group = Group(parent, item.Item2);
                AddEntry(group, UIPreferences.Announcements[item.Item1]);
                foreach (string role in UIPreferences.Roles)
                {
                    var entry = UIPreferences.PerRole[item.Item1][role];
                    Exposed.Add(entry);
                    group.Add(new Checkbox(Id(entry)) { Label = new Dynamic<string>(() => Loc.T("role." + role)),
                        ValueGetter = () => entry.Value, ValueSetter = value => entry.Value = value });
                }
            }
            Section(parent, "UI navigation");
        }

        private static void ChangedNumber(ConfigEntry<float> number)
        {
            string section = number.Definition.Section, key = number.Definition.Key;
            if (key != "Volume" && key != "EnemyVolume" && key != "MasterVolume") return;
            string cue = section == "Wall tones" ? "WallNorth" : section == "Hazard audio" ? "HazardNorth"
                : key == "EnemyVolume" ? "UnitsEnemy" : "LootChest";
            Preview(cue, key == "MasterVolume" ? .6f : number.Value);
        }

        private static void BuildSpeech()
        {
            _parameterBackend = null; _parameterVoices = null; _voiceChoice = null;
            var options = new List<DropdownOption> { new DropdownOption { Id = "auto", Label = L("automatic") } };
            options.AddRange(ScreenReader.AvailableOutputs.Keys.Select(name => new DropdownOption { Id = name, Label = name }));
            if (!options.Any(o => o.Id == ScreenReader.Output))
                options.Add(new DropdownOption { Id = ScreenReader.Output, Label = ScreenReader.Output });
            _output = _speech.Add(new Dropdown("modsettings:speech:output", options) { Label = L("output"),
                Description = new Dynamic<string>(() => Loc.T("modsettings.current_output", new { output = ScreenReader.ActiveReader ?? Loc.T("modsettings.unavailable") })),
                ValueSetter = value => ScreenReader.SetOutput((string)value) });
            _output.SetValue(ScreenReader.Output, silent: true);
            AddEntry(_speech, ScreenReader.SpeakWhileUnfocused);
            RefreshSpeechParameters();
        }

        private static void RefreshSpeechParameters()
        {
            var voicesNow = ScreenReader.Voices.ToArray();
            if (_parameterBackend == ScreenReader.ActiveReader && _parameterVoices != null && _parameterVoices.SequenceEqual(voicesNow))
            {
                if (_voiceChoice != null) _voiceChoice.SetValue(ScreenReader.VoiceSetting.Value, silent: true);
                _speechRevision = ScreenReader.SettingsRevision;
                return;
            }
            _parameterBackend = ScreenReader.ActiveReader; _parameterVoices = voicesNow; _voiceChoice = null;
            // Only backend-specific controls change. Keep the output dropdown and all other settings.
            foreach (var child in _speech.GetChildren().Where(w => w.Id.StartsWith("modsettings:speech:param:")).ToArray())
                _speech.RemoveChild(child, destroy: true);
            foreach (var entry in new[] { ScreenReader.VolumeSetting, ScreenReader.RateSetting })
            {
                if (entry == null) continue;
                var value = entry;
                _speech.Add(new Slider("modsettings:speech:param:" + entry.Definition.Key) { Label = L("key." + entry.Definition.Key),
                    Min = 0, Max = 100, Step = 1, PageStep = 10,
                    ValueGetter = () => value.Value * 100,
                    ValueSetter = amount => { value.Value = (float)amount / 100; ScreenReader.ApplyParameters(); },
                    FormatValue = amount => Loc.T("modsettings.percent", new { value = amount.ToString("0") }) });
            }
            if (ScreenReader.VoiceSetting != null)
            {
                var entry = ScreenReader.VoiceSetting;
                var voices = ScreenReader.Voices.Where(v => v.Length != 0).Distinct().Select(v => new DropdownOption { Id = v, Label = v });
                var voice = _speech.Add(new Dropdown("modsettings:speech:param:voice", voices) { Label = L("voice"),
                    ValueSetter = value => { entry.Value = (string)value; ScreenReader.ApplyParameters(); } });
                voice.SetValue(entry.Value, silent: true);
                _voiceChoice = voice;
            }
            _speechRevision = ScreenReader.SettingsRevision;
        }

        internal static void Tick()
        {
            if (_preview != null && (Time.unscaledTime >= _previewEnd || !Application.isFocused)) StopPreview();
            if (_root?.Manager == null) return;
            var manager = UIManager.Instance;
            if (_owner != null && _owner.Manager != manager) { Close(); return; }
            if (manager.ActiveRoot != _root && _glossary?.Manager == null) StopPreview();
            if (_speechRevision != ScreenReader.SettingsRevision)
            {
                manager.Batch(() =>
                {
                    var focus = manager.CaptureFocus(_speech);
                    var options = new List<DropdownOption> { new DropdownOption { Id = "auto", Label = L("automatic") } };
                    options.AddRange(ScreenReader.AvailableOutputs.Keys.Select(name => new DropdownOption { Id = name, Label = name }));
                    if (!options.Any(o => o.Id == ScreenReader.Output)) options.Add(new DropdownOption { Id = ScreenReader.Output, Label = ScreenReader.Output });
                    if (!_output.Options.Select(o => o.Id).SequenceEqual(options.Select(o => o.Id))) _output.SetOptions(options);
                    _output.SetValue(ScreenReader.Output, silent: true);
                    RefreshSpeechParameters();
                    manager.RestoreFocus(_speech, focus, announce: false);
                }, announce: false);
            }
        }

        private static void Close()
        {
            var manager = UIManager.Instance;
            if (_root == null) return;
            StopPreview();
            manager.Batch(() =>
            {
                if (_glossary?.Manager == manager) manager.Remove(_glossary.Id, destroy: true, announce: false);
                if (_transient?.Manager == manager) manager.Remove(_transient.Id, destroy: true, announce: false);
                _glossary = null; _transient = null;
                manager.Remove(_root.Id, destroy: true, announce: false);
                if (_owner?.Manager == manager && manager.GetTop() == _owner) manager.RestoreFocus(_owner, _returnFocus);
            });
            _root = null; _tree = null; _speech = null; _output = null; _owner = null; _returnFocus = null;
            Exposed.Clear(); Choices.Clear();
        }

        private static void Reset()
        {
            bool save = _config.SaveOnConfigSet;
            try
            {
                _config.SaveOnConfigSet = false;
                // Bindings have their own reset; never reset diagnostics or unrelated config sections.
                foreach (var entry in Exposed.Concat(_config.Where(p => p.Key.Section == "Speech" || p.Key.Section.StartsWith("Speech ")).Select(p => p.Value)).Distinct().ToArray())
                    entry.BoxedValue = entry.DefaultValue;
            }
            finally { _config.SaveOnConfigSet = save; _config.Save(); }
            ScreenReader.ApplyParameters();
            if (_voiceChoice != null && ScreenReader.VoiceSetting != null) _voiceChoice.SetValue(ScreenReader.VoiceSetting.Value, silent: true);
            foreach (var pair in Choices) pair.Widget.SetValue(Exploration.SonarSystem.ResolveCue(pair.Entry.Definition.Key, pair.Entry.Value), silent: true);
        }

        private static void Confirm(string title, string prompt, Action action)
        {
            ShowDialog(title, prompt, new Button("modsettings:confirm:yes", action) { Label = L("reset_defaults") });
        }

        private static void ShowDialog(string title, string prompt, Button action)
        {
            var manager = UIManager.Instance;
            var owner = manager.ActiveRoot;
            var focus = manager.CaptureFocus(owner);
            Dialog dialog = null;
            void Dismiss()
            {
                manager.Batch(() => { manager.Remove(dialog.Id, destroy: true, announce: false); _transient = null;
                    if (owner?.Manager == manager && manager.GetTop() == owner) manager.RestoreFocus(owner, focus); });
            }
            action.Listen(action.OnActivation, e => { if (e.When == EventWhen.After) Dismiss(); });
            dialog = Dialog.Make("modsettings:dialog", L(title), new[] { new StaticText("modsettings:dialog:explanation") { Label = L(prompt) } },
                new[] { new Button("modsettings:dialog:cancel", Dismiss) { Label = L("cancel") }, action });
            dialog.Layer = owner.GetLayer() + 1;
            _transient = dialog;
            dialog.Listen(dialog.OnCancel, e => { if (e.When == EventWhen.After) Dismiss(); });
            manager.Add(dialog);
        }

        private static void Preview(string cue, float volume)
        {
            StopPreview();
            if (cue == "silent" || Plugin.Audio == null || Diagnostics.DebugTestMute.Muted) return;
            Plugin.Audio.PlayVoiceAt(PreviewVoice, cue, Vector3.zero, volume, new PlaybackOptions { Listener = Vector3.zero });
            _preview = cue; _previewEnd = Time.unscaledTime + .65f;
        }

        private static void StopPreview()
        {
            if (_preview != null) Plugin.Audio?.ReleaseVoice(PreviewVoice);
            _preview = null;
        }

        private static void OpenGlossary()
        {
            if (_glossary?.Manager != null) return;
            var manager = UIManager.Instance;
            var focus = manager.CaptureFocus(_root);
            _glossary = new Panel("modsettings:glossary:panel") { Label = L("glossary"), Layer = _root.GetLayer() + 1, TrapInput = true };
            var sounds = _glossary.Add(new ListWidget("modsettings:glossary:list") { Label = L("glossary"), ConsumeNavigationAtBoundary = true });
            foreach (var sound in AudioSounds.All.GroupBy(s => s.Tag + "/" + s.File).Select(g => g.First()))
            {
                var cue = sound;
                sounds.Add(new Button("modsettings:glossary:" + sound.Id, () => Preview(cue.Id, 1)) {
                    Label = new Dynamic<string>(() => Loc.T(cue.Name)), Description = new Dynamic<string>(() => Loc.T(cue.Description)) });
            }
            void Dismiss()
            {
                StopPreview();
                manager.Batch(() => { manager.Remove(_glossary.Id, destroy: true, announce: false); _glossary = null;
                    if (_root?.Manager == manager && manager.GetTop() == _root) manager.RestoreFocus(_root, focus); });
            }
            _glossary.Add(new Button("modsettings:glossary:close", Dismiss) { Label = L("close") });
            _glossary.Bind(new InputBinding { Id = "Close", Key = Key.Escape, AllowRepeat = false,
                Description = "modsettings.close", Action = e => { e.Prevent(); Dismiss(); } });
            manager.Add(_glossary, focusTarget: sounds);
        }

        private static void BuildControls(Container parent)
        {
            foreach (var definition in ModInput.GetActionDefinitions().ToArray())
            {
                var action = definition;
                // Assemble the small binding subtree before adding it to the full settings tree.
                // Each Add validates occupied IDs; adding its leaves after attachment repeatedly
                // scanned every unrelated setting and previously built binding.
                var group = new TreeItem("modsettings:binding:" + action.Id) { Label = new Dynamic<string>(() => Loc.T(action.Description)) };
                for (int i = 0; i < 2; i++)
                {
                    int slot = i;
                    var binding = group.Add(new TreeItem(group.Id + ":slot:" + slot) {
                        Label = new Dynamic<string>(() => Loc.T("modsettings.binding_slot", new { number = slot + 1 })),
                        State = new Dynamic<string>(() => ChordText(ModInput.GetActionBinding(action.Id, slot))) });
                    binding.Add(new Button(binding.Id + ":change", () => CaptureBinding(action, slot)) { Label = L("rebind") });
                    binding.Add(new Button(binding.Id + ":unbind", () => SaveBinding(action.Id, null, slot: slot)) { Label = L("unbind") });
                    binding.Add(new Button(binding.Id + ":reset", () => SaveBinding(action.Id, null, reset: true, slot: slot)) { Label = L("reset_binding") });
                }
                parent.Add(group);
            }
            parent.Add(new Button("modsettings:controls:reset", () => Confirm("reset_controls_title", "reset_controls_confirm", () =>
            {
                try { ModInput.ResetBindings(); }
                catch (Exception e) { Plugin.Log.LogError("[settings:bindings] " + e); ScreenReader.Say(Loc.T("modsettings.save_failed")); }
            })) { Label = L("reset_defaults") });
        }

        private static string ChordText(InputBinding binding)
        {
            if (binding == null) return Loc.T("modsettings.unbound");
            return Loc.T("modsettings.chord", new { ctrl = binding.Ctrl ? Loc.T("modsettings.ctrl") : "",
                alt = binding.Alt ? Loc.T("modsettings.alt") : "", shift = binding.Shift ? Loc.T("modsettings.shift") : "",
                gui = binding.Gui ? Loc.T("modsettings.gui") : "", key = UIManager.KeyName(binding.Key) });
        }

        private static void SaveBinding(string id, InputBinding chord, bool reset = false, int slot = 0)
        {
            try { ModInput.SaveBinding(id, chord, reset, slot); }
            catch (Exception e) { Plugin.Log.LogError("[settings:bindings] " + e); ScreenReader.Say(Loc.T("modsettings.save_failed")); }
        }

        private sealed class Capture : Widget, IKeyCapture
        {
            internal Action<InputEvent> Captured;
            internal Capture() : base("modsettings:capture:key") { }
            public void CaptureInput(InputEvent e) => HandleInput(e);
            public override void HandleInput(InputEvent e)
            {
                // Route capture through shared dispatch, including its initial-key speech policy.
                if (e.Key == Key.LeftShift || e.Key == Key.RightShift || e.Key == Key.LeftCtrl || e.Key == Key.RightCtrl
                    || e.Key == Key.LeftAlt || e.Key == Key.RightAlt || e.Key == Key.LeftMeta || e.Key == Key.RightMeta) { e.Prevent(); return; }
                Bind(new InputBinding { Id = "Capture", Key = e.Key, Shift = e.Shift, Ctrl = e.Ctrl, Alt = e.Alt, Gui = e.Gui,
                    AllowRepeat = false, Description = "modsettings.rebind", Action = input => { input.Prevent(); Captured(input); } });
                base.HandleInput(e);
            }
        }

        private static void CaptureBinding(InputBinding action, int slot)
        {
            var manager = UIManager.Instance;
            var focus = manager.CaptureFocus(_root);
            var panel = new Panel("modsettings:capture") { Label = L("capture"), Layer = _root.GetLayer() + 1, TrapInput = true };
            _transient = panel;
            var capture = panel.Add(new Capture { Label = L("capture_help") });
            void Dismiss()
            {
                manager.Batch(() => { manager.Remove(panel.Id, destroy: true, announce: false); _transient = null;
                    if (_root?.Manager == manager && manager.GetTop() == _root) manager.RestoreFocus(_root, focus); });
            }
            capture.Captured = e =>
            {
                if (e.Key == Key.Escape) { Dismiss(); return; }
                bool reserved = manager.IsGestureChord(e);
                var current = ModInput.GetActionBinding(action.Id, slot);
                var clash = ModInput.GetGameBindings().FirstOrDefault(b => !ReferenceEquals(b, current) && b.MatchesChord(e));
                if (reserved || clash != null)
                {
                    capture.Description = Loc.T(reserved ? "modsettings.reserved" : "modsettings.conflict", new { action = clash == null ? "" : Loc.T(clash.Description) });
                    capture.Announce(); return;
                }
                SaveBinding(action.Id, action.WithChord(e.Key, e.Shift, e.Ctrl, e.Alt, e.Gui), slot: slot);
                Dismiss();
            };
            manager.Add(panel, focusTarget: capture);
        }
    }
}
