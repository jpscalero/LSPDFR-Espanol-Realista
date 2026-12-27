using System;
using System.Collections.Generic;

namespace EcoCore.Diagnostics
{
    /// <summary>Number of active subscribers of one event type.</summary>
    public sealed class EventSubscriptionInfo
    {
        public EventSubscriptionInfo(string eventType, string shortName, int subscribers)
        {
            EventType = eventType ?? string.Empty;
            ShortName = shortName ?? string.Empty;
            Subscribers = subscribers;
        }

        /// <summary>Full name of the event type.</summary>
        public string EventType { get; private set; }

        /// <summary>Short name of the event type (class name).</summary>
        public string ShortName { get; private set; }

        public int Subscribers { get; private set; }
    }

    /// <summary>Snapshot of the event bus subscriptions.</summary>
    public sealed class EventBusStatistics
    {
        public EventBusStatistics(IReadOnlyList<EventSubscriptionInfo> subscriptions)
        {
            Subscriptions = subscriptions ?? new EventSubscriptionInfo[0];
            int total = 0;
            for (int i = 0; i < Subscriptions.Count; i++) total += Subscriptions[i].Subscribers;
            TotalSubscribers = total;
            EventTypeCount = Subscriptions.Count;
        }

        public int EventTypeCount { get; private set; }
        public int TotalSubscribers { get; private set; }
        public IReadOnlyList<EventSubscriptionInfo> Subscriptions { get; private set; }
    }

    /// <summary>Timing and error statistics of one resource.</summary>
    public sealed class ResourceStatistics
    {
        public ResourceStatistics(string resourceName, Version version, string assemblyPath, long tickCount, long errorCount, double totalTickMs, double averageTickMs, double maxTickMs, double lastTickMs, long overBudgetCount = 0)
        {
            ResourceName = resourceName ?? string.Empty;
            Version = version ?? new Version(0, 0);
            AssemblyPath = assemblyPath ?? string.Empty;
            TickCount = tickCount;
            ErrorCount = errorCount;
            TotalTickMs = totalTickMs;
            AverageTickMs = averageTickMs;
            MaxTickMs = maxTickMs;
            LastTickMs = lastTickMs;
            OverBudgetCount = overBudgetCount;
        }

        public string ResourceName { get; private set; }
        public Version Version { get; private set; }
        public string AssemblyPath { get; private set; }
        public long TickCount { get; private set; }
        public long ErrorCount { get; private set; }
        public double TotalTickMs { get; private set; }
        public double AverageTickMs { get; private set; }
        public double MaxTickMs { get; private set; }
        public double LastTickMs { get; private set; }

        /// <summary>Number of OnTick calls whose duration exceeded the configured TickBudgetMs.</summary>
        public long OverBudgetCount { get; private set; }
    }

    /// <summary>Point-in-time diagnostics of the kernel, used by EcoDevTools and /eco diag.</summary>
    public sealed class DiagnosticsSnapshot
    {
        public DiagnosticsSnapshot()
        {
            Resources = new ResourceStatistics[0];
            TickRanking = new ResourceStatistics[0];
            EventBus = new EventBusStatistics(null);
        }

        public DateTimeOffset CapturedAt { get; set; }
        public bool IsStarted { get; set; }
        public long WorkingSetBytes { get; set; }
        public long PrivateMemoryBytes { get; set; }
        public long ManagedMemoryBytes { get; set; }
        public int Gen0Collections { get; set; }
        public int Gen1Collections { get; set; }
        public int Gen2Collections { get; set; }
        public int LoadedResourceCount { get; set; }

        /// <summary>Statistics of the loaded resources in load order.</summary>
        public IReadOnlyList<ResourceStatistics> Resources { get; set; }

        /// <summary>Statistics of the loaded resources sorted by total OnTick time (descending).</summary>
        public IReadOnlyList<ResourceStatistics> TickRanking { get; set; }

        public EventBusStatistics EventBus { get; set; }
        public string DatabasePath { get; set; }
        public long DatabaseSizeBytes { get; set; }
    }
}
