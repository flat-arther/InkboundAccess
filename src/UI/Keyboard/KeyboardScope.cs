#nullable disable warnings
using System;
using System.Linq;
using System.Collections.Generic;
namespace NodeUI
{
    /// <summary>A focused chord-capture control receives keys before global gestures.</summary>
    public interface IKeyCapture : ITextInputBlocker
    {
        void CaptureInput(InputEvent input);
    }

    public abstract partial class InputScope
    {
        private readonly List<InputBinding> _bindings = new List<InputBinding>();
        private sealed class GameActionBinding
        {
            internal string Id, Description;
            internal Action<InputEvent> Action;
            internal Func<InputEvent, bool> When;
            internal Func<bool> Available;
        }
        private readonly List<GameActionBinding> _gameActions = new List<GameActionBinding>();
        public InputBinding Bind(InputBinding binding)
        {
            CheckAlive();
            binding.Validate();
            Unbind(binding.Id);
            _bindings.Add(binding);
            return binding;
        }

        public void Unbind(string id) => _bindings.RemoveAll(b => b.Id == id);

        public InputBinding GetBinding(string id) => _bindings.Find(b => b.Id == id);

        /// <summary>Name what activating this control does, for input binding help.</summary>
        public void DescribeActivation(string description, Func<bool> available = null)
        {
            foreach (var binding in _bindings.Where(b => b.Id == "Activate" || b.Id.StartsWith("Activate:", StringComparison.Ordinal)))
            {
                binding.Description = description;
                // The control still consumes the key while the action is unavailable.
                if (available != null) { binding.Available = available; binding.PassThrough = false; }
            }
        }

        /// <summary>Keys an <see cref="OnInput"/> handler consumes before any binding, so help can leave them out.</summary>
        internal virtual bool ClaimsInput(InputEvent e) => false;

        /// <summary>Resolve both player chords live, so rebinding also updates already-mounted screens.</summary>
        public void BindGameAction(string id, Action<InputEvent> action = null, string description = null, Func<InputEvent, bool> when = null,
            Func<bool> available = null)
        {
            CheckAlive();
            _gameActions.RemoveAll(b => b.Id == id);
            _gameActions.Add(new GameActionBinding { Id = id, Action = action, Description = description, When = when, Available = available });
        }

        public void UnbindGameAction(string id) => _gameActions.RemoveAll(binding => binding.Id == id);

        public virtual IReadOnlyList<InputBinding> GetBindings()
        {
            var result = new List<InputBinding>(_bindings);
            foreach (var source in _gameActions)
            {
                if (source.Available != null && !source.Available()) continue;
                int slot = 0;
                foreach (var binding in Host.GetGameBindings().Where(b => b.Id == source.Id))
                {
                    var copy = binding.WithChord(binding.Key, binding.Shift, binding.Ctrl, binding.Alt, binding.Gui);
                    copy.Id = source.Id + ":chord:" + slot++;
                    if (source.Action != null)
                    {
                        copy.Action = source.Action; copy.When = source.When;
                        copy.HelpText = null; copy.Available = null; copy.PassThrough = false;
                    }
                    if (source.Description != null) copy.Description = source.Description;
                    result.Add(copy);
                }
            }
            return result;
        }

        partial void ClearPhysicalBindings() { _bindings.Clear(); _gameActions.Clear(); }

        protected void InvokeBinding(InputBinding binding, InputEvent e)
        {
            e.ActionId = binding.Source?.Id ?? binding.Id;
            e.ActionPhase = e.Phase == InputPhase.Release ? ActionPhase.Released :
                e.IsRepeat ? ActionPhase.Repeated : ActionPhase.Started;
            var target = this as Widget ?? (this as UIManager)?.FocusedWidget;
            if (target != null && !target.Route("Command", true, binding, ActionOrigin.Input))
            {
                e.Prevent();
                return;
            }
            binding.Action(e);
            target?.Route("Command", false, binding, ActionOrigin.Input);
        }

        public virtual void HandleInput(InputEvent e)
        {
            e.CurrentTarget = this as Widget;
            _input?.Throw(e);
            if (e.Prevented) return;
            foreach (var binding in GetBindings())
            {
                // Consume the held chord even if the first press changed focus or availability.
                if (binding.Matches(e) && e.IsRepeat && !binding.AllowRepeat) { e.Prevent(); return; }
                // Explicit release-bound actions still silence on the initial down transition.
                if (e.Phase == InputPhase.Press && binding.Phase == InputPhase.Release
                    && binding.MatchesChord(e) && (binding.When == null || binding.When(e))
                    && (IsEnabled() || binding.AllowDisabled)) e.SilenceBeforeAction();
                if (!binding.Matches(e) || (binding.When != null && !binding.When(e))) continue;
                if (IsEnabled() || binding.AllowDisabled)
                {
                    e.SilenceBeforeAction();
                    InvokeBinding(binding, e);
                }
                else e.Prevent();
                if (e.Prevented) return;
            }
        }

    }
}
