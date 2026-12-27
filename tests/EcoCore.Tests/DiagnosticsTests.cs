using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using EcoCore.API;
using EcoCore.API.Events;
using EcoCore.Config;
using EcoCore.Data;
using EcoCore.Diagnostics;
using EcoCore.Events;
using EcoCore.Logging;
using EcoCore.Resources;
using EcoCore.Tests.TestHelpers;
using Xunit;

namespace EcoCore.Tests
{
    public class DiagnosticsTests
    {
        private sealed class SlowTickResource : IEcoResource
        {
            public string ResourceName { get { return "Slow"; } }
            public Version Version { get { return new Version(1, 0); } }

            public void OnLoad(IEcoCore core)
            {
                core.Events.Subscribe<TestPingEvent>(delegate { });
            }

            public void OnUnload() { }

            public void OnTick()
            {
                Thread.Sleep(3);
            }
        }

        private sealed class ReloadProbeResource : IEcoResource
        {
            public static int LoadCalls;
            public static int UnloadCalls;
            public static int TickCalls;
            public static IEcoCore LastCore;

            public static void Reset()
            {
                LoadCalls = 0;
                UnloadCalls = 0;
                TickCalls = 0;
                LastCore = null;
            }

            public string ResourceName { get { return "Probe"; } }
            public Version Version { get { return new Version(2, 0); } }

            public void OnLoad(IEcoCore core)
            {
                LoadCalls++;
                LastCore = core;
                core.Events.Subscribe<TestPingEvent>(delegate { });
            }

            public void OnUnload() { UnloadCalls++; }

            public void OnTick() { TickCalls++; }
        }

        private static void CopyResource(string resourcesDirectory, string resourceName, Type resourceType)
        {
            string directory = Path.Combine(resourcesDirectory, resourceName);
            Directory.CreateDirectory(directory);
            string assemblyName = resourceType.Assembly.GetName().Name;
            File.Copy(resourceType.Assembly.Location, Path.Combine(directory, assemblyName + ".dll"));
        }

        [Fact]
        public void EventBusStatistics_CountsAndRemovesSubscribersPerEventType()
        {
            using (EventBus bus = new EventBus())
            {
                IDisposable s1 = bus.Subscribe<TestPingEvent>(delegate { });
                IDisposable s2 = bus.Subscribe<TestPingEvent>(delegate { });
                IDisposable s3 = bus.Subscribe<TestOtherEvent>(delegate { });

                EventBusStatistics stats = bus.GetStatistics();
                Assert.Equal(2, stats.EventTypeCount);
                Assert.Equal(3, stats.TotalSubscribers);
                Assert.Equal("TestPingEvent", stats.Subscriptions[0].ShortName);
                Assert.Equal(2, stats.Subscriptions[0].Subscribers);
                Assert.Equal("TestOtherEvent", stats.Subscriptions[1].ShortName);
                Assert.Equal(1, stats.Subscriptions[1].Subscribers);

                s1.Dispose();
                s2.Dispose();
                stats = bus.GetStatistics();
                Assert.Equal(1, stats.EventTypeCount);
                Assert.Equal(1, stats.TotalSubscribers);
                Assert.Equal("TestOtherEvent", stats.Subscriptions[0].ShortName);

                s3.Dispose();
                Assert.Equal(0, bus.GetStatistics().TotalSubscribers);
                Assert.Equal(0, bus.GetStatistics().EventTypeCount);
            }
        }

        [Fact]
        public void ResourceManager_RecordsTickTimingAndErrorStatistics()
        {
            using (TempDirectory temp = new TempDirectory())
            using (LogManager logs = new LogManager(temp.Combine("logs"), "test.log", LogLevel.Debug))
            using (EventBus bus = new EventBus())
            using (SqliteDatabase db = new SqliteDatabase(temp.Combine("ecocore.db")))
            using (ConfigService configs = new ConfigService(logs.Core, true, 0))
            {
                db.ExecuteScript(TestPaths.ReadFrameworkSchema());
                GlobalConfig global = new GlobalConfig(temp.Combine("ecocore.ini"), new TestLogger());
                ResourceManager manager = new ResourceManager(temp.Path, temp.Combine("Resources"), bus, db, configs, global, logs, 5);

                Assert.True(manager.Load(new SlowTickResource(), null));
                Assert.True(manager.Load(new RecordingResource("Fast", new List<string>()), null));
                Assert.True(manager.Load(new PatternTickResource("Flaky", true), null));

                manager.Tick();
                manager.Tick();
                manager.Tick();

                IReadOnlyList<ResourceStatistics> stats = manager.GetStatistics();
                Assert.Equal(3, stats.Count);
                Assert.Equal(new[] { "Slow", "Fast", "Flaky" }, stats.Select(s => s.ResourceName).ToArray());

                ResourceStatistics slow = stats.Single(s => s.ResourceName == "Slow");
                Assert.Equal(3, slow.TickCount);
                Assert.Equal(0, slow.ErrorCount);
                Assert.True(slow.TotalTickMs >= 3.0);
                Assert.True(slow.MaxTickMs >= 1.0);
                Assert.True(slow.LastTickMs >= 0.0);
                Assert.True(slow.AverageTickMs > 0.0);
                Assert.True(slow.TotalTickMs >= slow.MaxTickMs);
                Assert.Equal(new Version(1, 0), slow.Version);

                ResourceStatistics fast = stats.Single(s => s.ResourceName == "Fast");
                Assert.Equal(3, fast.TickCount);
                Assert.Equal(0, fast.ErrorCount);
                Assert.True(fast.TotalTickMs >= 0.0);

                ResourceStatistics flaky = stats.Single(s => s.ResourceName == "Flaky");
                Assert.Equal(3, flaky.TickCount);
                Assert.Equal(3, flaky.ErrorCount);
                Assert.True(manager.IsLoaded("Flaky"));

                Assert.Equal(3, bus.GetStatistics().TotalSubscribers);
                manager.UnloadAll();
                Assert.Empty(manager.GetStatistics());
            }
        }

        [Fact]
        public void ResourceManager_ReloadResource_RecreatesInstanceReloadsConfigAndReplacesSubscriptions()
        {
            ReloadProbeResource.Reset();
            using (TempDirectory temp = new TempDirectory())
            using (LogManager logs = new LogManager(temp.Combine("logs"), "test.log", LogLevel.Debug))
            using (EventBus bus = new EventBus())
            using (SqliteDatabase db = new SqliteDatabase(temp.Combine("ecocore.db")))
            using (ConfigService configs = new ConfigService(logs.Core, true, 0))
            {
                db.ExecuteScript(TestPaths.ReadFrameworkSchema());
                GlobalConfig global = new GlobalConfig(temp.Combine("ecocore.ini"), new TestLogger());
                ResourceManager manager = new ResourceManager(temp.Path, temp.Combine("Resources"), bus, db, configs, global, logs, 5);

                string resourceDir = temp.CreateSubdirectory("Resources/Probe");
                string configPath = Path.Combine(resourceDir, "config.json");
                File.WriteAllText(configPath, "{ \"value\": 1 }");

                Assert.True(manager.Load(new ReloadProbeResource(), resourceDir));
                Assert.Equal(1, ReloadProbeResource.LoadCalls);
                IEcoCore firstCore = ReloadProbeResource.LastCore;
                Assert.Equal(1, firstCore.Config.GetInt("value"));

                manager.Tick();
                manager.Tick();
                Assert.Equal(2L, manager.GetStatistics().Single().TickCount);

                // Modify config.json on disk before the hot reload.
                File.WriteAllText(configPath, "{ \"value\": 2 }");

                string message;
                Assert.False(manager.ReloadResource("Unknown", out message));
                Assert.Contains("no está cargado", message);
                Assert.False(manager.ReloadResource("  ", out message));
                Assert.Contains("Indica", message);

                Assert.True(manager.ReloadResource("probe", out message));
                Assert.Contains("recargado", message);

                Assert.Equal(2, ReloadProbeResource.LoadCalls);
                Assert.Equal(1, ReloadProbeResource.UnloadCalls);
                Assert.True(manager.IsLoaded("Probe"));
                Assert.NotSame(firstCore, ReloadProbeResource.LastCore);
                Assert.Equal(2, ReloadProbeResource.LastCore.Config.GetInt("value"));

                // Old subscriptions are gone, new instance has one subscription and fresh stats.
                Assert.Equal(1, bus.CountSubscribers<TestPingEvent>());
                Assert.Equal(1, bus.GetStatistics().TotalSubscribers);
                ResourceStatistics afterReload = manager.GetStatistics().Single();
                Assert.Equal("Probe", afterReload.ResourceName);
                Assert.Equal(0L, afterReload.TickCount);

                manager.Tick();
                Assert.Equal(3, ReloadProbeResource.TickCalls);
                Assert.Equal(1L, manager.GetStatistics().Single().TickCount);

                // The old resource context is disposed.
                Assert.Throws<ObjectDisposedException>(() => firstCore.Events.Publish(new TestPingEvent()));

                // Both loads are recorded in eco_resources.
                Assert.Equal(2L, db.Scalar<long>("SELECT COUNT(*) FROM eco_resources WHERE resource_name = 'Probe'"));
                Assert.Equal(1L, db.Scalar<long>("SELECT COUNT(*) FROM eco_resources WHERE resource_name = 'Probe' AND unloaded_at_utc IS NULL"));
                Assert.Equal(1L, db.Scalar<long>("SELECT COUNT(*) FROM eco_resources WHERE resource_name = 'Probe' AND unloaded_at_utc IS NOT NULL"));

                manager.UnloadAll();
                configs.Dispose();
                using (var stream = new FileStream(logs.Core.LogFilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var reader = new StreamReader(stream))
                {
                    string logText = reader.ReadToEnd();
                    Assert.Contains("Unloaded resource 'Probe' for hot reload.", logText);
                    Assert.Contains("Resource 'Probe' reloaded.", logText);
                    Assert.Contains("Loaded resource 'Probe' v2.0", logText);
                }
            }
        }

        [Fact]
        public void EcoKernel_DiagnosticsSnapshot_EventBusAndHotReload()
        {
            using (TempDirectory temp = new TempDirectory())
            {
                string resourcesDir = Path.Combine(temp.Path, "Resources");
                CopyResource(resourcesDir, "Dispatch", typeof(EcoCore.Resources.Dispatch.DispatchResource));
                CopyResource(resourcesDir, "PatrolStats", typeof(EcoCore.Resources.PatrolStats.PatrolStatsResource));

                string reloadMessage;
                using (EcoKernel kernel = new EcoKernel(new EcoKernelOptions { DataDirectory = temp.Path }))
                {
                    kernel.Start();
                    kernel.Tick();
                    kernel.Tick();

                    DiagnosticsSnapshot snapshot = kernel.GetDiagnostics();
                    Assert.True(snapshot.IsStarted);
                    Assert.True(snapshot.WorkingSetBytes > 0);
                    Assert.True(snapshot.PrivateMemoryBytes > 0);
                    Assert.True(snapshot.ManagedMemoryBytes > 0);
                    Assert.Equal(2, snapshot.LoadedResourceCount);
                    Assert.Equal(2, snapshot.Resources.Count);
                    Assert.Equal("Dispatch", snapshot.Resources[0].ResourceName);
                    Assert.Equal("PatrolStats", snapshot.Resources[1].ResourceName);
                    Assert.Equal(2, snapshot.Resources[0].TickCount);
                    Assert.Equal(2, snapshot.Resources[1].TickCount);
                    Assert.Equal(2, snapshot.TickRanking.Count);
                    Assert.True(snapshot.TickRanking[0].TotalTickMs >= snapshot.TickRanking[1].TotalTickMs);
                    Assert.Equal(kernel.DatabasePath, snapshot.DatabasePath);
                    Assert.True(snapshot.DatabaseSizeBytes > 0);

                    // 8 event types: PlayerOnDutyChanged, CallClosed, CalloutStarted, CalloutCompleted,
                    // CallCreated, PlayerWantedLevelChanged, DispatchRecordCreated, Notification.
                    Assert.Equal(8, snapshot.EventBus.EventTypeCount);
                    Assert.Equal(11, snapshot.EventBus.TotalSubscribers);
                    EventSubscriptionInfo calloutStarted = snapshot.EventBus.Subscriptions.Single(s => s.EventType.EndsWith("CalloutStartedEvent", StringComparison.Ordinal));
                    Assert.Equal(2, calloutStarted.Subscribers);
                    EventSubscriptionInfo calloutCompleted = snapshot.EventBus.Subscriptions.Single(s => s.EventType.EndsWith("CalloutCompletedEvent", StringComparison.Ordinal));
                    Assert.Equal(2, calloutCompleted.Subscribers);
                    Assert.Equal(1, snapshot.EventBus.Subscriptions.Single(s => s.EventType.EndsWith("NotificationEvent", StringComparison.Ordinal)).Subscribers);

                    string text = EcoDiagnostics.FormatText(snapshot);
                    Assert.Contains("Estado: iniciado | Recursos cargados: 2", text);
                    Assert.Contains("Memoria: working set", text);
                    Assert.Contains("Suscripciones a eventos (total 11 en 8 tipo(s))", text);
                    Assert.Contains("CalloutStartedEvent: 2", text);
                    Assert.Contains("Ranking OnTick", text);
                    Assert.Contains("over budget", text);
                    Assert.Contains("Dispatch", text);
                    Assert.Contains("PatrolStats", text);
                    Assert.Contains("1. ", text);

                    // Hot reload through the kernel.
                    Assert.True(kernel.ReloadResource("PatrolStats", out reloadMessage));
                    Assert.Contains("recargado", reloadMessage);
                    Assert.True(kernel.Resources.IsLoaded("PatrolStats"));
                    Assert.Equal(11, kernel.EventBus.GetStatistics().TotalSubscribers);

                    Assert.False(kernel.ReloadResource("Missing", out reloadMessage));
                    Assert.Contains("no está cargado", reloadMessage);
                    Assert.False(kernel.ReloadResource(null, out reloadMessage));
                    Assert.Contains("Indica", reloadMessage);

                    kernel.Tick();
                    DiagnosticsSnapshot afterReload = kernel.GetDiagnostics();
                    Assert.Equal(2, afterReload.LoadedResourceCount);
                    Assert.Equal(1L, afterReload.Resources.Single(r => r.ResourceName == "PatrolStats").TickCount);
                    Assert.Equal(3L, afterReload.Resources.Single(r => r.ResourceName == "Dispatch").TickCount);
                    Assert.Equal(8, afterReload.EventBus.EventTypeCount);
                    Assert.Equal(11, afterReload.EventBus.TotalSubscribers);
                }

                string log = File.ReadAllText(Path.Combine(temp.Path, "logs", "ecocore.log"));
                Assert.Contains("Unloaded resource 'PatrolStats' for hot reload.", log);
                Assert.Contains("Resource 'PatrolStats' reloaded.", log);
                Assert.Contains("Loaded resource 'PatrolStats'", log);
            }
        }
    }
}
