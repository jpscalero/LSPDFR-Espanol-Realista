using System;
using System.Collections.Generic;

namespace EcoCore.API
{
    /// <summary>Read-only registry of the resources that are loaded right now.</summary>
    public interface IEcoResourceRegistry
    {
        /// <summary>Snapshot of the currently loaded resources, in load order.</summary>
        IReadOnlyList<ResourceInfo> Loaded { get; }

        /// <summary>True when a resource with this name (case-insensitive) is loaded.</summary>
        bool IsLoaded(string resourceName);

        /// <summary>Returns the info of a loaded resource, or null.</summary>
        ResourceInfo Get(string resourceName);
    }

    /// <summary>Public information about a loaded resource.</summary>
    public sealed class ResourceInfo
    {
        public ResourceInfo(string resourceName, Version version, string assemblyPath, DateTimeOffset loadedAt)
        {
            ResourceName = resourceName;
            Version = version;
            AssemblyPath = assemblyPath;
            LoadedAt = loadedAt;
        }

        public string ResourceName { get; private set; }
        public Version Version { get; private set; }
        public string AssemblyPath { get; private set; }
        public DateTimeOffset LoadedAt { get; private set; }
    }
}
