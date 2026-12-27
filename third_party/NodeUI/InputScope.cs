#nullable disable warnings
using System;
using System.Collections.Generic;
using System.Linq;

namespace NodeUI
{
    public interface ITextInputBlocker { }

    /// <summary>
    /// Behaviour shared by widgets and the manager: actions, input handling, lazily created events, and
    /// scoped cleanups released on destruction (or on unmount, for mount-owned resources).
    /// </summary>
    public abstract partial class InputScope
    {
        public UIOptions Services => (this as UIManager ?? (this as Widget)?.Manager)?.Options ?? Host.Default;
        private List<Action> _cleanups = new List<Action>();
        private List<Action> _mountCleanups = new List<Action>();
        private List<IEventSource> _sources;
        private EventSource<InputEvent> _input;

        public bool Destroyed { get; protected set; }
        public bool Destroying { get; protected set; }

        /// <summary>Stops input dispatch at this scope: actions the focus path doesn't handle never reach ancestors.</summary>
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
                catch (Exception e) { Services.LogError(Services.T("input.handler_error", ("handler", DebugName), ("error", e.ToString()))); }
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
