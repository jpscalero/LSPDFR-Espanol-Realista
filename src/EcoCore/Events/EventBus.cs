using System;
using System.Collections.Generic;
using EcoCore.API;
using EcoCore.Diagnostics;

namespace EcoCore.Events
{
    /// <summary>Thread-safe typed event bus with priorities, ordered dispatch and handler error isolation.</summary>
    public sealed class EventBus : IEcoEventBus, IDisposable
    {
        private sealed class Subscriber
        {
            public long Sequence;
            public int Priority;
            public Action<IEcoEvent> Handler;
            public bool Disposed;
        }

        private sealed class Subscription : IDisposable
        {
            private readonly EventBus _bus;
            private readonly Type _eventType;
            private readonly Subscriber _subscriber;
            private bool _disposed;

            public Subscription(EventBus bus, Type eventType, Subscriber subscriber)
            {
                _bus = bus;
                _eventType = eventType;
                _subscriber = subscriber;
            }

            public void Dispose()
            {
                if (_disposed) return;
                _disposed = true;
                _bus.Remove(_eventType, _subscriber);
            }
        }

        private readonly object _sync = new object();
        private readonly Dictionary<Type, List<Subscriber>> _subscriptions = new Dictionary<Type, List<Subscriber>>();
        private readonly Action<IEcoEvent, Exception> _onHandlerError;
        private long _sequence;
        private bool _disposed;

        public EventBus(Action<IEcoEvent, Exception> onHandlerError = null)
        {
            _onHandlerError = onHandlerError;
        }

        public void Publish<TEvent>(TEvent evt) where TEvent : IEcoEvent
        {
            if (evt == null) throw new ArgumentNullException("evt");

            Subscriber[] snapshot;
            lock (_sync)
            {
                if (_disposed) return;
                List<Subscriber> list;
                if (!_subscriptions.TryGetValue(typeof(TEvent), out list) || list.Count == 0) return;
                snapshot = list.ToArray();
            }

            for (int i = 0; i < snapshot.Length; i++)
            {
                Subscriber subscriber = snapshot[i];
                if (subscriber.Disposed) continue;
                try
                {
                    subscriber.Handler(evt);
                }
                catch (Exception ex)
                {
                    Action<IEcoEvent, Exception> handler = _onHandlerError;
                    if (handler != null)
                    {
                        try { handler(evt, ex); }
                        catch { }
                    }
                }
            }
        }

        public IDisposable Subscribe<TEvent>(Action<TEvent> handler) where TEvent : IEcoEvent
        {
            return Subscribe(handler, 0);
        }

        public IDisposable Subscribe<TEvent>(Action<TEvent> handler, int priority) where TEvent : IEcoEvent
        {
            if (handler == null) throw new ArgumentNullException("handler");

            var subscriber = new Subscriber
            {
                Priority = priority,
                Handler = delegate(IEcoEvent evt) { handler((TEvent)evt); }
            };

            lock (_sync)
            {
                if (_disposed) throw new ObjectDisposedException("EventBus");
                subscriber.Sequence = ++_sequence;

                List<Subscriber> list;
                if (!_subscriptions.TryGetValue(typeof(TEvent), out list))
                {
                    list = new List<Subscriber>();
                    _subscriptions[typeof(TEvent)] = list;
                }
                list.Add(subscriber);
                list.Sort(CompareSubscribers);
            }

            return new Subscription(this, typeof(TEvent), subscriber);
        }

        private static int CompareSubscribers(Subscriber a, Subscriber b)
        {
            int byPriority = b.Priority.CompareTo(a.Priority);
            if (byPriority != 0) return byPriority;
            return a.Sequence.CompareTo(b.Sequence);
        }

        private void Remove(Type eventType, Subscriber subscriber)
        {
            lock (_sync)
            {
                subscriber.Disposed = true;
                List<Subscriber> list;
                if (!_subscriptions.TryGetValue(eventType, out list)) return;
                list.Remove(subscriber);
                if (list.Count == 0) _subscriptions.Remove(eventType);
            }
        }

        public int CountSubscribers<TEvent>() where TEvent : IEcoEvent
        {
            lock (_sync)
            {
                List<Subscriber> list;
                if (!_subscriptions.TryGetValue(typeof(TEvent), out list)) return 0;
                int count = 0;
                for (int i = 0; i < list.Count; i++)
                {
                    if (!list[i].Disposed) count++;
                }
                return count;
            }
        }

        /// <summary>Returns a snapshot of the active subscriptions grouped by event type.</summary>
        public EventBusStatistics GetStatistics()
        {
            lock (_sync)
            {
                var subscriptions = new List<EventSubscriptionInfo>();
                foreach (KeyValuePair<Type, List<Subscriber>> pair in _subscriptions)
                {
                    int count = 0;
                    List<Subscriber> list = pair.Value;
                    for (int i = 0; i < list.Count; i++)
                    {
                        if (!list[i].Disposed) count++;
                    }
                    if (count == 0) continue;
                    subscriptions.Add(new EventSubscriptionInfo(pair.Key.FullName, pair.Key.Name, count));
                }
                subscriptions.Sort(delegate(EventSubscriptionInfo a, EventSubscriptionInfo b)
                {
                    int byCount = b.Subscribers.CompareTo(a.Subscribers);
                    if (byCount != 0) return byCount;
                    return string.Compare(a.EventType, b.EventType, StringComparison.Ordinal);
                });
                return new EventBusStatistics(subscriptions);
            }
        }

        public void Dispose()
        {
            lock (_sync)
            {
                if (_disposed) return;
                _disposed = true;
                foreach (List<Subscriber> list in _subscriptions.Values)
                {
                    for (int i = 0; i < list.Count; i++) list[i].Disposed = true;
                }
                _subscriptions.Clear();
            }
        }
    }
}
