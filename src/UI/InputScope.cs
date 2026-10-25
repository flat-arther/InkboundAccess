using System;
using System.Collections.Generic;
using InkboundAccess.Events;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using InkboundAccess.Speech;

namespace InkboundAccess.UI
{
    /// <summary>
    /// Behaviour shared by widgets and the manager: key bindings, input handling, lazily created events, and
    /// scoped cleanups released on destruction (or on unmount, for mount-owned resources).
    /// </summary>
    public abstract class InputScope
    {
        private readonly List<InputBinding> _bindings = new List<InputBinding>();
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

        public virtual IReadOnlyList<InputBinding> GetBindings() => _bindings.ToArray();

        protected void ClearBindings() => _bindings.Clear();

        public virtual void HandleInput(InputEvent e)
        {
            e.CurrentTarget = this as Widget;
            _input?.Throw(e);
            if (e.Prevented) return;
            foreach (var binding in GetBindings())
            {
                if (!binding.Matches(e) || (binding.When != null && !binding.When(e))) continue;
                ScreenReader.Silence();
                if (IsEnabled() || binding.AllowDisabled) binding.Action(e);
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
                catch (Exception e) { Plugin.Log.LogError(Loc.T("input.handler_error", new { handler = DebugName, error = e.ToString() })); }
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
