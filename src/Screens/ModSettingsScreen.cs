using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BepInEx.Configuration;
using InkboundAccess.Audio;
using InkboundAccess.Events;
using InkboundAccess.Exploration;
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
    internal static partial class ModSettingsScreen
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
        private static int _speechRevision;
        private static string _preview;
        private static float _previewEnd;
        private static readonly List<ConfigEntryBase> Exposed = new List<ConfigEntryBase>();
        private const string PreviewVoice = "mod-settings:preview";

        private static Dynamic<string> L(string key) => new Dynamic<string>(() => Loc.T("modsettings." + key));
        private static string Id(ConfigEntryBase entry) => "modsettings:value:" + entry.Definition.Section + ":" + entry.Definition.Key;

        internal static void Initialize(ConfigFile config)
        {
            _config = config;
            ChatScreen.InitializeSettings(config);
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
            _root = new Panel("modsettings") { Label = L("title"), TrapInput = true,
                Layer = manager.GetQueue().Select(w => w.GetLayer()).DefaultIfEmpty(0).Max() + 1 };
            _tree = _root.Add(new Tree("modsettings:tree") { Label = L("title"), ConsumeNavigationAtBoundary = true });
            Exposed.Clear();
            var audio = Group(_tree, "audio");
            AddEntry(audio, _master);
            Section(Group(audio, "walls"), "Wall tones");
            Section(Group(audio, "hazards"), "Hazard audio");
            var sonar = Group(audio, "sonar");
            BuildSonar(sonar);
            Section(Group(_tree, "navigation"), "Navigation");
            BuildAnnouncements(Group(_tree, "announcements"));
            BuildUI(Group(_tree, "ui"));
            BuildControls(Group(_tree, "controls"));
            _speech = Group(_tree, "speech");
            BuildSpeech();
            Action speechChanged = () => ScreenLifecycle.Schedule(RefreshSpeech);
            ScreenReader.SettingsChanged += speechChanged;
            _root.Own(() => ScreenReader.SettingsChanged -= speechChanged);
            // Each button is a Tab stop. This row can grow without changing tree navigation.
            _root.Add(new Button("modsettings:glossary", OpenGlossary) { Label = L("glossary") });
            _root.Add(new Button("modsettings:reset", () => Confirm("reset_title", "reset_confirm", Reset)) { Label = L("reset") });
            _root.Bind(new InputBinding { Id = "Close", Key = Key.Escape, AllowRepeat = false,
                Description = "modsettings.close", Action = e => { e.Prevent(); Close(); } });
            manager.Add(_root, focusTarget: _tree);
        }

        private static void BuildAnnouncements(Container announcements)
        {
            var events = Group(announcements, "events");
            foreach (var entry in GameEventLog.OutputSettings) AddEntry(events, entry);
            var chat = Group(announcements, "chat");
            foreach (var entry in ChatScreen.OutputSettings)
            {
                Exposed.Add(entry);
                chat.Add(ChatScreen.CreateOutputControl(Id(entry), entry));
            }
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
                parent.Add(EventOutputControls.Create(Id(entry), output,
                    new Dynamic<string>(() => Loc.T("log.filter." + entry.Definition.Key))));
            else if (entry is ConfigEntry<HazardAudioMode> hazardMode)
            {
                string ModeLabel(HazardAudioMode mode) => Loc.T(key == "InsideMode" && mode == HazardAudioMode.Pulse
                    ? "hazard_audio.mode.Sweep" : "hazard_audio.mode." + mode);
                var options = Enum.GetValues(typeof(HazardAudioMode)).Cast<HazardAudioMode>()
                    .Where(mode => entry.Description.AcceptableValues?.IsValid(mode) != false)
                    .Select(mode => new DropdownOption { Id = mode.ToString(), Value = mode,
                        Label = new Dynamic<string>(() => ModeLabel(mode)), Description = L("option." + key + "." + mode) });
                var dropdown = parent.Add(new Dropdown(Id(entry), options) { Label = label,
                    Value = new Dynamic<string>(() => ModeLabel(hazardMode.Value)),
                    ValueSetter = value => hazardMode.Value = (HazardAudioMode)value });
                dropdown.SetValue(hazardMode.Value, silent: true);
                dropdown.Listen(dropdown.OnOpened, e => { if (e.When == EventWhen.Before) dropdown.SetValue(hazardMode.Value, silent: true); });
            }
            else if (entry is ConfigEntry<CardinalDirectionsMode> cardinalDirections)
            {
                Dynamic<string> ModeLabel(CardinalDirectionsMode mode) => L("cardinal_directions." + mode);
                var options = Enum.GetValues(typeof(CardinalDirectionsMode)).Cast<CardinalDirectionsMode>()
                    .Select(mode => new DropdownOption { Id = mode.ToString(), Value = mode, Label = ModeLabel(mode),
                        Description = L("option.CardinalDirections." + mode) });
                var dropdown = parent.Add(new Dropdown(Id(entry), options) { Label = label,
                    Value = new Dynamic<string>(() => ModeLabel(cardinalDirections.Value).Get()),
                    ValueSetter = value => cardinalDirections.Value = (CardinalDirectionsMode)value });
                dropdown.SetValue(cardinalDirections.Value, silent: true);
                dropdown.Listen(dropdown.OnOpened, e => { if (e.When == EventWhen.Before) dropdown.SetValue(cardinalDirections.Value, silent: true); });
            }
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
                    FormatValue = value => Loc.T("modsettings." + (percentage ? "percent" : key.Contains("Period") || key.EndsWith("Gap") || key.EndsWith("Interval") ? "seconds" : "meters"),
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
        }

        private static Dynamic<string> SettingDescription(string key)
        {
            // Explain consequences and unfamiliar navigation only; names and units speak for themselves.
            switch (key)
            {
                case "MasterVolume": case "GroundHazards":
                case "InsideBed": case "BedVolume": case "OutsideGuidanceVolume": case "InsideGuidanceVolume": case "ExitPulsePeriod": case "ExitRoundGap":
                case "StackedTransitions": case "TransitionVolume":
                case "AimRelativeWalking": case "PolarCursor": case "FollowCursorWhileAiming": case "TreeHomeEndCurrentDepth":
                case "UseCastingOriginForCursorDistance": case "UseCursorOriginForScannerDistance":
                case "FollowScanner": case "ShortenDirections": case "BindingRangeLock":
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
            if (key != "Volume" && key != "MasterVolume" && key != "BedVolume" && key != "OutsideGuidanceVolume"
                && key != "InsideGuidanceVolume") return;
            string cue = key == "BedVolume" ? "HazardBedLeft" : key == "InsideGuidanceVolume" ? "HazardExitPointer" : section == "Wall tones" ? "WallNorth" : section == "Hazard audio" ? "HazardNorth"
                : "LootChest";
            Preview(cue, key == "MasterVolume" ? .6f : number.Value);
        }

        private static void BuildSpeech()
        {
            _parameterBackend = null; _parameterVoices = null; _voiceChoice = null;
            var options = new List<DropdownOption> { new DropdownOption { Id = "auto", Label = L("automatic"), Description = L("option.output.auto") } };
            options.AddRange(ScreenReader.AvailableOutputs.Keys.Select(name => new DropdownOption { Id = name, Label = name, Description = L("option.output.named") }));
            if (!options.Any(o => o.Id == ScreenReader.Output))
                options.Add(new DropdownOption { Id = ScreenReader.Output, Label = ScreenReader.Output, Description = L("option.output.named") });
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
        }

        internal static void RefreshSpeech()
        {
            if (_root?.Manager == null) return;
            var manager = _root.Manager;
            if (_speechRevision != ScreenReader.SettingsRevision)
            {
                manager.Batch(() =>
                {
                    var focus = manager.CaptureFocus(_speech);
                    var options = new List<DropdownOption> { new DropdownOption { Id = "auto", Label = L("automatic"), Description = L("option.output.auto") } };
                    options.AddRange(ScreenReader.AvailableOutputs.Keys.Select(name => new DropdownOption { Id = name, Label = name, Description = L("option.output.named") }));
                    if (!options.Any(o => o.Id == ScreenReader.Output)) options.Add(new DropdownOption { Id = ScreenReader.Output, Label = ScreenReader.Output, Description = L("option.output.named") });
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
                manager.Remove(_root.Id, destroy: true);
            });
            _root = null; _tree = null; _speech = null; _output = null; _owner = null;
            Exposed.Clear();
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
            ScreenReader.Say(Loc.T("modsettings.settings_reset"));
        }

        private static void Confirm(string title, string prompt, Action action)
        {
            ShowDialog(title, prompt, new Button("modsettings:confirm:yes", action) { Label = L("reset_defaults") });
        }

        private static void ShowDialog(string title, string prompt, Button action)
        {
            var manager = UIManager.Instance;
            var owner = manager.ActiveRoot;
            Dialog dialog = null;
            void Dismiss()
            {
                manager.Batch(() => { manager.Remove(dialog.Id, destroy: true); _transient = null; });
            }
            action.Listen(action.OnActivation, e => { if (e.When == EventWhen.After) Dismiss(); });
            dialog = Dialog.Make("modsettings:dialog", L(title), new[] { new StaticText("modsettings:dialog:explanation") { Label = L(prompt) } },
                new[] { action, new Button("modsettings:dialog:cancel", Dismiss) { Label = L("cancel") } });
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
                manager.Batch(() => { manager.Remove(_glossary.Id, destroy: true); _glossary = null; });
            }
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
                var group = new TreeItem("modsettings:binding:" + action.Id)
                {
                    Label = new Dynamic<string>(() => Loc.T("modsettings.action_bindings", new
                    {
                        action = Loc.T(action.Description),
                        primary = ChordText(ModInput.GetActionBinding(action.Id, 0)),
                        secondary = ChordText(ModInput.GetActionBinding(action.Id, 1)),
                    })),
                };
                for (int i = 0; i < 2; i++)
                {
                    int slot = i;
                    var binding = group.Add(new TreeItem(group.Id + ":slot:" + slot) {
                        Label = new Dynamic<string>(() => Loc.T(slot == 0 ? "modsettings.primary_binding" : "modsettings.secondary_binding")),
                        State = new Dynamic<string>(() => ChordText(ModInput.GetActionBinding(action.Id, slot))) });
                    binding.Add(new Button(binding.Id + ":change", () => CaptureBinding(action, slot)) { Label = L("rebind") });
                    binding.Add(new Button(binding.Id + ":unbind", () => SaveAndSpeak(action.Id, null, slot: slot)) { Label = L("unbind") });
                    binding.Add(new Button(binding.Id + ":reset", () => SaveAndSpeak(action.Id, null, reset: true, slot: slot)) { Label = L("reset_binding") });
                }
                parent.Add(group);
            }
            parent.Add(new Button("modsettings:controls:reset", () => Confirm("reset_controls_title", "reset_controls_confirm", () =>
            {
                try { ModInput.ResetBindings(); ScreenReader.Say(Loc.T("modsettings.controls_reset")); }
                catch (Exception e) { Plugin.Log.LogError("[settings:bindings] " + e); ScreenReader.Say(Loc.T("modsettings.save_failed")); }
            })) { Label = L("reset_defaults") });
        }

        internal static string ChordText(InputBinding binding)
        {
            if (binding == null) return Loc.T("modsettings.unbound");
            return Loc.T("modsettings.chord", new { ctrl = binding.Ctrl ? Loc.T("modsettings.ctrl") : "",
                alt = binding.Alt ? Loc.T("modsettings.alt") : "", shift = binding.Shift ? Loc.T("modsettings.shift") : "",
                gui = binding.Gui ? Loc.T("modsettings.gui") : "", key = UIManager.KeyName(binding.Key) });
        }

        private static bool SaveBinding(string id, InputBinding chord, bool reset = false, int slot = 0)
        {
            try { ModInput.SaveBinding(id, chord, reset, slot); return true; }
            catch (Exception e) { Plugin.Log.LogError("[settings:bindings] " + e); ScreenReader.Say(Loc.T("modsettings.save_failed")); return false; }
        }

        /// <summary>Saves a slot and reads back its resulting binding: "Bound to" the chord, or Unbound.</summary>
        private static void SaveAndSpeak(string id, InputBinding chord, bool reset = false, int slot = 0)
        {
            if (!SaveBinding(id, chord, reset, slot)) return;
            var saved = ModInput.GetActionBinding(id, slot);
            ScreenReader.Say(saved == null ? Loc.T("modsettings.unbound") : Loc.T("modsettings.binding_set", new { chord = ChordText(saved) }));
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
            var panel = new Panel("modsettings:capture") { Label = L("capture"), Layer = _root.GetLayer() + 1, TrapInput = true };
            _transient = panel;
            var capture = panel.Add(new Capture { Label = L("capture_help") });
            void Dismiss()
            {
                manager.Batch(() => { manager.Remove(panel.Id, destroy: true); _transient = null; });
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
                // Speak the saved chord before closing; the manager then announces the returning focus.
                SaveAndSpeak(action.Id, action.WithChord(e.Key, e.Shift, e.Ctrl, e.Alt, e.Gui), slot: slot);
                Dismiss();
            };
            manager.Add(panel, focusTarget: capture);
        }
    }
}
