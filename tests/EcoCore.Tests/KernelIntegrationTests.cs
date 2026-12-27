using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using EcoCore.API;
using EcoCore.API.Events;
using EcoCore.Config;
using EcoCore.Data;
using EcoCore.Tests.TestHelpers;
using Xunit;

namespace EcoCore.Tests
{
    public class KernelIntegrationTests
    {
        private static int _stamp;

        private static void WriteNewer(string path, string content)
        {
            File.WriteAllText(path, content);
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddSeconds(30 + _stamp++));
        }

        [Fact]
        public void Kernel_CreatesDefaults_WhenFilesAreMissing()
        {
            using (TempDirectory temp = new TempDirectory())
            {
                using (EcoKernel kernel = new EcoKernel(new EcoKernelOptions { DataDirectory = temp.Path }))
                {
                    kernel.Start();

                    Assert.True(kernel.IsStarted);
                    Assert.True(File.Exists(kernel.IniPath));
                    Assert.Equal(GlobalConfig.DefaultContent, File.ReadAllText(kernel.IniPath));
                    Assert.Equal(Path.Combine(temp.Path, "ecocore.db"), kernel.DatabasePath);
                    Assert.True(File.Exists(kernel.DatabasePath));
                    Assert.Equal(Path.Combine(temp.Path, "Resources"), kernel.ResourcesDirectory);
                    Assert.True(Directory.Exists(kernel.ResourcesDirectory));
                    Assert.Empty(kernel.Resources.Loaded);
                    Assert.Equal(0L, kernel.Database.Scalar<long>("SELECT COUNT(*) FROM eco_resources"));

                    kernel.Shutdown();
                    Assert.False(kernel.IsStarted);
                    kernel.Shutdown();
                }

                string log = File.ReadAllText(Path.Combine(temp.Path, "logs", "ecocore.log"));
                Assert.Contains("EcoCore started with 0 resource(s).", log);
                Assert.Contains("EcoCore stopped.", log);
            }
        }

        [Fact]
        public void Kernel_ValidatesAndCorrectsInvalidGlobalSettings_WithWarnings()
        {
            using (TempDirectory temp = new TempDirectory())
            {
                File.WriteAllText(Path.Combine(temp.Path, "ecocore.ini"),
                    "[Core]\n" +
                    "LogLevel=Verbose\n" +
                    "DatabaseFile=\n" +
                    "ResourcesDirectory=MyResources\n" +
                    "ConfigHotReload=maybe\n" +
                    "ConfigPollIntervalMs=5\n" +
                    "MaxConsecutiveErrors=abc\n" +
                    "LogToConsole=whatever\n");

                using (EcoKernel kernel = new EcoKernel(new EcoKernelOptions { DataDirectory = temp.Path }))
                {
                    kernel.Start();

                    Assert.Equal(Path.Combine(temp.Path, "ecocore.db"), kernel.DatabasePath);
                    Assert.Equal(Path.Combine(temp.Path, "MyResources"), kernel.ResourcesDirectory);
                    Assert.True(Directory.Exists(kernel.ResourcesDirectory));
                }

                string log = File.ReadAllText(Path.Combine(temp.Path, "logs", "ecocore.log"));
                Assert.Contains("Invalid value for [Core] LogLevel='Verbose'", log);
                Assert.Contains("Invalid value for [Core] DatabaseFile='' (empty)", log);
                Assert.Contains("Invalid value for [Core] ConfigHotReload='maybe'", log);
                Assert.Contains("ConfigPollIntervalMs=5 (allowed 50..60000); using 50", log);
                Assert.Contains("Invalid value for [Core] MaxConsecutiveErrors='abc'", log);
                Assert.Contains("Invalid value for [Core] LogToConsole='whatever'", log);
            }
        }

        [Fact]
        public void ExampleResources_CollaborateThroughEventsDatabaseAndHotReload()
        {
            using (TempDirectory temp = new TempDirectory())
            {
                string resourcesDir = Path.Combine(temp.Path, "Resources");
                string dispatchDir = Path.Combine(resourcesDir, "Dispatch");
                string statsDir = Path.Combine(resourcesDir, "PatrolStats");
                Directory.CreateDirectory(dispatchDir);
                Directory.CreateDirectory(statsDir);

                File.Copy(typeof(EcoCore.Resources.Dispatch.DispatchResource).Assembly.Location, Path.Combine(dispatchDir, "EcoCore.Resources.Dispatch.dll"));
                File.Copy(typeof(EcoCore.Resources.PatrolStats.PatrolStatsResource).Assembly.Location, Path.Combine(statsDir, "EcoCore.Resources.PatrolStats.dll"));

                string dispatchConfig = Path.Combine(dispatchDir, "config.json");
                string statsConfig = Path.Combine(statsDir, "config.json");
                WriteNewer(dispatchConfig,
                    "{ \"enabled\": true, \"minSecondsBetweenCalls\": 0, \"maxSecondsBetweenCalls\": 0, \"maxActiveCalls\": 1, \"autoCloseSeconds\": 60, " +
                    "\"callTemplates\": [ { \"title\": \"Test call\", \"description\": \"Unit test call\", \"priority\": \"Code 3\", \"location\": \"Test Street\" } ] }");
                WriteNewer(statsConfig, "{ \"recordWantedChanges\": true, \"highWantedThreshold\": 2, \"announceHighWanted\": true, \"maxWantedLogRows\": 500 }");

                var lifecycle = new List<string>();
                var calls = new List<CallCreatedEvent>();
                var configEvents = new List<ResourceConfigReloadedEvent>();

                using (EcoKernel kernel = new EcoKernel(new EcoKernelOptions { DataDirectory = temp.Path, ConfigPollIntervalMs = 0 }))
                {
                    kernel.Events.Subscribe<ResourceLoadedEvent>(delegate(ResourceLoadedEvent e) { lifecycle.Add("loaded:" + e.ResourceName); });
                    kernel.Events.Subscribe<CoreStartedEvent>(delegate { lifecycle.Add("started"); });
                    kernel.Events.Subscribe<CoreStoppingEvent>(delegate { lifecycle.Add("stopping"); });
                    kernel.Events.Subscribe<ResourceUnloadedEvent>(delegate(ResourceUnloadedEvent e) { lifecycle.Add("unloaded:" + e.ResourceName); });
                    kernel.Events.Subscribe<CallCreatedEvent>(delegate(CallCreatedEvent e) { calls.Add(e); });
                    kernel.Events.Subscribe<ResourceConfigReloadedEvent>(delegate(ResourceConfigReloadedEvent e) { configEvents.Add(e); });

                    kernel.Start();

                    Assert.Equal(new[] { "loaded:Dispatch", "loaded:PatrolStats", "started" }, lifecycle.ToArray());
                    Assert.Equal(2, kernel.Resources.Loaded.Count);
                    Assert.Equal("Dispatch", kernel.Resources.Loaded[0].ResourceName);
                    Assert.Equal("PatrolStats", kernel.Resources.Loaded[1].ResourceName);
                    Assert.Equal(2L, kernel.Database.Scalar<long>("SELECT COUNT(*) FROM eco_resources WHERE unloaded_at_utc IS NULL"));

                    // Nobody is on duty yet: no call is created.
                    kernel.Tick();
                    Assert.Empty(calls);

                    // Going on duty enables the Dispatch queue.
                    kernel.Events.Publish(new PlayerOnDutyChangedEvent(true) { Source = "Test" });
                    kernel.Tick();
                    Assert.Single(calls);
                    Assert.Equal(1L, calls[0].CallId);
                    Assert.Equal("Test call", calls[0].Title);
                    Assert.Equal("Dispatch", calls[0].Source);
                    Assert.Equal(1L, kernel.Database.Scalar<long>("SELECT COUNT(*) FROM dispatch_calls WHERE status = 'open'"));

                    List<EcoRow> statsRows = kernel.Database.Query("SELECT * FROM patrol_calls WHERE call_id = 1").ToList();
                    Assert.Single(statsRows);
                    Assert.Equal("Test call", statsRows[0].Get<string>("title"));
                    Assert.Equal("Code 3", statsRows[0].Get<string>("priority"));
                    Assert.True(statsRows[0].IsNull("closed_at_utc"));

                    // Another resource closes the call: both resources react to the same event.
                    kernel.Events.Publish(new CallClosedEvent(calls[0].CallId, "Resolved by unit 12", "TestUnit"));
                    EcoRow dispatchRow = kernel.Database.Query("SELECT * FROM dispatch_calls WHERE call_id = 1")[0];
                    Assert.Equal("closed", dispatchRow.Get<string>("status"));
                    Assert.Equal("Resolved by unit 12", dispatchRow.Get<string>("outcome"));
                    Assert.Equal("TestUnit", dispatchRow.Get<string>("closed_by"));
                    EcoRow statsRow = kernel.Database.Query("SELECT * FROM patrol_calls WHERE call_id = 1")[0];
                    Assert.Equal("Resolved by unit 12", statsRow.Get<string>("outcome"));
                    Assert.False(statsRow.IsNull("closed_at_utc"));

                    // The next tick creates a new call; going off duty cancels it automatically.
                    kernel.Tick();
                    Assert.Equal(2, calls.Count);
                    Assert.Equal(2L, calls[1].CallId);
                    kernel.Events.Publish(new PlayerOnDutyChangedEvent(false) { Source = "Test" });
                    Assert.Equal(1L, kernel.Database.Scalar<long>("SELECT COUNT(*) FROM dispatch_calls WHERE call_id = 2 AND status = 'closed' AND outcome = 'Cancelled (off duty)'"));

                    // Wanted level events are recorded by PatrolStats.
                    kernel.Events.Publish(new PlayerWantedLevelChangedEvent(1, 3) { Source = "Test" });
                    Assert.Equal(1L, kernel.Database.Scalar<long>("SELECT COUNT(*) FROM patrol_wanted_log WHERE previous_level = 1 AND current_level = 3"));

                    // Hot reload: disable Dispatch through config.json.
                    WriteNewer(dispatchConfig,
                        "{ \"enabled\": false, \"minSecondsBetweenCalls\": 0, \"maxSecondsBetweenCalls\": 0, \"maxActiveCalls\": 1, \"autoCloseSeconds\": 60, " +
                        "\"callTemplates\": [ { \"title\": \"Test call\", \"priority\": \"Code 3\", \"location\": \"Test Street\" } ] }");
                    Assert.True(kernel.Configs.ReloadNow("Dispatch"));
                    kernel.Tick();
                    Assert.Single(configEvents);
                    Assert.True(configEvents[0].Succeeded);
                    Assert.Equal("Dispatch", configEvents[0].ResourceName);

                    kernel.Events.Publish(new PlayerOnDutyChangedEvent(true) { Source = "Test" });
                    kernel.Tick();
                    Assert.Equal(2, calls.Count);

                    // An invalid config.json is rejected and the previous values are kept.
                    WriteNewer(dispatchConfig, "{ this is not valid json");
                    Assert.False(kernel.Configs.ReloadNow("Dispatch"));
                    kernel.Tick();
                    Assert.Equal(2, configEvents.Count);
                    Assert.False(configEvents[1].Succeeded);
                    Assert.False(string.IsNullOrEmpty(configEvents[1].Error));
                    kernel.Events.Publish(new PlayerOnDutyChangedEvent(true) { Source = "Test" });
                    kernel.Tick();
                    Assert.Equal(2, calls.Count);

                    // Fixing the file reloads it live with the new template.
                    WriteNewer(dispatchConfig,
                        "{ \"enabled\": true, \"minSecondsBetweenCalls\": 0, \"maxSecondsBetweenCalls\": 0, \"maxActiveCalls\": 1, \"autoCloseSeconds\": 60, " +
                        "\"callTemplates\": [ { \"title\": \"Hot call\", \"priority\": \"Code 2\", \"location\": \"Reload Avenue\" } ] }");
                    Assert.True(kernel.Configs.ReloadNow("Dispatch"));
                    kernel.Tick();
                    Assert.Equal(3, configEvents.Count);
                    Assert.True(configEvents[2].Succeeded);

                    kernel.Events.Publish(new PlayerOnDutyChangedEvent(true) { Source = "Test" });
                    kernel.Tick();
                    Assert.Equal(3, calls.Count);
                    Assert.Equal("Hot call", calls[2].Title);
                    Assert.Equal("Code 2", calls[2].Priority);

                    // maxActiveCalls = 1 is reached, so no extra call is created on following ticks.
                    kernel.Tick();
                    kernel.Tick();
                    Assert.Equal(3, calls.Count);

                    kernel.Shutdown();
                    Assert.False(kernel.IsStarted);
                }

                Assert.Equal(new[] { "loaded:Dispatch", "loaded:PatrolStats", "started", "stopping", "unloaded:PatrolStats", "unloaded:Dispatch" }, lifecycle.ToArray());

                using (SqliteDatabase check = new SqliteDatabase(Path.Combine(temp.Path, "ecocore.db")))
                {
                    Assert.Equal(0L, check.Scalar<long>("SELECT COUNT(*) FROM eco_resources WHERE unloaded_at_utc IS NULL"));
                    Assert.Equal(2L, check.Scalar<long>("SELECT COUNT(*) FROM eco_resources"));
                    Assert.Equal(1L, check.Scalar<long>("SELECT COUNT(*) FROM dispatch_calls WHERE call_id = 3 AND status = 'open'"));
                }

                string log = File.ReadAllText(Path.Combine(temp.Path, "logs", "ecocore.log"));
                string dispatchLog = File.ReadAllText(Path.Combine(temp.Path, "logs", "Dispatch.log"));
                Assert.Contains("Call #1 created", dispatchLog);
                Assert.Contains("Call #1 closed by TestUnit", dispatchLog);
                Assert.Contains("Configuration reloaded for resource 'Dispatch'", log);
                Assert.Contains("EcoCore stopped.", log);
            }
        }
    }
}
