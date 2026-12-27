#nullable enable
using System;
using System.Collections.Generic;

namespace NodeUI
{
    /// <summary>Base payload. Prevent also stops propagation; StopPropagation alone keeps the default action.</summary>
    public class EventPayload
    {
        public bool Prevented { get; private set; }
        public bool Stopped { get; private set; }

        public void Prevent()
        {
            Prevented = true;
            Stopped = true;
        }

        public void StopPropagation()
        {
            Stopped = true;
        }
    }

    public interface IEventSource
    {
        string Name { get; }
        void Clear();
    }

    /// <summary>
    /// Ordered subscriber list (higher priority first). Subscribers added or removed while an event is being
    /// thrown take effect immediately: removed ones are skipped, added ones wait for the next throw.
    /// </summary>
    public sealed class EventSource<T> : IEventSource where T : EventPayload
    {
        private sealed class Subscription : IDisposable
        {
            public EventSource<T> Owner = default!;
            public Action<T> Handler = default!;
            public int Priority;
            public bool Active = true;

            public void Dispose()
            {
                if (!Active) return;
                Active = false;
                Owner._subscriptions.Remove(this);
            }
        }

        private readonly List<Subscription> _subscriptions = new List<Subscription>();

        public string Name { get; }

        public EventSource(string name)
        {
            Name = name;
        }

        public bool HasSubscribers => _subscriptions.Count > 0;

        public IDisposable Subscribe(Action<T> handler, int priority = 0)
        {
            var subscription = new Subscription { Owner = this, Handler = handler, Priority = priority };
            int index = _subscriptions.FindIndex(s => s.Priority < priority);
            if (index < 0) _subscriptions.Add(subscription);
            else _subscriptions.Insert(index, subscription);
            return subscription;
        }

        public T Throw(T payload)
        {
            foreach (var subscription in _subscriptions.ToArray())
            {
                if (!subscription.Active) continue;
                subscription.Handler(payload);
                if (payload.Stopped) break;
            }
            return payload;
        }

        public void Clear()
        {
            foreach (var subscription in _subscriptions) subscription.Active = false;
            _subscriptions.Clear();
        }
    }
}
