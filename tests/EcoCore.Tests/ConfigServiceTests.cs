using System;
using System.Collections.Generic;
using System.IO;
using EcoCore.Config;
using EcoCore.Logging;
using EcoCore.Tests.TestHelpers;
using Xunit;

namespace EcoCore.Tests
{
    public class ConfigServiceTests
    {
        private static int _stamp;

        private static void WriteNewer(string path, string content)
        {
            File.WriteAllText(path, content);
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddSeconds(30 + _stamp++));
        }

        [Fact]
        public void Register_CreatesMissingConfigFromDefaultOrEmpty()
        {
            using (TempDirectory temp = new TempDirectory())
            using (EcoLogger logger = new EcoLogger(temp.Combine("logs"), "test.log", EcoCore.API.LogLevel.Debug))
            using (ConfigService service = new ConfigService(logger, true, 0))
            {
                string dirA = temp.CreateSubdirectory("A");
                File.WriteAllText(Path.Combine(dirA, "config.default.json"), "{ \"value\": 10 }");
                ResourceConfig a = service.Register("Alpha", dirA);
                Assert.True(File.Exists(Path.Combine(dirA, "config.json")));
                Assert.Equal(10, a.GetInt("value"));

                string dirB = temp.CreateSubdirectory("B");
                ResourceConfig b = service.Register("Beta", dirB);
                Assert.True(File.Exists(Path.Combine(dirB, "config.json")));
                Assert.Equal(0, b.GetInt("value"));

                Assert.Same(a, service.Register("Alpha", dirA));
                Assert.Equal(5, service.Register("Memory", null).GetInt("x", 5));
            }
        }

        [Fact]
        public void Poll_ReloadsChangedFile_RaisesEvents_AndIgnoresInvalidContent()
        {
            using (TempDirectory temp = new TempDirectory())
            using (EcoLogger logger = new EcoLogger(temp.Combine("logs"), "test.log", EcoCore.API.LogLevel.Debug))
            using (ConfigService service = new ConfigService(logger, true, 0))
            {
                string dir = temp.CreateSubdirectory("Gamma");
                string path = Path.Combine(dir, "config.json");
                WriteNewer(path, "{ \"value\": 1 }");
                ResourceConfig config = service.Register("Gamma", dir);

                var events = new List<string>();
                service.ConfigReloaded += delegate(string name, bool success, string error) { events.Add(name + ":" + success + ":" + (error ?? string.Empty)); };

                service.Poll();
                Assert.Empty(events);

                WriteNewer(path, "{ \"value\": 2 }");
                service.Poll();
                Assert.Equal(2, config.GetInt("value"));
                Assert.Single(events);
                Assert.Equal("Gamma:True:", events[0]);

                // A poll with no file changes must not reload again (late watcher notifications included).
                service.Poll();
                service.Poll();
                Assert.Single(events);

                WriteNewer(path, "{ invalid json");
                service.Poll();
                Assert.Equal(2, config.GetInt("value"));
                Assert.Equal(2, events.Count);
                Assert.Equal("Gamma:False:", events[1].Substring(0, "Gamma:False:".Length));
                Assert.NotNull(config.LastError);

                WriteNewer(path, "{ \"value\": 3 }");
                service.Poll();
                Assert.Equal(3, config.GetInt("value"));
                Assert.Equal(3, events.Count);
                Assert.StartsWith("Gamma:True:", events[2]);

                Assert.True(service.ReloadNow("Gamma"));
                Assert.Equal(4, events.Count);
                Assert.False(service.ReloadNow("Unknown"));

                service.Unregister("Gamma");
                WriteNewer(path, "{ \"value\": 99 }");
                service.Poll();
                Assert.Equal(4, events.Count);
                Assert.Equal(3, config.GetInt("value"));
            }
        }
    }
}
