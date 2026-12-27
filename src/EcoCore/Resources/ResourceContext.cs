using System;
using System.Collections.Generic;
using EcoCore.API;
using EcoCore.Config;
using EcoCore.Logging;

namespace EcoCore.Resources
{
    /// <summary>
    /// The IEcoCore instance handed to one resource. It scopes events, config and logging to the
    /// resource and tracks every subscription so they are released automatically on unload.
    /// </summary>
    internal sealed class ResourceContext : IEcoCore, IDisposable
    {
        private readonly object _sync = new object();
        private readonly ResourceManager _manager;
        private readonly string _resourceName;
        private readonly List<IDisposable> _subscriptions = new List<IDisposable>();
        private readonly Func<IEcoProfile> _profileProvider;
        private bool _disposed;

        public ResourceContext(ResourceManager manager, string resourceName, string resourceDirectory, string dataDirectory, IEcoConfig config, IEcoEventBus events, IEcoDatabase database, IEcoGlobalConfig globalConfig, LogManager logManager, Func<IEcoProfile> profileProvider = null)
        {
            _manager = manager;
            _resourceName = resourceName;
            ResourceDirectory = resourceDirectory;
            DataDirectory = dataDirectory;
            Config = config;
            Database = database;
            Global = globalConfig;
            _profileProvider = profileProvider;
            Log = new ScopedLogger(logManager.GetResourceLogger(resourceName), resourceName);
            Events = new ScopedEventBus(this, events);
        }

        public IEcoEventBus Events { get; private set; }
        public IEcoDatabase Database { get; private set; }
        public IEcoConfig Config { get; private set; }
        public IEcoLogger Log { get; private set; }
        public IEcoGlobalConfig Global { get; private set; }
        public string DataDirectory { get; private set; }
        public string ResourceDirectory { get; private set; }

        public IEcoResourceRegistry Resources
        {
            get { return _manager; }
        }

        public IEcoProfile Profile
        {
            get
            {
                try
                {
                    IEcoProfile profile = _profileProvider != null ? _profileProvider() : null;
                    return profile ?? ProfileService.Default;
                }
                catch { return ProfileService.Default; }
            }
        }

        private void Track(IDisposable subscription)
        {
            lock (_sync)
            {
                if (_disposed)
                {
                    try { subscription.Dispose(); }
                    catch { }
                    throw new ObjectDisposedException("ResourceContext", "The resource context for '" + _resourceName + "' is already disposed.");
                }
                _subscriptions.Add(subscription);
            }
        }

        private void Untrack(IDisposable subscription)
        {
            lock (_sync)
            {
                _subscriptions.Remove(subscription);
            }
        }

        private void ThrowIfDisposed()
        {
            lock (_sync)
            {
                if (_disposed) throw new ObjectDisposedException("ResourceContext", "The resource context for '" + _resourceName + "' is already disposed.");
            }
        }

        public void Dispose()
        {
            IDisposable[] snapshot;
            lock (_sync)
            {
                if (_disposed) return;
                _disposed = true;
                snapshot = _subscriptions.ToArray();
                _subscriptions.Clear();
            }

            for (int i = 0; i < snapshot.Length; i++)
            {
                try { snapshot[i].Dispose(); }
                catch { }
            }
        }

        private sealed class ScopedSubscription : IDisposable
        {
            private readonly ResourceContext _owner;
            private IDisposable _inner;
            private bool _disposed;

            public ScopedSubscription(ResourceContext owner, IDisposable inner)
            {
                _owner = owner;
                _inner = inner;
            }

            public void Dispose()
            {
                if (_disposed) return;
                _disposed = true;
                IDisposable inner = _inner;
                _inner = null;
                if (inner == null) return;
                _owner.Untrack(this);
                try { inner.Dispose(); }
                catch { }
            }
        }

        private sealed class ScopedEventBus : IEcoEventBus
        {
            private readonly ResourceContext _owner;
            private readonly IEcoEventBus _inner;

            public ScopedEventBus(ResourceContext owner, IEcoEventBus inner)
            {
                _owner = owner;
                _inner = inner;
            }

            public void Publish<TEvent>(TEvent evt) where TEvent : IEcoEvent
            {
                if (evt == null) throw new ArgumentNullException("evt");
                _owner.ThrowIfDisposed();
                if (string.IsNullOrEmpty(evt.Source)) evt.Source = _owner._resourceName;
                _inner.Publish(evt);
            }

            public IDisposable Subscribe<TEvent>(Action<TEvent> handler) where TEvent : IEcoEvent
            {
                return Subscribe(handler, 0);
            }

            public IDisposable Subscribe<TEvent>(Action<TEvent> handler, int priority) where TEvent : IEcoEvent
            {
                if (handler == null) throw new ArgumentNullException("handler");
                _owner.ThrowIfDisposed();
                IDisposable inner = _inner.Subscribe(handler, priority);
                ScopedSubscription scoped = new ScopedSubscription(_owner, inner);
                _owner.Track(scoped);
                return scoped;
            }

            public int CountSubscribers<TEvent>() where TEvent : IEcoEvent
            {
                return _inner.CountSubscribers<TEvent>();
            }
        }
    }
}
