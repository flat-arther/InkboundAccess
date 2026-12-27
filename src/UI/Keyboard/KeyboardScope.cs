#nullable disable warnings
using System;
using System.Linq;
using System.Collections.Generic;
namespace NodeUI
{
    /// <summary>A focused chord-capture control receives keys before global gestures.</summary>
    public interface IKeyCapture : ITextInputBlocker
    {
        void CaptureInput(KeyboardInput input);
    }

    internal sealed partial class KeyboardScope
    {
        private readonly InputScope owner;
        private UIManager Manager => (UIManager)owner;
        public KeyboardScope(InputScope scope)
        {
            owner = scope;
            foreach (var action in scope.Actions) ActionRegistered(action);
            scope.ActionRegistered += ActionRegistered;
            scope.ActionRemoved += ActionRemoved;
            scope.BindingsCleared += ClearPhysicalBindings;
            if (scope is UIManager manager)
            {
                manager.Stopping += StopAdapter;
                manager.InputReset += CancelEnterKeyOwnership;
                manager.FocusPathChanged += CancelEnterKeyOwnershipOutsidePath;
            }
        }

        private void CheckAlive()
        {
            if (owner.Destroyed || owner.Destroying) throw new ObjectDisposedException(owner.DebugName);
        }

        private readonly List<InputBinding> _bindings = new List<InputBinding>();
        private sealed class GameActionBinding
        {
            internal string Id, Description;
            internal Action<KeyboardInput> Action;
            internal Func<KeyboardInput, bool> When;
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


        /// <summary>Resolve both player chords live, so rebinding also updates already-mounted screens.</summary>
        public void BindGameAction(string id, Action<KeyboardInput> action = null, string description = null, Func<KeyboardInput, bool> when = null,
            Func<bool> available = null)
        {
            CheckAlive();
            _gameActions.RemoveAll(b => b.Id == id);
            _gameActions.Add(new GameActionBinding { Id = id, Action = action, Description = description, When = when, Available = available });
        }

        public void UnbindGameAction(string id) => _gameActions.RemoveAll(binding => binding.Id == id);

        public IReadOnlyList<InputBinding> GetBindings()
        {
            var result = new List<InputBinding>(_bindings);
            foreach (var source in _gameActions)
            {
                if (source.Available != null && !source.Available()) continue;
                int slot = 0;
                foreach (var binding in KeyboardHost.GetGameBindings().Where(b => b.Id == source.Id))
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
            if (owner is Widgets.GameView) result.AddRange(KeyboardHost.GetGameBindings());
            return result;
        }

        private void ClearPhysicalBindings() { _bindings.Clear(); _gameActions.Clear(); }

        private void InvokeBinding(InputBinding binding, KeyboardInput e)
        {
            var phase = e.Phase == InputPhase.Release ? ActionPhase.Released :
                e.IsRepeat ? ActionPhase.Repeated : ActionPhase.Started;
            var action = binding.Source ?? new UIAction
            {
                Id = binding.Id, AllowDisabled = binding.AllowDisabled, Phase = phase,
                Action = input => binding.Action((KeyboardInput)input)
            };
            owner.ExecuteAction(action, e, phase);
        }

        public void HandleInput(KeyboardInput e)
        {
            owner.PreviewInput(e);
            if (ClaimsInput(e)) e.Prevent();
            if (e.Prevented) return;
            foreach (var binding in GetBindings())
            {
                // Consume the held chord even if the first press changed focus or availability.
                if (binding.Matches(e) && e.IsRepeat && !binding.AllowRepeat) { e.Prevent(); return; }
                // Explicit release-bound actions still silence on the initial down transition.
                if (e.Phase == InputPhase.Press && binding.Phase == InputPhase.Release
                    && binding.MatchesChord(e) && (binding.When == null || binding.When(e))
                    && (owner.IsEnabled() || binding.AllowDisabled)) e.SilenceBeforeAction();
                if (!binding.Matches(e) || (binding.When != null && !binding.When(e))) continue;
                if (owner.IsEnabled() || binding.AllowDisabled)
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
