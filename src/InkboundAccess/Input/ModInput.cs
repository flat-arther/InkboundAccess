using System;
using System.Collections.Generic;
using System.IO;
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
        }

        private struct Chord
        {
            public Key Key;
            public bool Shift, Ctrl, Alt, Gui;
        }

        // Key -> time of the next repeat.
        private static readonly Dictionary<Key, double> _held = new Dictionary<Key, double>();
        private static readonly List<GameAction> _gameActions = new List<GameAction>();
        // Id -> chord, or null for an action the user unbound.
        private static readonly Dictionary<string, Chord?> _overrides = new Dictionary<string, Chord?>();
        private static char _highSurrogate;
        private static bool _running;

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
            Application.focusChanged += OnFocusChanged;
        }

        public static void Shutdown()
        {
            if (!_running) return;
            _running = false;
            InputSystem.onEvent -= OnEvent;
            Application.focusChanged -= OnFocusChanged;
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
            _highSurrogate = '\0';
            Reset.Throw(new EventPayload());
        }

        // Game actions: bindings that trigger game functions from Game view, remappable in GameBindingsFile.

        public static void RegisterGameAction(InputBinding definition)
        {
            definition.Validate();
            UnregisterGameAction(definition.Id);
            var action = new GameAction { Id = definition.Id, Default = definition };
            action.Binding = ResolveGameAction(action);
            _gameActions.Add(action);
        }

        public static void UnregisterGameAction(string id) => _gameActions.RemoveAll(a => a.Id == id);

        public static IEnumerable<InputBinding> GetGameBindings()
        {
            foreach (var action in _gameActions)
                if (action.Binding != null) yield return action.Binding;
        }

        private static InputBinding ResolveGameAction(GameAction action)
        {
            if (!_overrides.TryGetValue(action.Id, out var chord)) return action.Default;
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
                        if (TryParseOverride(property.Value, out var chord)) _overrides[property.Key] = chord;
                        else Plugin.Log.LogError(Loc.T("input.invalid_game_binding", new { action = property.Key, file = GameBindingsFile }));
                    }
            }
            foreach (var action in _gameActions) action.Binding = ResolveGameAction(action);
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
            double now = Time.realtimeSinceStartupAsDouble;
            foreach (var key in new List<Key>(_held.Keys))
            {
                if (!_held.TryGetValue(key, out var next) || now < next) continue;
                _held[key] = now + RepeatInterval;
                Deliver(key, InputPhase.Press, true);
            }
        }

        private static void OnFocusChanged(bool focused)
        {
            if (!focused) ResetState();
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
                Input.Throw(e);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError(Loc.T("input.handler_error", new { handler = key.ToString(), error = ex.ToString() }));
            }
            return e;
        }
    }
}
