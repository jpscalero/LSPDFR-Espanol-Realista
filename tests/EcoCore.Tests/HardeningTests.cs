using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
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
    /// <summary>Public test resource used to verify schema validation through the kernel.</summary>
    public sealed class SchemaGuardedResource : IEcoResource
    {
        public string ResourceName { get { return "SchemaGuarded"; } }
        public Version Version { get { return new Version(1, 0); } }

        public void OnLoad(IEcoCore core)
        {
            ResourceConfig config = core.Config as ResourceConfig;
            if (config != null)
            {
                config.Schema = new ConfigSchema().RequireInt("port", 1, 65535);
            }
            core.Log.Info("SchemaGuarded ready.");
        }

        public void OnUnload()
        {
        }

        public void OnTick()
        {
        }
    }

    public class HardeningTests
    {
        private sealed class SlowBudgetResource : IEcoResource
        {
            private readonly int _sleepMs;

            public SlowBudgetResource(int sleepMs)
            {
                _sleepMs = sleepMs;
            }

            public string ResourceName { get { return "SlowBudget"; } }
            public Version Version { get { return new Version(1, 0); } }
            public void OnLoad(IEcoCore core) { }
            public void OnUnload() { }

            public void OnTick()
            {
                Thread.Sleep(_sleepMs);
            }
        }

        private sealed class Harness : IDisposable
        {
            public readonly TempDirectory Temp = new TempDirectory();
            public readonly LogManager Logs;
            public readonly EventBus Bus;
            public readonly SqliteDatabase Db;
            public readonly ConfigService Configs;
            public readonly GlobalConfig Global;
            public readonly ResourceManager Manager;

            public Harness(int maxErrors = 5, double tickBudgetMs = 2.0, bool degradeSlowResources = false)
            {
                Logs = new LogManager(Temp.Combine("logs"), "test.log", LogLevel.Debug);
                Bus = new EventBus(delegate(IEcoEvent evt, Exception ex) { Logs.Core.Error("event handler failed", ex); });
                Db = new SqliteDatabase(Temp.Combine("ecocore.db"));
                Db.ExecuteScript(TestPaths.ReadFrameworkSchema());
                Configs = new ConfigService(Logs.Core, true, 0);
                Global = new GlobalConfig(Temp.Combine("ecocore.ini"), new TestLogger());
                Manager = new ResourceManager(Temp.Path, Temp.Combine("Resources"), Bus, Db, Configs, Global, Logs, maxErrors, tickBudgetMs, degradeSlowResources);
            }

            public string CoreLog()
            {
                return ReadLog("test.log");
            }

            public string ResourceLog(string resourceName)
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
        public void Kernel_Shutdown_CreatesBackup_AndRotatesToMaxBackups()
        {
            using (TempDirectory temp = new TempDirectory())
            {
                File.WriteAllText(Path.Combine(temp.Path, "ecocore.ini"),
                    "[Core]\n" +
                    "BackupOnShutdown=true\n" +
                    "MaxBackups=3\n");

                string backupDir = Path.Combine(temp.Path, "backups");
                Directory.CreateDirectory(backupDir);
                for (int i = 1; i <= 5; i++)
                {
                    string old = Path.Combine(backupDir, "old" + i + ".db");
                    File.WriteAllText(old, "old backup " + i);
                    File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddMinutes(-10 * i));
                }

                using (EcoKernel kernel = new EcoKernel(new EcoKernelOptions { DataDirectory = temp.Path }))
                {
                    kernel.Start();
                    kernel.DatabaseManager.SetValue("persist", "value");
                    kernel.Shutdown();
                }

                string[] files = Directory.GetFiles(backupDir, "*.db");
                Assert.Equal(3, files.Length);
                Assert.DoesNotContain(Path.Combine(backupDir, "old3.db"), files);
                Assert.DoesNotContain(Path.Combine(backupDir, "old4.db"), files);
                Assert.DoesNotContain(Path.Combine(backupDir, "old5.db"), files);
                Assert.Contains(Path.Combine(backupDir, "old1.db"), files);
                Assert.Contains(Path.Combine(backupDir, "old2.db"), files);

                string created = files.Single(f => !Path.GetFileName(f).StartsWith("old", StringComparison.Ordinal));
                Assert.True(File.Exists(created));
                using (SqliteDatabase check = new SqliteDatabase(created))
                {
                    Assert.Equal(1L, check.Scalar<long>("SELECT COUNT(*) FROM eco_kv WHERE key = 'persist' AND value = 'value'"));
                }

                string log = File.ReadAllText(Path.Combine(temp.Path, "logs", "ecocore.log"));
                Assert.Contains("Database backup created:", log);
                Assert.Contains(Path.GetFileName(created), log);
            }
        }

        [Fact]
        public void DispatchAndPatrolStats_UnsubscribeConfigReloaded_OnUnload()
        {
            using (Harness h = new Harness())
            {
                string dispatchDir = h.Temp.CreateSubdirectory("Resources/Dispatch");
                string patrolDir = h.Temp.CreateSubdirectory("Resources/PatrolStats");

                ResourceConfig dispatchConfig = h.Configs.Register("Dispatch", dispatchDir);
                Assert.Equal(1, CountReloadedSubscribers(dispatchConfig));
                Assert.True(h.Manager.Load(new EcoCore.Resources.Dispatch.DispatchResource(), dispatchDir));
                Assert.Equal(2, CountReloadedSubscribers(dispatchConfig));

                ResourceConfig patrolConfig = h.Configs.Register("PatrolStats", patrolDir);
                Assert.Equal(1, CountReloadedSubscribers(patrolConfig));
                Assert.True(h.Manager.Load(new EcoCore.Resources.PatrolStats.PatrolStatsResource(), patrolDir));
                Assert.Equal(2, CountReloadedSubscribers(patrolConfig));

                h.Manager.UnloadAll();

                Assert.Equal(1, CountReloadedSubscribers(dispatchConfig));
                Assert.Equal(1, CountReloadedSubscribers(patrolConfig));

                // Reloading after unload must not reach the unloaded resource handlers.
                Assert.True(dispatchConfig.Reload());
                Assert.True(patrolConfig.Reload());
                Assert.DoesNotContain("configuration applied", h.CoreLog());
                Assert.DoesNotContain("configuration applied", h.ResourceLog("Dispatch"));
                Assert.DoesNotContain("configuration applied", h.ResourceLog("PatrolStats"));
            }
        }

        [Fact]
        public void ResourceManager_TickBudget_IncrementsOverBudget_LogsWarning_AndKeepsResourceActive()
        {
            using (Harness h = new Harness(5, 0.5, false))
            {
                Assert.True(h.Manager.Load(new SlowBudgetResource(10), null));

                h.Manager.Tick();
                h.Manager.Tick();
                h.Manager.Tick();

                ResourceStatistics stats = h.Manager.GetStatistics().Single();
                Assert.Equal(3L, stats.TickCount);
                Assert.Equal(3L, stats.OverBudgetCount);
                Assert.Equal(0L, stats.ErrorCount);
                Assert.True(h.Manager.IsLoaded("SlowBudget"));

                string log = h.CoreLog();
                Assert.Contains("above the tick budget", log);
                Assert.Equal(1, CountOccurrences(log, "above the tick budget"));
            }
        }

        [Fact]
        public void ResourceManager_DegradeSlowResources_SkipsOneTickAfterConsecutiveOverBudget()
        {
            using (Harness h = new Harness(5, 0.5, true))
            {
                Assert.True(h.Manager.Load(new SlowBudgetResource(5), null));

                h.Manager.Tick();
                h.Manager.Tick();
                h.Manager.Tick();
                h.Manager.Tick();

                ResourceStatistics stats = h.Manager.GetStatistics().Single();
                Assert.Equal(3L, stats.TickCount);
                Assert.Equal(3L, stats.OverBudgetCount);
                Assert.True(h.Manager.IsLoaded("SlowBudget"));
            }
        }

        [Fact]
        public void LogManager_CreatesPerResourceLogs_SharesConfig_AndClosesWritersOnDispose()
        {
            using (TempDirectory temp = new TempDirectory())
            {
                var console = new List<string>();
                string resourceLogPath = Path.Combine(temp.Path, "logs", "Dispatch.log");
                EcoLogger dispatchLog;

                using (LogManager logs = new LogManager(temp.Combine("logs"), "ecocore.log", LogLevel.Info, delegate(string line) { console.Add(line); }))
                {
                    logs.Core.Info("core message");
                    dispatchLog = logs.GetResourceLogger("Dispatch");
                    dispatchLog.Info("dispatch info");
                    Assert.Same(dispatchLog, logs.GetResourceLogger("dispatch"));
                    Assert.Equal(resourceLogPath, dispatchLog.LogFilePath);
                    Assert.True(File.Exists(resourceLogPath));
                    Assert.DoesNotContain("dispatch info", ReadShared(Path.Combine(temp.Path, "logs", "ecocore.log")));

                    // Shared configuration: new level and console sink apply to existing resource loggers.
                    logs.Configure(LogLevel.Warn, delegate(string line) { console.Add("SINK:" + line); });
                    dispatchLog.Info("filtered info");
                    dispatchLog.Warn("dispatch warning");
                    string resourceText = ReadShared(resourceLogPath);
                    Assert.DoesNotContain("filtered info", resourceText);
                    Assert.Contains("dispatch warning", resourceText);

                    bool sawSinkLine = false;
                    for (int i = 0; i < console.Count; i++)
                    {
                        if (console[i].StartsWith("SINK:", StringComparison.Ordinal) && console[i].Contains("dispatch warning")) sawSinkLine = true;
                    }
                    Assert.True(sawSinkLine);
                    Assert.Contains("core message", ReadShared(Path.Combine(temp.Path, "logs", "ecocore.log")));

                    // Names with invalid file name characters are sanitized.
                    EcoLogger bad = logs.GetResourceLogger("Bad:Name?*");
                    Assert.Equal("Bad_Name__.log", Path.GetFileName(bad.LogFilePath));
                    bad.Warn("sanitized");
                    Assert.True(File.Exists(Path.Combine(temp.Path, "logs", "Bad_Name__.log")));
                }

                // Writers are released on Dispose: exclusive open succeeds and disposed loggers ignore writes.
                dispatchLog.Warn("after dispose");
                Assert.DoesNotContain("after dispose", File.ReadAllText(resourceLogPath));
                using (new FileStream(resourceLogPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                }
            }
        }

        [Fact]
        public void ResourceConfig_SchemaValidation_KeepsPreviousValues_AndSetsLastError()
        {
            using (TempDirectory temp = new TempDirectory())
            {
                string path = temp.Combine("config.json");
                File.WriteAllText(path, "{\"port\": 8080, \"name\": \"ok\", \"tags\": [\"a\"], \"nested\": {\"flag\": true}, \"ratio\": 1.5, \"debug\": false}");
                ConfigSchema schema = new ConfigSchema()
                    .RequireInt("port", 1, 65535)
                    .RequireString("name")
                    .RequireArray("tags")
                    .RequireObject("nested")
                    .RequireDouble("ratio", 0.0, 10.0)
                    .OptionalBool("debug");

                TestLogger log = new TestLogger();
                ResourceConfig config = new ResourceConfig("Alpha", path, log, schema);
                var events = new List<ConfigReloadedEventArgs>();
                config.Reloaded += delegate(object sender, ConfigReloadedEventArgs e) { events.Add(e); };

                Assert.Null(config.LastError);
                Assert.Equal(8080, config.GetInt("port"));
                Assert.Equal("ok", config.GetString("name"));

                // Missing required key keeps the previous values and reports the key.
                File.WriteAllText(path, "{\"name\": \"ok\", \"tags\": [\"a\"], \"nested\": {\"flag\": true}, \"ratio\": 1.5}");
                Assert.False(config.Reload());
                Assert.Equal(8080, config.GetInt("port"));
                Assert.NotNull(config.LastError);
                Assert.Contains("port", config.LastError);
                Assert.Single(events);
                Assert.False(events[0].Succeeded);
                Assert.Contains("port", events[0].Error);

                // Wrong type keeps the previous values.
                File.WriteAllText(path, "{\"port\": \"not-a-number\", \"name\": \"ok\", \"tags\": [\"a\"], \"nested\": {\"flag\": true}, \"ratio\": 1.5}");
                Assert.False(config.Reload());
                Assert.Equal(8080, config.GetInt("port"));
                Assert.Contains("port", config.LastError);
                Assert.Equal(2, events.Count);
                Assert.False(events[1].Succeeded);

                // Out-of-range number keeps the previous values.
                File.WriteAllText(path, "{\"port\": 70000, \"name\": \"ok\", \"tags\": [\"a\"], \"nested\": {\"flag\": true}, \"ratio\": 1.5}");
                Assert.False(config.Reload());
                Assert.Equal(8080, config.GetInt("port"));
                Assert.Contains("port", config.LastError);

                // Wrong array and object types are rejected.
                File.WriteAllText(path, "{\"port\": 8081, \"name\": \"ok\", \"tags\": \"a\", \"nested\": [], \"ratio\": 1.5}");
                Assert.False(config.Reload());
                Assert.Contains("tags", config.LastError);

                File.WriteAllText(path, "{\"port\": 8081, \"name\": \"ok\", \"tags\": [\"a\"], \"nested\": [], \"ratio\": 1.5}");
                Assert.False(config.Reload());
                Assert.Contains("nested", config.LastError);

                // A valid file applies the new values and clears LastError.
                File.WriteAllText(path, "{\"port\": 9090, \"name\": \"new\", \"tags\": [], \"nested\": {}, \"ratio\": 2.5, \"debug\": true}");
                Assert.True(config.Reload());
                Assert.Equal(9090, config.GetInt("port"));
                Assert.Equal("new", config.GetString("name"));
                Assert.True(config.GetBool("debug"));
                Assert.Null(config.LastError);
                Assert.True(events[events.Count - 1].Succeeded);
            }
        }

        [Fact]
        public void Kernel_PublishesResourceConfigReloadedEvent_WhenSchemaValidationFails()
        {
            using (TempDirectory temp = new TempDirectory())
            {
                File.WriteAllText(Path.Combine(temp.Path, "ecocore.ini"), "[Core]\nBackupOnShutdown=false\n");
                string resourceDir = temp.CreateSubdirectory("Resources/SchemaGuarded");
                File.Copy(typeof(SchemaGuardedResource).Assembly.Location, Path.Combine(resourceDir, "EcoCore.Tests.dll"));
                string configPath = Path.Combine(resourceDir, "config.json");
                File.WriteAllText(configPath, "{ \"port\": 80 }");

                var events = new List<ResourceConfigReloadedEvent>();
                using (EcoKernel kernel = new EcoKernel(new EcoKernelOptions { DataDirectory = temp.Path }))
                {
                    kernel.Events.Subscribe<ResourceConfigReloadedEvent>(delegate(ResourceConfigReloadedEvent e) { events.Add(e); });
                    kernel.Start();
                    Assert.True(kernel.Resources.IsLoaded("SchemaGuarded"));

                    File.WriteAllText(configPath, "{ \"port\": \"bad\" }");
                    Assert.False(kernel.Configs.ReloadNow("SchemaGuarded"));

                    Assert.Single(events);
                    Assert.False(events[0].Succeeded);
                    Assert.Equal("SchemaGuarded", events[0].ResourceName);
                    Assert.Contains("port", events[0].Error);
                }
            }
        }

        [Fact]
        public void ResourceManager_LoadAll_SkipsInvalidAssemblyAndAssembliesWithoutPublicResource()
        {
            using (Harness h = new Harness())
            {
                string badDir = h.Temp.CreateSubdirectory("Resources/Bad");
                File.WriteAllText(Path.Combine(badDir, "broken.dll"), "this is not a PE assembly");

                string emptyDir = h.Temp.CreateSubdirectory("Resources/Empty");
                File.Copy(typeof(IEcoResource).Assembly.Location, Path.Combine(emptyDir, "EcoCore.API.dll"));

                string goodDir = h.Temp.CreateSubdirectory("Resources/PatrolStats");
                File.Copy(typeof(EcoCore.Resources.PatrolStats.PatrolStatsResource).Assembly.Location, Path.Combine(goodDir, "EcoCore.Resources.PatrolStats.dll"));

                int loaded = h.Manager.LoadAll();

                Assert.Equal(1, loaded);
                Assert.True(h.Manager.IsLoaded("PatrolStats"));
                Assert.Equal(1, h.Manager.Loaded.Count);
                Assert.Contains("Skipped native or invalid assembly", h.CoreLog());
            }
        }

        [Fact]
        public void ConfigService_TransientIoError_KeepsPreviousValues_AndRetriesOnNextPoll()
        {
            using (TempDirectory temp = new TempDirectory())
            using (LogManager logs = new LogManager(temp.Combine("logs"), "test.log", LogLevel.Debug))
            using (ConfigService service = new ConfigService(logs.Core, true, 0))
            {
                string dir = temp.CreateSubdirectory("Locked");
                string path = Path.Combine(dir, "config.json");
                File.WriteAllText(path, "{ \"value\": 1 }");
                ResourceConfig config = service.Register("Locked", dir);
                Assert.Equal(1, config.GetInt("value"));

                var events = new List<string>();
                service.ConfigReloaded += delegate(string name, bool succeeded, string error) { events.Add(name + ":" + succeeded); };

                // New content, then hold the file without sharing so reads fail with a transient IOException.
                File.WriteAllText(path, "{ \"value\": 2 }");
                File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddSeconds(30));
                using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    service.Poll();
                    Assert.Equal(1, config.GetInt("value"));
                    Assert.False(string.IsNullOrEmpty(config.LastError));
                    Assert.Contains("Locked:False", events);
                }

                // Lock released: the next Poll retries and applies the new value.
                service.Poll();
                Assert.Equal(2, config.GetInt("value"));
                Assert.Null(config.LastError);
                Assert.Equal("Locked:True", events[events.Count - 1]);
            }
        }

        private static string ReadShared(string path)
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var reader = new StreamReader(stream))
            {
                return reader.ReadToEnd();
            }
        }

        private static int CountReloadedSubscribers(ResourceConfig config)
        {
            FieldInfo field = typeof(ResourceConfig).GetField("Reloaded", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(field);
            Delegate handler = field.GetValue(config) as Delegate;
            return handler == null ? 0 : handler.GetInvocationList().Length;
        }

        private static int CountOccurrences(string text, string value)
        {
            int count = 0;
            int index = 0;
            while ((index = text.IndexOf(value, index, StringComparison.Ordinal)) >= 0)
            {
                count++;
                index += value.Length;
            }
            return count;
        }
    }
}
