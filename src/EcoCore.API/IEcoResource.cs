using System;

namespace EcoCore.API
{
    /// <summary>
    /// Contract implemented by every EcoCore resource.
    /// A resource is a class library that contains one or more public, non-abstract
    /// classes with a parameterless constructor implementing this interface.
    /// </summary>
    public interface IEcoResource
    {
        /// <summary>Unique name of the resource. It is also the name used in events, logs and the database.</summary>
        string ResourceName { get; }

        /// <summary>Version of the resource.</summary>
        Version Version { get; }

        /// <summary>Called once when the resource is loaded. Subscribe to events and prepare state here.</summary>
        void OnLoad(IEcoCore core);

        /// <summary>Called once when the resource is unloaded or disabled. Release owned state here.</summary>
        void OnUnload();

        /// <summary>Called on the game thread for every tick while the resource is loaded.</summary>
        void OnTick();
    }
}
