#nullable disable warnings
using System;
using System.Collections.Generic;
using System.Linq;

namespace NodeUI
{
    /// <summary>A focused chord-capture control receives keys before global gestures.</summary>
    public interface IKeyCapture
    {
        void CaptureInput(InputEvent input);
    }

    /// <summary>
    /// Behaviour shared by widgets and the manager: key bindings, input handling, lazily created events, and
    /// scoped cleanups released on destruction (or on unmount, for mount-owned resources).
    /// </summary>
    public abstract class InputScope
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
        private List<Action> _cleanups = new List<Action>();
        private List<Action> _mountCleanups = new List<Action>();
        private List<IEventSource> _sources;
        private EventSource<InputEvent> _input;

        public bool Destroyed { get; protected set; }
        public bool Destroying { get; protected set; }

        /// <summary>Stops input dispatch at this scope: keys the focus path doesn't handle never reach ancestors.</summary>
        public bool TrapInput { get; set; }

        /// <summary>Thrown before bindings are matched; preventing it skips this scope's bindings.</summary>
        public EventSource<InputEvent> OnInput => Source(ref _input, "Input");

        public abstract bool IsEnabled();
        public abstract bool IsMounted { get; }

        /// <summary>Name used in logs.</summary>
        public abstract string DebugName { get; }

        protected EventSource<T> Source<T>(ref EventSource<T> field, string name) where T : EventPayload
        {
            if (field == null)
            {
                field = new EventSource<T>(name);
                (_sources ?? (_sources = new List<IEventSource>())).Add(field);
            }
            return field;
        }

        /// <summary>Throws the payload on a lazily created source. A null source has no subscribers.</summary>
        protected T Emit<T>(EventSource<T> source, T payload) where T : WidgetEvent
        {
            payload.Widget = this as Widget;
            if (source != null && this is Widget widget)
            {
                bool? before = payload is ActionEvent a ? a.When == EventWhen.Before :
                    payload is ValueChangeEvent v ? v.When == EventWhen.Before : (bool?)null;
                if (before.HasValue && !widget.Route(source.Name, before.Value,
                    widget is Widgets.EditBox { Sensitive: true } && payload is ValueChangeEvent ? null : payload,
                    payload is ActionEvent input && input.Input != null ? ActionOrigin.Input : ActionOrigin.Programmatic)
                    && before.Value) { payload.Prevent(); return payload; }
            }
            if (source == null || (Destroyed && !AllowAfterDestroy(source))) return payload;
            return source.Throw(payload);
        }

        protected virtual bool AllowAfterDestroy(IEventSource source) => false;

        protected void ClearEvents()
        {
            if (_sources == null) return;
            foreach (var source in _sources) source.Clear();
        }

        protected void CheckAlive()
        {
            if (Destroyed || Destroying) throw new InvalidOperationException($"{DebugName} is destroyed");
        }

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

        protected void ClearBindings() { _bindings.Clear(); _gameActions.Clear(); }

        protected void InvokeBinding(InputBinding binding, InputEvent e)
        {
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

        /// <summary>
        /// Registers a cleanup run on destruction, or on unmount when <paramref name="mounted"/> is set. The
        /// returned action releases it early.
        /// </summary>
        public Action Own(Action cleanup, bool mounted = false)
        {
            if (cleanup == null) throw new ArgumentNullException(nameof(cleanup));
            CheckAlive();
            if (mounted && !IsMounted) throw new InvalidOperationException("Mount-owned resources require a mounted owner");
            var list = mounted ? _mountCleanups : _cleanups;
            bool active = true;
            void Release()
            {
                if (!active) return;
                active = false;
                try { cleanup(); }
                catch (Exception e) { Host.LogError(Host.T("input.handler_error", ("handler", DebugName), ("error", e.ToString()))); }
            }
            list.Add(Release);
            return Release;
        }

        /// <summary>Subscribes for as long as this scope lives (or stays mounted).</summary>
        public Action Listen<T>(EventSource<T> source, Action<T> handler, bool once = false, int priority = 0, bool mounted = false)
            where T : EventPayload
        {
            CheckAlive();
            if (mounted && !IsMounted) throw new InvalidOperationException("Mount-owned resources require a mounted owner");
            bool active = true;
            IDisposable subscription = null;
            subscription = source.Subscribe(e =>
            {
                if (!active || Destroyed) return;
                if (once)
                {
                    active = false;
                    subscription.Dispose();
                }
                handler(e);
            }, priority);
            return Own(() =>
            {
                active = false;
                subscription.Dispose();
            }, mounted);
        }

        internal void ReleaseResources(bool mounted)
        {
            var list = mounted ? _mountCleanups : _cleanups;
            if (mounted) _mountCleanups = new List<Action>();
            else _cleanups = new List<Action>();
            for (int i = list.Count - 1; i >= 0; i--) list[i]();
        }
    }
}
