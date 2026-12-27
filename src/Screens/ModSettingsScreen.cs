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
        private static Panel _root, _transient;
        private static Panel _glossary;
        private static Tree _tree;
        private static TreeItem _speech;
        private static Dropdown _output;
        private static Dropdown _voiceChoice;
        private static string _parameterBackend;
        private static string[] _parameterVoices;
        private static Widget _owner;
        private static int _speechRevision;
        private static readonly List<ConfigEntryBase> Exposed = new List<ConfigEntryBase>();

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
            ModMenuScreen.Initialize();
            HelpScreen.Initialize();
        }

        private static void ApplyMaster()
        {
            Diagnostics.DebugTestMute.SetAudioVolume(_master.Value);
        }

        internal static void Open()
        {
            if (_root?.Manager != null) return;
            var manager = UIManager.Instance;
            _owner = HelpOverlay.Owner(manager);
            _root = new Panel("modsettings") { Label = L("title"), TrapInput = true,
                Layer = manager.GetQueue().Select(w => w.GetLayer()).DefaultIfEmpty(0).Max() + 1 };
            _tree = _root.Add(new Tree("modsettings:tree") { ConsumeNavigationAtBoundary = true });
            Exposed.Clear();
            BuildGroup(_tree, "audio", audio =>
            {
                AddEntry(audio, _master);
                BuildGroup(audio, "chat_audio", chat =>
                {
                    AddEntry(chat, ChatScreen.LocalSoundVolume);
                    AddEntry(chat, ChatScreen.PartySoundVolume);
                });
                BuildGroup(audio, "cursor_audio", cursor => Section(cursor, "Cursor audio"));
                BuildGroup(audio, "walls", walls => Section(walls, "Wall tones"));
                BuildGroup(audio, "hazards", hazards =>
                {
                    foreach (var entry in HazardAudioSystem.Settings) AddEntry(hazards, entry);
                });
                BuildSonar(Group(audio, "sonar"));
            });
            BuildGroup(_tree, "navigation", navigation => Section(navigation, "Navigation"));
            BuildGroup(_tree, "announcements", BuildAnnouncements);
            BuildGroup(_tree, "ui", BuildUI);
            BuildControls(Group(_tree, "controls"));
            _speech = Group(_tree, "speech");
            BuildSpeech();
            AddEntry(_tree, ModLog.Bind(_config));
            Action speechChanged = () => ScreenLifecycle.Schedule(RefreshSpeech);
            ScreenReader.SettingsChanged += speechChanged;
            _root.Own(() => ScreenReader.SettingsChanged -= speechChanged);
            _root.Add(new Button("modsettings:reset", () => Confirm("reset_title", L("reset_confirm"), Reset)) { Label = L("reset") }).QuickNav(Key.R);
            _root.Bind(new InputBinding { Id = "Close", Key = Key.Escape, AllowRepeat = false,
                Description = "modsettings.close", Action = e => { e.Prevent(); Close(); } });
            manager.Add(_root, focusTarget: _tree);
        }

        private static void BuildAnnouncements(Container announcements)
        {
            BuildGroup(announcements, "events", events =>
            {
                AddEntry(events, GameEventLog.PanelDetails);
                AddEntry(events, GameEventLog.BufferDetails);
                foreach (var entry in GameEventLog.OutputSettings) AddEntry(events, entry);
            });
            BuildGroup(announcements, "chat", chat =>
            {
                foreach (var entry in ChatScreen.OutputSettings)
                {
                    Exposed.Add(entry);
                    chat.Add(ChatScreen.CreateOutputControl(Id(entry), entry));
                }
            });
        }

        private static void BuildGroup(Container parent, string key, Action<Container> build)
        {
            var group = Group(parent, key);
            // Nested builders also register their entries for the whole-screen reset.
            int start = Exposed.Count;
            build(group);
            var entries = Exposed.Skip(start).ToArray();
            AddReset(group, () => ResetEntries(entries));
        }

        private static void AddReset(Container parent, Action reset, Func<string> name = null)
        {
            parent.Add(new Button(parent.Id + ":reset", () =>
            {
                string category = name?.Invoke() ?? parent.GetLabel();
                Confirm("reset_defaults", Loc.T("modsettings.reset_category_confirm", new { category }), () =>
                {
                    try { reset(); }
                    catch (Exception e)
                    {
                        Plugin.Log.LogError("[settings:reset] " + e);
                        ScreenReader.Say(Loc.T("modsettings.reset_failed"));
                        return;
                    }
                    ScreenReader.Say(Loc.T("modsettings.category_reset", new { category }));
                });
            }) { Label = L("reset_defaults") });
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
            if (entry is ConfigEntry<Verbosity> logging)
            {
                var options = Enum.GetValues(typeof(Verbosity)).Cast<Verbosity>()
                    .Select(level => new DropdownOption { Id = level.ToString(), Value = level,
                        Label = L("logging." + level), Description = L("option.LoggingLevel." + level) });
                var dropdown = parent.Add(new Dropdown(Id(entry), options) { Label = label,
                    Value = new Dynamic<string>(() => Loc.T("modsettings.logging." + logging.Value)),
                    ValueSetter = value => logging.Value = (Verbosity)value });
                dropdown.SetValue(logging.Value, silent: true);
                dropdown.Listen(dropdown.OnOpened, e => { if (e.When == EventWhen.Before) dropdown.SetValue(logging.Value, silent: true); });
            }
            else if (entry is ConfigEntry<AudioLoopMode> loop)
                AddLoopMode(parent, loop, label);
            else if (entry is ConfigEntry<EventOutput> output)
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
                bool speed = key == "CursorExplorationSpeed" || key == "CursorCombatSpeed"
                    || key == "CursorFineExplorationSpeed" || key == "CursorFineCombatSpeed";
                bool rate = key == "CursorRate" || key == "CursorFineRate";
                bool step = key == "CursorStep" || key == "CursorFineStep";
                Dynamic<bool> hidden = default;
                if (speed || rate || step)
                {
                    string mode = key.StartsWith("CursorFine") ? "CursorFineContinuous" : "CursorContinuous";
                    var continuous = (ConfigEntry<bool>)_config["Navigation", mode];
                    hidden = new Dynamic<bool>(() => continuous.Value != speed);
                }
                bool percentage = max == 1;
                double scale = percentage ? 100 : 1;
                parent.Add(new Slider(Id(entry)) { Label = label, Description = SettingDescription(key),
                    Hidden = hidden, Min = min * scale, Max = max * scale, Step = percentage ? 1 : .1, PageStep = percentage ? 10 : 1,
                    ValueGetter = () => number.Value * scale,
                    ValueSetter = value => { number.Value = (float)(value / scale); ChangedNumber(number); },
                    FormatValue = value => Loc.T("modsettings." + (speed ? "speed" : rate ? "rate" : percentage ? "percent" : key.Contains("Period") || key.EndsWith("Gap") || key.EndsWith("Interval") ? "seconds" : "meters"),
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

        private static void AddLoopMode(Container parent, ConfigEntry<AudioLoopMode> entry, Dynamic<string> label,
            Func<AudioLoopMode> inherited = null)
        {
            var options = Enum.GetValues(typeof(AudioLoopMode)).Cast<AudioLoopMode>()
                .Where(mode => inherited != null || mode != AudioLoopMode.Inherit)
                .Select(mode => new DropdownOption { Id = mode.ToString(), Value = mode,
                    Label = new Dynamic<string>(() => Loc.T("audio_loop." + mode)) });
            var choice = parent.Add(new Dropdown(Id(entry), options) { Label = label,
                Description = new Dynamic<string>(() => Loc.T("audio_loop.help")),
                Value = new Dynamic<string>(() => entry.Value == AudioLoopMode.Inherit && inherited != null
                    ? Loc.T("sonar.inherit", new { value = Loc.T("audio_loop." + inherited()) })
                    : Loc.T("audio_loop." + entry.Value)),
                ValueSetter = value => entry.Value = (AudioLoopMode)value });
            choice.SetValue(entry.Value, silent: true);
            choice.Listen(choice.OnOpened, e => { if (e.When == EventWhen.Before) choice.SetValue(entry.Value, silent: true); });
        }

        private static Dynamic<string> SettingDescription(string key)
        {
            // Explain consequences and unfamiliar navigation only; names and units speak for themselves.
            switch (key)
            {
                case "InsideBed": case "BedVolume": case "OutsideGuidanceVolume": case "InsideGuidanceVolume": case "ExitPulsePeriod": case "ExitRoundGap":
                case "StackedTransitions": case "TransitionVolume":
                case "FollowCursor": case "TreeHomeEndCurrentDepth":
                case "UseCastingOriginForCursorDistance": case "UseCursorOriginForScannerDistance":
                case "FollowScanner": case "ShortenDirections": case "BindingRangeLock": case "BindingShapeHints":
                case "SimplifyTreeNavigation": case "FocusTabStripOnFirstEntry": case "TokenSplitLength":
                    return L("help." + key);
                default: return default;
            }
        }

        private static void BuildUI(Container parent)
        {
            foreach (var item in new[] { (SpeechElement.Description, "tooltips"), (SpeechElement.Position, "positions"), (SpeechElement.Shortcut, "shortcuts"), (SpeechElement.Role, "roles") })
            {
                if (item.Item1 != SpeechElement.Role)
                {
                    var toggle = UIPreferences.Announcements[item.Item1];
                    Exposed.Add(toggle);
                    parent.Add(new Checkbox(Id(toggle)) { Label = L(item.Item2),
                        ValueGetter = () => toggle.Value, ValueSetter = value => toggle.Value = value });
                    continue;
                }
                BuildGroup(parent, item.Item2, group =>
                {
                    AddEntry(group, UIPreferences.Announcements[item.Item1]);
                    foreach (string role in UIPreferences.Roles)
                    {
                        var entry = UIPreferences.PerRole[item.Item1][role];
                        Exposed.Add(entry);
                        group.Add(new Checkbox(Id(entry)) { Label = new Dynamic<string>(() => Loc.T("role." + role)),
                            ValueGetter = () => entry.Value, ValueSetter = value => entry.Value = value });
                    }
                });
            }
            Section(parent, "UI navigation");
        }

        private static void ChangedNumber(ConfigEntry<float> number)
        {
            string section = number.Definition.Section, key = number.Definition.Key;
            if (section == "Cursor audio")
            {
                Preview(key == "CursorStepVolume" ? "CursorStep" : "CursorHazard", number.Value);
                return;
            }
            if (section == "Chat audio")
            {
                Preview(key == "ChatLocalVolume" ? "ChatLocal" : "ChatParty", number.Value);
                return;
            }
            if (key != "Volume" && key != "MasterVolume" && key != "BedVolume" && key != "OutsideGuidanceVolume"
                && key != "InsideGuidanceVolume") return;
            string cue = key == "BedVolume" ? "HazardBedLeft" : key == "InsideGuidanceVolume" ? "HazardExitPointer" : section == "Wall tones" ? "WallNorth" : section == "Hazard audio" ? "HazardNorth"
                : "LootVault";
            Preview(cue, key == "MasterVolume" ? .6f : number.Value);
        }

        private static List<DropdownOption> SpeechOutputOptions()
        {
            var options = new List<DropdownOption> { new DropdownOption { Id = "auto", Label = L("automatic"), Description = L("option.output.auto") } };
            options.AddRange(ScreenReader.AvailableOutputs.Keys.Select(name => new DropdownOption { Id = name, Label = name }));
            if (!options.Any(o => o.Id == ScreenReader.Output))
                options.Add(new DropdownOption { Id = ScreenReader.Output, Label = ScreenReader.Output });
            return options;
        }

        private static void BuildSpeech()
        {
            _parameterBackend = null; _parameterVoices = null; _voiceChoice = null;
            _output = _speech.Add(new Dropdown("modsettings:speech:output", SpeechOutputOptions()) { Label = L("output"),
                Description = new Dynamic<string>(() => ScreenReader.Output == "auto"
                    ? Loc.T("modsettings.current_output", new { output = ScreenReader.ActiveReader ?? Loc.T("modsettings.unavailable") })
                    : string.Empty),
                ValueSetter = value => ScreenReader.SetOutput((string)value) });
            _output.SetValue(ScreenReader.Output, silent: true);
            AddEntry(_speech, ScreenReader.SpeakWhileUnfocused);
            AddReset(_speech, () => ResetEntries(SpeechEntries(), speech: true));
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
                    FormatValue = amount => Loc.T("modsettings.percent", new { value = amount.ToString("0") }) }, _speech.Children.Count - 1);
            }
            if (ScreenReader.VoiceSetting != null)
            {
                var entry = ScreenReader.VoiceSetting;
                var voices = ScreenReader.Voices.Where(v => v.Length != 0).Distinct().Select(v => new DropdownOption { Id = v, Label = v });
                var voice = _speech.Add(new Dropdown("modsettings:speech:param:voice", voices) { Label = L("voice"),
                    ValueSetter = value => { entry.Value = (string)value; ScreenReader.ApplyParameters(); } }, _speech.Children.Count - 1);
                voice.SetValue(entry.Value, silent: true);
                _voiceChoice = voice;
            }
            _speechRevision = ScreenReader.SettingsRevision;
        }

        internal static void Tick()
        {
            if (_root?.Manager == null) return;
            var manager = UIManager.Instance;
            if (_owner != null && _owner.Manager != manager) { Close(); return; }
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
                    var options = SpeechOutputOptions();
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
            SoundPreview.Stop();
            manager.Batch(() =>
            {
                if (_transient?.Manager == manager) manager.Remove(_transient.Id, destroy: true, announce: false);
                _transient = null;
                manager.Remove(_root.Id, destroy: true);
            });
            _root = null; _tree = null; _speech = null; _output = null; _owner = null;
            Exposed.Clear();
        }

        private static IEnumerable<ConfigEntryBase> SpeechEntries() =>
            _config.Where(p => p.Key.Section == "Speech" || p.Key.Section.StartsWith("Speech ")).Select(p => p.Value);

        private static void Reset()
        {
            ResetEntries(Exposed.Concat(SpeechEntries()), speech: true);
            ScreenReader.Say(Loc.T("modsettings.settings_reset"));
        }

        private static void ResetEntries(IEnumerable<ConfigEntryBase> entries, bool speech = false)
        {
            bool save = _config.SaveOnConfigSet;
            try
            {
                _config.SaveOnConfigSet = false;
                foreach (var entry in entries.Distinct().ToArray())
                    entry.BoxedValue = entry.DefaultValue;
            }
            finally { _config.SaveOnConfigSet = save; _config.Save(); }
            if (speech)
            {
                ScreenReader.ApplyParameters();
                RefreshSpeech();
                if (_voiceChoice != null && ScreenReader.VoiceSetting != null) _voiceChoice.SetValue(ScreenReader.VoiceSetting.Value, silent: true);
            }
        }

        private static void Confirm(string title, Dynamic<string> prompt, Action action)
        {
            ShowDialog(title, prompt, new Button("modsettings:confirm:yes", action) { Label = L("reset_defaults") });
        }

        private static void ShowDialog(string title, Dynamic<string> prompt, Button action)
        {
            var manager = UIManager.Instance;
            var owner = manager.ActiveRoot;
            Dialog dialog = null;
            void Dismiss()
            {
                manager.Batch(() => { manager.Remove(dialog.Id, destroy: true); _transient = null; });
            }
            action.Listen(action.OnActivation, e => { if (e.When == EventWhen.After) Dismiss(); });
            dialog = Dialog.Make("modsettings:dialog", L(title), new[] { new StaticText("modsettings:dialog:explanation") { Label = prompt } },
                new[] { action, new Button("modsettings:dialog:cancel", Dismiss) { Label = L("cancel") } });
            dialog.SetActionShortcuts(Key.R, Key.X);
            dialog.Layer = owner.GetLayer() + 1;
            _transient = dialog;
            dialog.Listen(dialog.OnCancel, e => { if (e.When == EventWhen.After) Dismiss(); });
            manager.Add(dialog);
        }

        private static void Preview(string cue, float volume)
        {
            SoundPreview.Play(.65f, () => UIManager.Instance.ActiveRoot == _root,
                new PreviewTone { Cue = cue, Volume = volume });
        }

        internal static void OpenGlossary()
        {
            if (_glossary?.Manager != null) return;
            var manager = UIManager.Instance;
            _glossary = new Panel("modsettings:glossary")
            {
                Label = L("glossary"), Layer = manager.ActiveRoot.GetLayer() + 1,
                TrapInput = true, ConsumeNavigationAtBoundary = true,
            };
            BuildGlossary(_glossary, Plugin.Audio?.History.Recent);
            _glossary.Own(SoundPreview.Stop);
            _glossary.Bind(new InputBinding { Id = "Close", Key = Key.Escape, AllowRepeat = false,
                Description = "modmenu.close_glossary", Action = e => { e.Prevent(); CloseGlossary(); } });
            manager.Add(_glossary);
        }

        internal static void CloseGlossary()
        {
            if (_glossary == null) return;
            _glossary.Manager?.Remove(_glossary.Id, destroy: true);
            _glossary = null;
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
                        primary = UIManager.ChordText(ModInput.GetActionBinding(action.Id, 0)),
                        secondary = UIManager.ChordText(ModInput.GetActionBinding(action.Id, 1)),
                    })),
                };
                for (int i = 0; i < 2; i++)
                {
                    int slot = i;
                    var binding = group.Add(new TreeItem(group.Id + ":slot:" + slot) {
                        Label = new Dynamic<string>(() => Loc.T(slot == 0 ? "modsettings.primary_binding" : "modsettings.secondary_binding")),
                        State = new Dynamic<string>(() => UIManager.ChordText(ModInput.GetActionBinding(action.Id, slot))) });
                    binding.Add(new Button(binding.Id + ":change", () => CaptureBinding(action, slot)) { Label = L("rebind") });
                    binding.Add(new Button(binding.Id + ":unbind", () => SaveAndSpeak(action.Id, null, slot: slot)) { Label = L("unbind") });
                    binding.Add(new Button(binding.Id + ":reset", () => SaveAndSpeak(action.Id, null, reset: true, slot: slot)) { Label = L("reset_defaults") });
                }
                AddReset(group, () => ModInput.ResetActionBindings(action.Id), () => Loc.T(action.Description));
                parent.Add(group);
            }
            parent.Add(new Button("modsettings:controls:reset", () => Confirm("reset_controls_title", L("reset_controls_confirm"), () =>
            {
                try { ModInput.ResetBindings(); ScreenReader.Say(Loc.T("modsettings.controls_reset")); }
                catch (Exception e) { Plugin.Log.LogError("[settings:bindings] " + e); ScreenReader.Say(Loc.T("modsettings.save_failed")); }
            })) { Label = L("reset_defaults") });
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
            ScreenReader.Say(saved == null ? Loc.T("modsettings.unbound") : Loc.T("modsettings.binding_set", new { chord = UIManager.ChordText(saved) }));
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
