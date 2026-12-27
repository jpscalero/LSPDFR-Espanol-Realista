using System;

namespace EcoCore.API.Events
{
    /// <summary>Published by the core after all resources were loaded and the kernel is ready.</summary>
    public sealed class CoreStartedEvent : EcoEventBase
    {
        public CoreStartedEvent(DateTimeOffset startedAt) : base("core.started") { StartedAt = startedAt; }
        public DateTimeOffset StartedAt { get; private set; }
    }

    /// <summary>Published by the core just before resources are unloaded and the kernel stops.</summary>
    public sealed class CoreStoppingEvent : EcoEventBase
    {
        public CoreStoppingEvent() : base("core.stopping") { }
    }

    /// <summary>Published after a resource finished OnLoad successfully.</summary>
    public sealed class ResourceLoadedEvent : EcoEventBase
    {
        public ResourceLoadedEvent(string resourceName, Version version, string assemblyPath) : base("resource.loaded")
        {
            ResourceName = resourceName;
            Version = version;
            AssemblyPath = assemblyPath;
        }

        public string ResourceName { get; private set; }
        public Version Version { get; private set; }
        public string AssemblyPath { get; private set; }
    }

    /// <summary>Published after a resource was unloaded during shutdown.</summary>
    public sealed class ResourceUnloadedEvent : EcoEventBase
    {
        public ResourceUnloadedEvent(string resourceName) : base("resource.unloaded") { ResourceName = resourceName; }
        public string ResourceName { get; private set; }
    }

    /// <summary>Published when the core disables a resource because it reached the consecutive error limit.</summary>
    public sealed class ResourceDisabledEvent : EcoEventBase
    {
        public ResourceDisabledEvent(string resourceName, string reason) : base("resource.disabled")
        {
            ResourceName = resourceName;
            Reason = reason;
        }

        public string ResourceName { get; private set; }
        public string Reason { get; private set; }
    }

    /// <summary>Published after the config.json of a resource was reloaded (successfully or not).</summary>
    public sealed class ResourceConfigReloadedEvent : EcoEventBase
    {
        public ResourceConfigReloadedEvent(string resourceName, bool succeeded, string error) : base("resource.configReloaded")
        {
            ResourceName = resourceName;
            Succeeded = succeeded;
            Error = error;
        }

        public string ResourceName { get; private set; }
        public bool Succeeded { get; private set; }
        public string Error { get; private set; }
    }
}
