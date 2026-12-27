using System;
using System.Collections.Generic;
using System.IO;
using EcoCore.API;
using EcoCore.API.Events;
using EcoCore.Config;
using EcoCore.Data;
using EcoCore.Events;
using EcoCore.Logging;
using EcoCore.Resources;
using EcoCore.Tests.TestHelpers;
using Xunit;

namespace EcoCore.Tests
{
    public class ResourceManagerTests
    {
        private sealed class Harness : IDisposable
        {
            public readonly TempDirectory Temp = new TempDirectory();
            public readonly TestLogger GlobalLog = new TestLogger();
            public readonly LogManager Logs;
            public readonly EcoLogger Logger;
            public readonly EventBus Bus;
            public readonly SqliteDatabase Db;
            public readonly ConfigService Configs;
            public readonly GlobalConfig Global;
            public readonly ResourceManager Manager;

            public Harness(int maxErrors = 5, double tickBudgetMs = 2.0, bool degradeSlowResources = false)
            {
                Logs = new LogManager(Temp.Combine("logs"), "test.log", LogLevel.Debug);
                Logger = Logs.Core;
                Bus = new EventBus(delegate(IEcoEvent evt, Exception ex) { Logger.Error("event handler failed", ex); });
                Db = new SqliteDatabase(Temp.Combine("ecocore.db"));
                Db.ExecuteScript(TestPaths.ReadFrameworkSchema());
                Configs = new ConfigService(Logger, true, 0);
                Global = new GlobalConfig(Temp.Combine("ecocore.ini"), GlobalLog);
                Manager = new ResourceManager(Temp.Path, Temp.Combine("Resources"), Bus, Db, Configs, Global, Logs, maxErrors, tickBudgetMs, degradeSlowResources);
            }

            public string LogText()
            {
                return ReadLog("test.log");
            }

            public string ResourceLogText(string resourceName)
            {
                return ReadLog(resourceName + ".log");
            }

            private string ReadLog(string fileName)
            {
                string path = Path.Combine(Temp.Path, "logs", fileName);
                if (!File.Exists(path)) return string.Empty;
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var reader = new StreamReader(stream))
                {
                    return reader.ReadToEnd();
                }
            }

            public void Dispose()
            {
                Manager.UnloadAll();
                Configs.Dispose();
                Db.Dispose();
                Bus.Dispose();
                Logs.Dispose();
                Temp.Dispose();
            }
        }

        [Fact]
        public void Load_ScopesConfigEventsAndLog_AndCleansUpOnUnload()
        {
            using (Harness h = new Harness())
            {
                var calls = new List<string>();
                string dirA = h.Temp.CreateSubdirectory("Resources/Alpha");
                File.WriteAllText(Path.Combine(dirA, "config.json"), "{ \"value\": 42 }");
                string dirB = h.Temp.CreateSubdirectory("Resources/Beta");

                RecordingResource alpha = new RecordingResource("Alpha", calls);
                RecordingResource beta = new RecordingResource("Beta", calls);

                Assert.True(h.Manager.Load(alpha, dirA));
                Assert.True(h.Manager.Load(beta, dirB));
                Assert.False(h.Manager.Load(new RecordingResource("alpha", calls), null));

                Assert.True(h.Manager.IsLoaded("ALPHA"));
                Assert.Equal(2, h.Manager.Loaded.Count);
                Assert.Equal(new Version(2, 1, 0), h.Manager.Get("Alpha").Version);
                Assert.Equal("Alpha", h.Manager.Loaded[0].ResourceName);

                Assert.Equal(42, alpha.Core.Config.GetInt("value"));
                Assert.Equal(dirA, alpha.Core.ResourceDirectory);
                Assert.Equal(h.Temp.Path, alpha.Core.DataDirectory);
                Assert.Same(h.Global, alpha.Core.Global);
                Assert.Equal(2, alpha.Core.Resources.Loaded.Count);
                Assert.Equal(2, h.Bus.CountSubscribers<TestPingEvent>());
                Assert.Equal(2L, h.Db.Scalar<long>("SELECT COUNT(*) FROM eco_resources WHERE unloaded_at_utc IS NULL"));

                // Events published through a scoped bus get the resource name as source.
                alpha.Core.Events.Publish(new TestPingEvent("hello"));
                Assert.NotNull(beta.LastPing);
                Assert.Equal("Alpha", beta.LastPing.Source);
                Assert.Equal("hello", beta.LastPing.Payload);

                beta.Core.Events.Publish(new TestPingEvent("world"));
                Assert.Equal("Beta", alpha.LastPing.Source);

                alpha.Core.Events.Publish(new TestPingEvent("manual") { Source = "Custom" });
                Assert.Equal("Custom", beta.LastPing.Source);

                alpha.Core.Log.Info("hello from resource");
                Assert.True(h.ResourceLogText("Alpha").Contains("[Alpha] hello from resource"));
                Assert.False(h.LogText().Contains("hello from resource"));

                h.Manager.UnloadAll();

                Assert.False(h.Manager.IsLoaded("Alpha"));
                Assert.Empty(h.Manager.Loaded);
                Assert.Equal(0, h.Bus.CountSubscribers<TestPingEvent>());
                Assert.Equal(0L, h.Db.Scalar<long>("SELECT COUNT(*) FROM eco_resources WHERE unloaded_at_utc IS NULL"));
                Assert.Throws<ObjectDisposedException>(() => alpha.Core.Events.Publish(new TestPingEvent()));
                Assert.Throws<ObjectDisposedException>(() => alpha.Core.Events.Subscribe<TestPingEvent>(delegate { }));
                Assert.True(h.ResourceLogText("Alpha").Contains("[Alpha]"));
                Assert.True(h.LogText().Contains("Loaded resource 'Alpha' v2.1.0"));
            }
        }

        [Fact]
        public void Load_OnLoadException_IsIsolated_AndReleasesSubscriptions()
        {
            using (Harness h = new Harness())
            {
                var calls = new List<string>();
                Assert.False(h.Manager.Load(new ThrowingLoadResource(), null));
                RecordingResource healthy = new RecordingResource("Healthy", calls);
                Assert.True(h.Manager.Load(healthy, null));

                Assert.False(h.Manager.IsLoaded("BrokenLoad"));
                Assert.True(h.Manager.IsLoaded("Healthy"));
                Assert.Equal(1, h.Bus.CountSubscribers<TestPingEvent>());
                Assert.True(h.LogText().Contains("failed in OnLoad"));
                h.Bus.Publish(new TestPingEvent("still alive"));
                Assert.NotNull(healthy.LastPing);
                Assert.Equal("still alive", healthy.LastPing.Payload);
            }
        }

        [Fact]
        public void Tick_DisablesResourceAfterConsecutiveErrors_AndNotifies()
        {
            using (Harness h = new Harness(3))
            {
                var calls = new List<string>();
                PatternTickResource flaky = new PatternTickResource("Flaky", true);
                RecordingResource healthy = new RecordingResource("Healthy", calls);
                Assert.True(h.Manager.Load(flaky, null));
                Assert.True(h.Manager.Load(healthy, null));

                var disabledEvents = new List<ResourceDisabledEvent>();
                h.Bus.Subscribe<ResourceDisabledEvent>(delegate(ResourceDisabledEvent e) { disabledEvents.Add(e); });
                var notifications = new List<string>();
                h.Manager.ResourceDisabled += delegate(string message) { notifications.Add(message); };

                h.Manager.Tick();
                h.Manager.Tick();
                Assert.True(h.Manager.IsLoaded("Flaky"));
                Assert.Equal(0, flaky.UnloadCalls);
                Assert.Equal(2, healthy.TickCount);
                Assert.Empty(disabledEvents);

                h.Manager.Tick();
                Assert.False(h.Manager.IsLoaded("Flaky"));
                Assert.Equal(1, flaky.UnloadCalls);
                Assert.Equal(3, healthy.TickCount);
                Assert.Single(disabledEvents);
                Assert.Equal("Flaky", disabledEvents[0].ResourceName);
                Assert.Contains("consecutive errors", disabledEvents[0].Reason);
                Assert.Single(notifications);
                Assert.Contains("Flaky", notifications[0]);
                Assert.Equal(1, h.Bus.CountSubscribers<TestPingEvent>());

                h.Manager.Tick();
                Assert.Equal(3, flaky.TickCalls);
                Assert.Equal(4, healthy.TickCount);
                Assert.Single(disabledEvents);
                Assert.Equal(1L, h.Db.Scalar<long>("SELECT COUNT(*) FROM eco_resources WHERE resource_name = 'Flaky' AND unloaded_at_utc IS NOT NULL"));
                Assert.True(h.LogText().Contains("was disabled"));
            }
        }

        [Fact]
        public void Tick_ErrorCounterResetsAfterSuccessfulTick()
        {
            using (Harness h = new Harness(2))
            {
                PatternTickResource wave = new PatternTickResource("Wave", false, true);
                Assert.True(h.Manager.Load(wave, null));

                for (int i = 0; i < 6; i++) h.Manager.Tick();

                Assert.True(h.Manager.IsLoaded("Wave"));
                Assert.Equal(6, wave.TickCalls);
                Assert.Equal(0, wave.UnloadCalls);
            }
        }

        [Fact]
        public void UnloadAll_UnloadsInReverseOrder_AndIsIdempotent()
        {
            using (Harness h = new Harness())
            {
                var calls = new List<string>();
                Assert.True(h.Manager.Load(new RecordingResource("A", calls), null));
                Assert.True(h.Manager.Load(new RecordingResource("B", calls), null));
                Assert.True(h.Manager.Load(new RecordingResource("C", calls), null));

                calls.Clear();
                h.Manager.UnloadAll();
                Assert.Equal(new[] { "C:unload", "B:unload", "A:unload" }, calls.ToArray());

                h.Manager.UnloadAll();
                Assert.Equal(3, calls.Count);
                Assert.Equal(0, h.Bus.CountSubscribers<TestPingEvent>());
            }
        }
    }
}
