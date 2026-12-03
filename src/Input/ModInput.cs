using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using InkboundAccess.Events;
using InkboundAccess.Localization;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.LowLevel;

namespace InkboundAccess.Input
{
    /// <summary>
    /// Owns keyboard input for the mod. Keyboard state and text events are consumed before the Input System
    /// applies them, so native game bindings never run. Keyboard transitions are delivered synchronously to
    /// <see cref="Input"/> subscribers, held keys repeat to subscribers only, and OS text input is delivered
    /// to <see cref="CharInput"/> subscribers. Blocking does not depend on whether a widget handles an event.
    /// </summary>
    public static class ModInput
    {
        private const double RepeatDelay = 0.5;
        private const double RepeatInterval = 0.033;

        private sealed class GameAction
        {
            public string Id;
            public InputBinding Default;
            public InputBinding Binding;
            public InputBinding Default2, Binding2;
        }

        private struct Chord
        {
            public Key Key;
            public bool Shift, Ctrl, Alt, Gui;
        }

        // Key -> time of the next repeat.
        private static readonly Dictionary<Key, double> _held = new Dictionary<Key, double>();
        private static readonly HashSet<Key> _imeKeys = new HashSet<Key>();
        private static readonly List<GameAction> _gameActions = new List<GameAction>();
        // Id -> chord, or null for an action the user unbound.
        private static readonly Dictionary<string, Chord?> _overrides = new Dictionary<string, Chord?>();
        private static readonly Dictionary<string, Chord?> _secondaryOverrides = new Dictionary<string, Chord?>();
        private static char _highSurrogate;
        private static bool _running;
        private static Func<string, bool> _imeTarget;
        private static Keyboard _imeKeyboard;
        private static IMECompositionMode _previousImeMode;
        private static bool _imeComposing, _imeEnded;
        private static readonly StringBuilder _imeCommit = new StringBuilder();

        public static readonly EventSource<InputEvent> Input = new EventSource<InputEvent>("Input");
        public static readonly EventSource<EventPayload> Reset = new EventSource<EventPayload>("Input.Reset");
        public static readonly EventSource<CharInputEvent> CharInput = new EventSource<CharInputEvent>("Input.Char");

        public static string GameBindingsFile { get; private set; }

        public static void Start(string bindingsFile)
        {
            if (_running) return;
            _running = true;
            GameBindingsFile = bindingsFile;
            LoadGameBindings();
            InputSystem.onEvent += OnEvent;
            InputSystem.onAfterUpdate += EndInputUpdate;
            Application.focusChanged += OnFocusChanged;
        }

        public static void Shutdown()
        {
            if (!_running) return;
            _running = false;
            InputSystem.onEvent -= OnEvent;
            InputSystem.onAfterUpdate -= EndInputUpdate;
            Application.focusChanged -= OnFocusChanged;
            SetImeTarget(null);
            ResetState();
        }

        public static bool IsPressed(Key key) => _held.ContainsKey(key);

        // Debug bridge only: follows the same held-state, repeat and event path as physical keys.
        internal static void InjectTransition(Key key, bool down)
        {
            if (down)
            {
                _held[key] = Time.realtimeSinceStartupAsDouble + RepeatDelay;
                Deliver(key, InputPhase.Press, false);
            }
            else
            {
                _held.Remove(key);
                Deliver(key, InputPhase.Release, false);
            }
        }

        /// <summary>Forget held keys and pending text, e.g. after the window loses focus.</summary>
        public static void ResetState()
        {
            _held.Clear();
            _imeKeys.Clear();
            _highSurrogate = '\0';
            ClearComposition();
            Reset.Throw(new EventPayload());
        }

        internal static void SetImeTarget(Func<string, bool> target)
        {
            if (!_running) target = null;
            if (_imeTarget == target) return;
            ClearComposition();
            SetImeKeyboard(null);
            _imeTarget = target;
            if (target != null) EnableImeForFocusedWindow();
        }

        private static void EnableImeForFocusedWindow()
        {
            if (Application.isFocused) SetImeKeyboard(Keyboard.current);
        }

        private static void ClearComposition()
        {
            if (_imeComposing) _imeTarget?.Invoke("");
            _imeComposing = _imeEnded = false;
            _imeCommit.Clear();
        }

        private static void SetImeKeyboard(Keyboard keyboard)
        {
            if (_imeKeyboard == keyboard) return;
            if (_imeKeyboard != null)
            {
                _imeKeyboard.SetIMEEnabled(false);
                SetLegacyIme(false);
            }
            _imeKeyboard = keyboard;
            if (_imeKeyboard != null)
            {
                _imeKeyboard.SetIMEEnabled(true);
                SetLegacyIme(true);
            }
        }

        private static void SetLegacyIme(bool enabled)
        {
            // Inkbound also uses Unity's legacy input path. On Windows its Auto mode
            // leaves a mod-owned field without native composition, even with Keyboard enabled.
            if (enabled)
            {
                _previousImeMode = UnityEngine.Input.imeCompositionMode;
                UnityEngine.Input.imeCompositionMode = IMECompositionMode.On;
            }
            else if (UnityEngine.Input.imeCompositionMode == IMECompositionMode.On)
                UnityEngine.Input.imeCompositionMode = _previousImeMode;
        }

        private static void EndInputUpdate()
        {
            _imeEnded = false;
            if (_imeCommit.Length == 0) return;
            string text = _imeCommit.ToString();
            _imeCommit.Clear();
            DispatchText(text);
        }

        // Game actions: bindings that trigger game functions from Game view, remappable in GameBindingsFile.

        public static void RegisterGameAction(InputBinding definition)
        {
            definition.Validate();
            var perform = definition.Action;
            string actionId = definition.Id;
            definition.Action = e =>
            {
                perform(e);
                if (e.Phase == InputPhase.Press && !e.IsRepeat)
                {
                    try { GameActionPerformed?.Invoke(actionId); }
                    catch (Exception error) { Plugin.Log.LogError($"[action-observer] {error}"); }
                }
            };
            UnregisterGameAction(definition.Id);
            var action = new GameAction { Id = definition.Id, Default = definition };
            if (definition.AlternateKey != Key.None)
                action.Default2 = definition.WithChord(definition.AlternateKey, definition.Shift, definition.Ctrl, definition.Alt, definition.Gui);
            action.Binding = ResolveGameAction(action);
            action.Binding2 = ResolveGameAction(action, 1);
            _gameActions.Add(action);
        }

        public static void UnregisterGameAction(string id) => _gameActions.RemoveAll(a => a.Id == id);
        internal static event Action<string> GameActionPerformed;

        public static IEnumerable<InputBinding> GetGameBindings()
        {
            foreach (var action in _gameActions)
            {
                if (action.Binding != null) yield return action.Binding;
                if (action.Binding2 != null) yield return action.Binding2;
            }
        }

        internal static IEnumerable<InputBinding> GetActionDefinitions() => _gameActions.Select(a => a.Default);
        internal static InputBinding GetActionBinding(string id, int slot = 0)
        {
            var action = _gameActions.Find(a => a.Id == id);
            return slot == 0 ? action?.Binding : action?.Binding2;
        }

        // Keep unknown actions and other JSON properties when editing one chord.
        internal static void SaveBinding(string id, InputBinding chord, bool reset = false, int slot = 0)
        {
            if (slot != 0 && slot != 1) throw new ArgumentOutOfRangeException(nameof(slot));
            var root = ReadBindingDocument(out var actions);
            actions.TryGetValue(id, out var previous);
            var slots = previous as Dictionary<string, object>;
            if (slots == null || (!slots.ContainsKey("Binding1") && !slots.ContainsKey("Binding2")))
            {
                slots = new Dictionary<string, object>();
                if (previous != null) slots["Binding1"] = previous;
            }
            // Fold the old independent scanner Slash action into slot 2 without losing remaps.
            if (id == "ScannerMoveToTarget" && actions.TryGetValue("ScannerJumpToTarget", out var oldAlternate))
            {
                if (!slots.ContainsKey("Binding2")) slots["Binding2"] = oldAlternate;
                actions.Remove("ScannerJumpToTarget");
            }
            string key = slot == 0 ? "Binding1" : "Binding2";
            if (reset) slots.Remove(key);
            else if (chord == null) slots[key] = false;
            else slots[key] = new Dictionary<string, object> { ["Key"] = chord.Key.ToString(),
                ["Shift"] = chord.Shift, ["Ctrl"] = chord.Ctrl, ["Alt"] = chord.Alt, ["Gui"] = chord.Gui };
            if (slots.Count == 0) actions.Remove(id);
            else actions[id] = slots;
            WriteBindings(root);
        }

        internal static void ResetBindings()
        {
            var root = ReadBindingDocument(out var actions);
            foreach (var action in _gameActions) actions.Remove(action.Id);
            actions.Remove("ScannerJumpToTarget");
            WriteBindings(root);
        }

        private static Dictionary<string, object> ReadBindingDocument(out Dictionary<string, object> actions)
        {
            var root = File.Exists(GameBindingsFile) ? Json.Parse(File.ReadAllText(GameBindingsFile)) as Dictionary<string, object>
                : new Dictionary<string, object>();
            if (root == null) throw new InvalidDataException("Invalid input bindings document; refusing to overwrite it.");
            if (!root.TryGetValue("GameActions", out var raw)) root["GameActions"] = raw = new Dictionary<string, object>();
            actions = raw as Dictionary<string, object>;
            if (actions == null) throw new InvalidDataException("Invalid GameActions document.");
            return root;
        }

        private static void WriteBindings(Dictionary<string, object> root)
        {
            var text = new System.Text.StringBuilder();
            Diagnostics.DevJson.Write(text, root);
            Directory.CreateDirectory(Path.GetDirectoryName(GameBindingsFile));
            string temporary = GameBindingsFile + ".tmp";
            File.WriteAllText(temporary, text.ToString());
            if (File.Exists(GameBindingsFile)) File.Replace(temporary, GameBindingsFile, GameBindingsFile + ".bak");
            else File.Move(temporary, GameBindingsFile);
            LoadGameBindings();
        }

        private static InputBinding ResolveGameAction(GameAction action, int slot = 0)
        {
            var overrides = slot == 0 ? _overrides : _secondaryOverrides;
            if (!overrides.TryGetValue(action.Id, out var chord)) return slot == 0 ? action.Default : action.Default2;
            if (chord == null) return null;
            var c = chord.Value;
            return action.Default.WithChord(c.Key, c.Shift, c.Ctrl, c.Alt, c.Gui);
        }

        /// <summary>
        /// Reads <c>{"GameActions": {"Id": {"Key": "F1", "Shift": true}, "Other": false}}</c>. User data:
        /// malformed files and entries are reported and fall back to the defaults.
        /// </summary>
        public static void LoadGameBindings()
        {
            _overrides.Clear();
            _secondaryOverrides.Clear();
            if (GameBindingsFile != null && File.Exists(GameBindingsFile))
            {
                Dictionary<string, object> actions = null;
                try
                {
                    if (Json.Parse(File.ReadAllText(GameBindingsFile)) is Dictionary<string, object> root &&
                        root.TryGetValue("GameActions", out var value))
                        actions = value as Dictionary<string, object>;
                }
                catch (Exception e) { Plugin.Log.LogDebug(e.Message); }

                if (actions == null)
                    Plugin.Log.LogError(Loc.T("input.invalid_binding_file", new { file = GameBindingsFile }));
                else
                    foreach (var property in actions)
                    {
                        if (property.Value is Dictionary<string, object> slots && (slots.ContainsKey("Binding1") || slots.ContainsKey("Binding2")))
                        {
                            foreach (var pair in new[] { ("Binding1", _overrides), ("Binding2", _secondaryOverrides) })
                                if (slots.TryGetValue(pair.Item1, out var value))
                                {
                                    if (TryParseOverride(value, out var parsed)) pair.Item2[property.Key] = parsed;
                                    else Plugin.Log.LogError(Loc.T("input.invalid_game_binding", new { action = property.Key, file = GameBindingsFile }));
                                }
                        }
                        else if (TryParseOverride(property.Value, out var chord)) _overrides[property.Key] = chord;
                        else Plugin.Log.LogError(Loc.T("input.invalid_game_binding", new { action = property.Key, file = GameBindingsFile }));
                    }
            }
            if (!_secondaryOverrides.ContainsKey("ScannerMoveToTarget") && _overrides.TryGetValue("ScannerJumpToTarget", out var alternate))
                _secondaryOverrides["ScannerMoveToTarget"] = alternate;
            foreach (var action in _gameActions)
            {
                action.Binding = ResolveGameAction(action);
                action.Binding2 = ResolveGameAction(action, 1);
            }
        }

        private static bool TryParseOverride(object value, out Chord? chord)
        {
            chord = null;
            if (value is bool enabled && !enabled) return true;
            if (!(value is Dictionary<string, object> obj) || !obj.TryGetValue("Key", out var keyName)) return false;
            if (!(keyName is string name) || !Enum.TryParse(name, true, out Key key) || key == Key.None) return false;
            var flags = new bool[4];
            var names = new[] { "Shift", "Ctrl", "Alt", "Gui" };
            for (int i = 0; i < names.Length; i++)
            {
                if (!obj.TryGetValue(names[i], out var token)) continue;
                if (!(token is bool flag)) return false;
                flags[i] = flag;
            }
            chord = new Chord { Key = key, Shift = flags[0], Ctrl = flags[1], Alt = flags[2], Gui = flags[3] };
            return true;
        }

        // Event interception.

        private static unsafe void OnEvent(InputEventPtr eventPtr, InputDevice device)
        {
            if (!(device is Keyboard keyboard)) return;
            if (eventPtr.IsA<TextEvent>())
            {
                // Consume text here as well: Keyboard.onTextInput would also notify native input fields.
                eventPtr.handled = true;
                int character = TextEvent.From(eventPtr)->character;
                if (character >= 0x10000 && character <= 0x10FFFF)
                {
                    character -= 0x10000;
                    OnTextInput((char)(0xD800 + (character >> 10)));
                    OnTextInput((char)(0xDC00 + (character & 0x3FF)));
                }
                else if (character >= 0 && character <= 0xFFFF) OnTextInput((char)character);
                return;
            }
            if (eventPtr.IsA<IMECompositionEvent>())
            {
                eventPtr.handled = true;
                if (keyboard == _imeKeyboard)
                {
                    try
                    {
                        string text = ((IMECompositionEvent*)eventPtr.data)->compositionString.ToString();
                        _imeEnded |= _imeComposing && text.Length == 0;
                        _imeComposing = text.Length > 0;
                        if (_imeTarget?.Invoke(text) != true) _imeComposing = false;
                    }
                    catch (Exception ex)
                    {
                        Plugin.Log.LogError(Loc.T("input.handler_error", new { handler = "IME", error = ex.ToString() }));
                    }
                }
                return;
            }
            if (!eventPtr.IsA<StateEvent>() && !eventPtr.IsA<DeltaStateEvent>()) return;

            // Mark handled before dispatch so errors or unbound keys cannot leak input to the game.
            // Device lifecycle events still reach the Input System.
            eventPtr.handled = true;

            foreach (KeyControl control in keyboard.allKeys)
            {
                if (control == null || !control.ReadValueFromEvent(eventPtr, out float value)) continue;
                var key = control.keyCode;
                bool down = value >= control.pressPointOrDefault;
                bool wasDown = _held.ContainsKey(key);

                if (down && !wasDown)
                {
                    _held[key] = Time.realtimeSinceStartupAsDouble + RepeatDelay;
                    Deliver(key, InputPhase.Press, false);
                }
                else if (!down && wasDown)
                {
                    _held.Remove(key);
                    Deliver(key, InputPhase.Release, false);
                }
            }
        }

        // Text input.

        private static void OnTextInput(char c)
        {
            if (char.IsHighSurrogate(c))
            {
                _highSurrogate = c;
                return;
            }
            string text;
            if (char.IsLowSurrogate(c))
            {
                if (_highSurrogate == '\0') return;
                text = new string(new[] { _highSurrogate, c });
            }
            else
            {
                // Control characters (Backspace, Enter, Escape, Tab) are handled as keys.
                if (char.IsControl(c)) return;
                text = c.ToString();
            }
            _highSurrogate = '\0';
            // Unity emits one TextEvent per character in a commit. Deliver them together
            // so selection replacement and typeahead each operate on the final text once.
            if (_imeComposing || _imeEnded) _imeCommit.Append(text);
            else DispatchText(text);
        }

        private static void DispatchText(string text)
        {
            try
            {
                CharInput.Throw(new CharInputEvent { Text = text });
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError(Loc.T("input.handler_error", new { handler = "CharInput", error = ex.ToString() }));
            }
        }

        /// <summary>Delivers key repeats. Called once per frame.</summary>
        public static void Tick()
        {
            if (_held.Count == 0) return;
            foreach (var key in new List<Key>(_held.Keys))
            {
                if (!_held.TryGetValue(key, out var next) || Time.realtimeSinceStartupAsDouble < next) continue;
                Deliver(key, InputPhase.Press, true);
            }
        }

        private static void OnFocusChanged(bool focused)
        {
            Speech.ScreenReader.SetGameFocused(focused);
            if (!focused)
            {
                SetImeKeyboard(null);
                ResetState();
            }
            else if (_imeTarget != null) SetImeKeyboard(Keyboard.current);
        }

        private static bool ImeOwnsKey(Key key, InputPhase phase)
        {
            // Keep release and repeats with the owner of the initial press.
            if (phase == InputPhase.Release) return _imeKeys.Remove(key);
            if (_imeComposing || _imeEnded) _imeKeys.Add(key);
            return _imeKeys.Contains(key);
        }

        private static InputEvent Deliver(Key key, InputPhase phase, bool isRepeat)
        {
            var e = new InputEvent
            {
                Key = key,
                Phase = phase,
                IsRepeat = isRepeat,
                Shift = IsPressed(Key.LeftShift) || IsPressed(Key.RightShift),
                Ctrl = IsPressed(Key.LeftCtrl) || IsPressed(Key.RightCtrl),
                Alt = IsPressed(Key.LeftAlt) || IsPressed(Key.RightAlt),
                Gui = IsPressed(Key.LeftMeta) || IsPressed(Key.RightMeta),
            };
            try
            {
                if (ImeOwnsKey(key, phase))
                {
                    e.Prevent();
                    return e;
                }
                Input.Throw(e);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError(Loc.T("input.handler_error", new { handler = key.ToString(), error = ex.ToString() }));
            }
            finally
            {
                // A synchronous handler may take longer than the repeat delay. Start
                // the next delay after it returns so a queued release can be processed first.
                if (phase == InputPhase.Press && _held.ContainsKey(key))
                    _held[key] = Time.realtimeSinceStartupAsDouble + (isRepeat ? RepeatInterval : RepeatDelay);
            }
            return e;
        }
    }
}
