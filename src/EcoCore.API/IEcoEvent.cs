using System;

namespace EcoCore.API
{
    /// <summary>
    /// Base contract of every event published through the typed event bus.
    /// Handlers subscribe to a concrete event type; events are dispatched by their exact type.
    /// </summary>
    public interface IEcoEvent
    {
        /// <summary>Stable name of the event (for example "player.dutyChanged").</summary>
        string EventName { get; }

        /// <summary>UTC timestamp created when the event instance was constructed.</summary>
        DateTimeOffset Timestamp { get; }

        /// <summary>Name of the resource that published the event. The core fills it when it is empty.</summary>
        string Source { get; set; }
    }

    /// <summary>Base class for EcoCore events. Derive from it and pass a stable event name to the constructor.</summary>
    public abstract class EcoEventBase : IEcoEvent
    {
        private readonly string _eventName;

        protected EcoEventBase(string eventName = null)
        {
            _eventName = eventName;
            Timestamp = DateTimeOffset.UtcNow;
        }

        public string EventName
        {
            get { return string.IsNullOrEmpty(_eventName) ? GetType().Name : _eventName; }
        }

        public DateTimeOffset Timestamp { get; private set; }

        public string Source { get; set; }
    }
}
