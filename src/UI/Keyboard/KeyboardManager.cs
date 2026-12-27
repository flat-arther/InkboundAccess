#nullable disable warnings
using System;
using System.Linq;
using System.Collections.Generic;
namespace NodeUI
{
    internal sealed partial class KeyboardScope
    {
        private IDisposable _inputSubscription, _resetSubscription;
        public void StartAdapter()
        {
            _inputSubscription = KeyboardHost.SubscribeInput(Dispatch);
            _resetSubscription = KeyboardHost.SubscribeReset(CancelEnterKeyOwnership);
        }
        private void StopAdapter()
        {
            _inputSubscription?.Dispose();
            _resetSubscription?.Dispose();
            _inputSubscription = _resetSubscription = null;
            _gestures.Clear();
        }
        private readonly List<InputBinding> _gestures = new List<InputBinding>();
        private bool _enterKeyIsDown;
        private Widget _enterKeyDownOwner;
        /// <summary>Global bindings, matched before the focus path and never trapped.</summary>
        public InputBinding BindGesture(InputBinding binding)
        {
            binding.Validate();
            UnbindGesture(binding.Id);
            _gestures.Add(binding);
            return binding;
        }

        public void UnbindGesture(string id) => _gestures.RemoveAll(b => b.Id == id);

        internal IReadOnlyList<InputBinding> Gestures => _gestures;

        internal bool IsGestureChord(KeyboardInput input) => _gestures.Any(b => b.MatchesChord(input));

        internal static string ChordText(InputBinding binding)
        {
            if (binding == null) return Host.T("modsettings.unbound");
            return Host.T("modsettings.chord", ("ctrl", binding.Ctrl ? Host.T("modsettings.ctrl") : ""), ("alt", binding.Alt ? Host.T("modsettings.alt") : ""), ("shift", binding.Shift ? Host.T("modsettings.shift") : ""), ("gui", binding.Gui ? Host.T("modsettings.gui") : ""), ("key", KeyboardScope.KeyName(binding.Key)));
        }

        public static string KeyName(Key key)
        {
            var locKey = "key." + key;
            if (Host.Default.Has(locKey)) return Host.T(locKey);
            // Keys without a localized name follow the user's keyboard layout.
            return KeyboardHost.KeyName(key) ?? key.ToString();
        }

        // Input dispatch: Enter guard, gestures, focus path from leaf to root, then manager bindings.

        public void CancelEnterKeyOwnership()
        {
            _enterKeyIsDown = false;
            _enterKeyDownOwner = null;
        }

        private void CancelEnterKeyOwnershipOutsidePath(IReadOnlyList<Widget> path)
        {
            if (_enterKeyIsDown && !path.Contains(_enterKeyDownOwner)) CancelEnterKeyOwnership();
        }

        private bool PathOwnsEnter(KeyboardInput e)
        {
            for (int i = Manager.CurrentPath.Count - 1; i >= 0; i--)
            {
                var widget = Manager.CurrentPath[i];
                if (widget.IsHidden()) continue;
                if (widget.GetBindings().Any(b => b.Key == e.Key && b.MatchesChord(e))) return true;
            }
            return false;
        }

        /// <summary>
        /// Retain ownership protection for any explicitly release-bound Enter action. Default actions
        /// execute on press, and single-action bindings consume repeats after focus changes.
        /// </summary>
        private bool GuardEnter(KeyboardInput e)
        {
            if (e.Key != Key.Enter && e.Key != Key.NumpadEnter) return false;
            bool ownsEnter = PathOwnsEnter(e);
            if (e.Phase == InputPhase.Press)
            {
                if (ownsEnter && !_enterKeyIsDown)
                {
                    _enterKeyIsDown = true;
                    _enterKeyDownOwner = Manager.FocusedWidget;
                }
            }
            else if (_enterKeyIsDown)
            {
                bool ownsRelease = _enterKeyDownOwner == Manager.FocusedWidget;
                CancelEnterKeyOwnership();
                if (!ownsRelease)
                {
                    e.Prevent();
                    return true;
                }
            }
            else if (ownsEnter)
            {
                e.Prevent();
                return true;
            }
            return false;
        }

        private bool HandleGestures(KeyboardInput e)
        {
            foreach (var binding in _gestures.ToArray())
            {
                if (binding.Matches(e) && e.IsRepeat && !binding.AllowRepeat) { e.Prevent(); return true; }
                if (e.Phase == InputPhase.Press && binding.Phase == InputPhase.Release
                    && binding.MatchesChord(e) && (binding.When == null || binding.When(e))) e.SilenceBeforeAction();
                if (!binding.Matches(e) || (binding.When != null && !binding.When(e))) continue;
                e.SilenceBeforeAction();
                InvokeBinding(binding, e);
                if (e.Prevented) return true;
            }
            return false;
        }

        public bool ProcessKey(Key key, InputPhase phase = InputPhase.Press, bool shift = false,
            bool ctrl = false, bool alt = false, bool gui = false, bool repeat = false)
        {
            var input = new KeyboardInput { Key = key, Phase = phase, Shift = shift, Ctrl = ctrl, Alt = alt, Gui = gui, IsRepeat = repeat };
            Dispatch(input);
            return input.Prevented;
        }

        public void Dispatch(KeyboardInput e)
        {
            Manager.Refresh();
            e.Target = Manager.FocusedWidget;
            if (e.Key == Key.NumpadEnter) e.Key = Key.Enter;
            if (Manager.FocusedWidget is IKeyCapture capture)
            {
                e.Target = Manager.FocusedWidget;
                capture.CaptureInput(e);
                e.Prevent();
                return;
            }
            if (GuardEnter(e) || HandleGestures(e)) return;
            if (Manager.HasSearchQuery && !e.Ctrl && !e.Shift && !e.Alt && !e.Gui
                && (e.Key == Key.Escape || (e.Key == Key.Backspace && !(Manager.FocusedWidget is Widgets.EditBox editor && editor.IsEditing))))
            {
                HandleInput(e);
                if (e.Prevented) return;
            }
            var widget = Manager.FocusedWidget;
            e.Target = widget;
            while (widget != null)
            {
                var parent = widget.Parent;
                widget.HandleInput(e);
                if (widget.TrapInput) e.Prevent();
                if (e.Prevented) return;
                widget = parent;
            }
            HandleInput(e);
            if (Manager.TrapInput) e.Prevent();
        }

    }
}
