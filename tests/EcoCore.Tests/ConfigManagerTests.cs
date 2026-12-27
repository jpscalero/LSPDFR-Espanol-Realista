using System;
using System.Collections.Generic;
using System.IO;
using EcoCore.API;
using EcoCore.Config;
using EcoCore.Logging;
using EcoCore.Tests.TestHelpers;
using Xunit;

namespace EcoCore.Tests
{
    public class ConfigManagerTests
    {
        private static int _stamp;

        private static void WriteNewer(string path, string content)
        {
            File.WriteAllText(path, content);
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddSeconds(30 + _stamp++));
        }

        [Fact]
        public void Ini_ParsesCommentsDuplicateKeysAndMalformedLines()
        {
            IniFile ini = IniFile.Parse(
                "; comentario\n" +
                "[Core]\n" +
                "LogLevel = Debug ; comentario en linea\n" +
                "noequalsline\n" +
                "[Core]\n" +
                "LogLevel=Info\n" +
                "[Other]\n" +
                "A=1#noescomentario\n" +
                "B=2 # comentario\n");

            Assert.Equal("Info", ini.Get("Core", "LogLevel"));
            Assert.Equal("Info", ini.Get("core", "LOGLEVEL"));
            Assert.Equal("1#noescomentario", ini.Get("Other", "A"));
            Assert.Equal("2", ini.Get("Other", "B"));
            Assert.True(ini.ContainsSection("core"));
            Assert.False(ini.ContainsSection("Missing"));
            Assert.Null(ini.Get("Other", "Missing"));

            ini.Set("Other", "C", "3");
            IniFile roundTrip = IniFile.Parse(ini.ToText());
            Assert.Equal("3", roundTrip.Get("Other", "C"));
            Assert.Equal("Info", roundTrip.Get("Core", "LogLevel"));
        }

        [Fact]
        public void IniValidation_GlobalConfigValidatesTypesAndRanges()
        {
            using (TempDirectory temp = new TempDirectory())
            {
                string path = temp.Combine("ecocore.ini");
                File.WriteAllText(path,
                    "[Core]\n" +
                    "ConfigHotReload=yes\n" +
                    "LogToConsole=off\n" +
                    "ConfigPollIntervalMs=999999\n" +
                    "MaxConsecutiveErrors=abc\n" +
                    "Flag=maybe\n");
                TestLogger log = new TestLogger();
                GlobalConfig global = new GlobalConfig(path, log);

                Assert.True(global.GetBool("Core", "ConfigHotReload", false));
                Assert.False(global.GetBool("Core", "LogToConsole", true));
                Assert.False(global.GetBool("Core", "Flag", false));
                Assert.Equal(60000, global.GetInt("Core", "ConfigPollIntervalMs", 500, 50, 60000));
                Assert.Equal(3, global.GetInt("Core", "MaxConsecutiveErrors", 3));
                Assert.Equal(7, global.GetInt("Core", "Missing", 7));
                Assert.True(log.Contains("Invalid boolean in [Core] Flag='maybe'"));
                Assert.True(log.Contains("Invalid integer in [Core] MaxConsecutiveErrors='abc'"));
                Assert.True(log.Contains("Value out of range in [Core] ConfigPollIntervalMs=999999"));
            }
        }

        [Fact]
        public void IniValidation_KernelCorrectsInvalidCoreSettings_WithWarnings()
        {
            using (TempDirectory temp = new TempDirectory())
            {
                File.WriteAllText(Path.Combine(temp.Path, "ecocore.ini"),
                    "[Core]\n" +
                    "LogLevel=Trace\n" +
                    "DatabaseFile=\n" +
                    "ResourcesDirectory=CustomResources\n" +
                    "ConfigHotReload=maybe\n" +
                    "ConfigPollIntervalMs=5\n" +
                    "MaxConsecutiveErrors=0\n" +
                    "LogToConsole=off\n");

                using (EcoKernel kernel = new EcoKernel(new EcoKernelOptions { DataDirectory = temp.Path }))
                {
                    kernel.Start();
                    Assert.Equal(Path.Combine(temp.Path, "ecocore.db"), kernel.DatabasePath);
                    Assert.Equal(Path.Combine(temp.Path, "CustomResources"), kernel.ResourcesDirectory);
                    Assert.True(Directory.Exists(kernel.ResourcesDirectory));
                }

                string log = File.ReadAllText(Path.Combine(temp.Path, "logs", "ecocore.log"));
                Assert.Contains("Invalid value for [Core] LogLevel='Trace'", log);
                Assert.Contains("Invalid value for [Core] DatabaseFile='' (empty)", log);
                Assert.Contains("Invalid value for [Core] ConfigHotReload='maybe'", log);
                Assert.Contains("ConfigPollIntervalMs=5 (allowed 50..60000); using 50", log);
                Assert.Contains("MaxConsecutiveErrors=0 (allowed 1..100); using 1", log);
            }
        }

        [Fact]
        public void JsonValidation_TypeMismatchesRangesAndInvalidSyntax()
        {
            using (TempDirectory temp = new TempDirectory())
            {
                string path = temp.Combine("config.json");
                File.WriteAllText(path,
                    "{\n" +
                    "  \"enabled\": \"maybe\",\n" +
                    "  \"count\": \"12\",\n" +
                    "  \"ratio\": \"2.5\",\n" +
                    "  \"clamped\": 500,\n" +
                    "  \"port\": \"abc\",\n" +
                    "  \"text\": { \"nested\": true },\n" +
                    "  \"wrongSection\": [1, 2]\n" +
                    "}");
                TestLogger log = new TestLogger();
                ResourceConfig config = new ResourceConfig("Validate", path, log);

                Assert.False(config.GetBool("enabled", false));
                Assert.True(log.Contains("should be a boolean"));
                Assert.Equal(12, config.GetInt("count"));
                Assert.Equal(2.5d, config.GetDouble("ratio"));
                Assert.Equal(10, config.GetInt("clamped", 1, 0, 10));
                Assert.Equal(0, config.GetInt("port"));
                Assert.True(log.Contains("should be an integer"));
                Assert.Equal("fallback", config.GetString("text", "fallback"));
                Assert.True(log.Contains("should be a string"));
                Assert.Empty(config.GetSection("wrongSection"));
                Assert.True(log.Contains("should be an object"));

                // Invalid syntax: previous values are kept and LastError is set.
                File.WriteAllText(path, "{ \"count\": 99 ");
                Assert.False(config.Reload());
                Assert.Equal(12, config.GetInt("count"));
                Assert.NotNull(config.LastError);

                // Root must be an object.
                File.WriteAllText(path, "[1, 2, 3]");
                Assert.False(config.Reload());
                Assert.Contains("root JSON value must be an object", config.LastError);
                Assert.Equal(12, config.GetInt("count"));

                // Valid reload applies the new values.
                File.WriteAllText(path, "{ \"count\": 42, \"enabled\": true }");
                Assert.True(config.Reload());
                Assert.Equal(42, config.GetInt("count"));
                Assert.True(config.GetBool("enabled"));
                Assert.Null(config.LastError);
            }
        }

        [Fact]
        public void HotReload_PollReloadsValidConfig_RejectsInvalid_AndKeepsPreviousValues()
        {
            using (TempDirectory temp = new TempDirectory())
            using (EcoLogger logger = new EcoLogger(temp.Combine("logs"), "test.log", LogLevel.Debug))
            using (ConfigService service = new ConfigService(logger, true, 0))
            {
                string dir = temp.CreateSubdirectory("HotResource");
                string path = Path.Combine(dir, "config.json");
                WriteNewer(path, "{ \"probability\": 25, \"zone\": \"Del Perro\", \"agency\": \"LSPD\" }");
                ResourceConfig config = service.Register("HotResource", dir);

                var events = new List<string>();
                service.ConfigReloaded += delegate(string name, bool succeeded, string error)
                {
                    events.Add(name + ":" + succeeded + ":" + config.GetInt("probability") + ":" + (error ?? string.Empty));
                };

                service.Poll();
                Assert.Equal(25, config.GetInt("probability"));
                Assert.Empty(events);

                WriteNewer(path, "{ \"probability\": 80, \"zone\": \"Vinewood\", \"agency\": \"BCSO\" }");
                service.Poll();
                Assert.Equal(80, config.GetInt("probability"));
                Assert.Equal("Vinewood", config.GetString("zone"));
                Assert.Equal("BCSO", config.GetString("agency"));
                Assert.Single(events);
                Assert.Equal("HotResource:True:80:", events[0]);

                // No file change: no reload.
                service.Poll();
                service.Poll();
                Assert.Single(events);

                // Broken JSON keeps the previous values and reports the failure.
                WriteNewer(path, "{ invalid json");
                service.Poll();
                Assert.Equal(80, config.GetInt("probability"));
                Assert.Equal("Vinewood", config.GetString("zone"));
                Assert.Equal(2, events.Count);
                Assert.StartsWith("HotResource:False:80:", events[1]);
                Assert.NotNull(config.LastError);

                // Fixing the file reloads on the next poll.
                WriteNewer(path, "{ \"probability\": 55, \"zone\": \"Sandy Shores\", \"agency\": \"LSPD\" }");
                service.Poll();
                Assert.Equal(55, config.GetInt("probability"));
                Assert.Equal("Sandy Shores", config.GetString("zone"));
                Assert.Equal(3, events.Count);
                Assert.Null(config.LastError);

                // Manual reload also raises the same notification.
                Assert.True(service.ReloadNow("HotResource"));
                Assert.Equal(4, events.Count);
                Assert.False(service.ReloadNow("Unknown"));
            }
        }
    }
}
