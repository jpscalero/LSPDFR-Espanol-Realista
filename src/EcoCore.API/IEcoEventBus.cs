using System;

namespace EcoCore.API
{
    /// <summary>
    /// Synchronous, typed publish/subscribe bus. Events are dispatched by their exact runtime type.
    /// A failing handler never stops the other handlers of the same event.
    /// </summary>
    public interface IEcoEventBus
    {
        /// <summary>Publishes an event to all current subscribers of <typeparamref name="TEvent"/>.</summary>
        void Publish<TEvent>(TEvent evt) where TEvent : IEcoEvent;

        /// <summary>Subscribes a handler with default priority (0). Dispose the result to unsubscribe.</summary>
        IDisposable Subscribe<TEvent>(Action<TEvent> handler) where TEvent : IEcoEvent;

        /// <summary>Subscribes a handler. Handlers with a higher priority run first; equal priorities run in subscription order.</summary>
        IDisposable Subscribe<TEvent>(Action<TEvent> handler, int priority) where TEvent : IEcoEvent;

        /// <summary>Number of active subscribers of <typeparamref name="TEvent"/>.</summary>
        int CountSubscribers<TEvent>() where TEvent : IEcoEvent;
    }
}
