namespace EcoCore.API
{
    /// <summary>
    /// Per-resource view of the core. The instance passed to <see cref="IEcoResource.OnLoad"/>
    /// is scoped to that resource: <see cref="Events"/> stamps its name as the event source,
    /// <see cref="Config"/> is its own config.json, and <see cref="Log"/> prefixes its messages.
    /// </summary>
    public interface IEcoCore
    {
        IEcoEventBus Events { get; }
        IEcoDatabase Database { get; }
        IEcoConfig Config { get; }
        IEcoLogger Log { get; }
        IEcoGlobalConfig Global { get; }
        IEcoResourceRegistry Resources { get; }
        string DataDirectory { get; }
        string ResourceDirectory { get; }

        /// <summary>Active regional profile (us_sa / es), selectable with [Core] RegionProfile in ecocore.ini.</summary>
        IEcoProfile Profile { get; }
    }
}
