using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using EcoCore.API;
using EcoCore.Config;
using EcoCore.Tests.TestHelpers;
using Xunit;

namespace EcoCore.Tests
{
    public class ResourceConfigTests
    {
        [Fact]
        public void TypedGetters_SupportDottedPathsRootKeysListsAndClamping()
        {
            using (TempDirectory temp = new TempDirectory())
            {
                string path = temp.Combine("config.json");
                File.WriteAllText(path,
                    "{\n" +
                    "  \"enabled\": true,\n" +
                    "  \"name\": \"Unit 7\",\n" +
                    "  \"count\": 12,\n" +
                    "  \"ratio\": 2.5,\n" +
                    "  \"tags\": [\"a\", \"b\", 3],\n" +
                    "  \"single\": \"one\",\n" +
                    "  \"dispatch\": { \"interval\": 30, \"priority\": \"Code 3\" },\n" +
                    "  \"templates\": [ { \"title\": \"T1\" }, { \"title\": \"T2\", \"extra\": 5 } ]\n" +
                    "}");
                TestLogger log = new TestLogger();

                ResourceConfig config = new ResourceConfig("Alpha", path, log);

                Assert.Equal("Alpha", config.ResourceName);
                Assert.Equal(Path.GetFullPath(path), config.FilePath);
                Assert.True(config.LastLoadedAt > DateTimeOffset.MinValue);
                Assert.Null(config.LastError);

                Assert.True(config.Has("enabled"));
                Assert.False(config.Has("missing"));
                Assert.True(config.GetBool("enabled"));
                Assert.Equal("Unit 7", config.GetString("name"));
                Assert.Equal(12, config.GetInt("count"));
                Assert.Equal(2.5d, config.GetDouble("ratio"));
                Assert.Equal(30, config.GetInt("dispatch.interval"));
                Assert.Equal("Code 3", config.GetString("DISPATCH.priority"));

                Assert.Equal(10, config.GetInt("dispatch.interval", 99, 1, 10));
                Assert.Equal(3, config.GetInt("dispatch.interval", 99, 1, 3));
                Assert.Equal(3.0, config.GetDouble("dispatch.interval", 0, 0, 3));
                Assert.Equal(5, config.GetInt("missing", 5));
                Assert.Equal(7, config.GetInt("dispatch.priority", 7));
                Assert.True(log.Contains("should be an integer"));
                Assert.Equal("fallback", config.GetString("missing", "fallback"));
                Assert.Equal(12, EcoConvert.To<int>(config.GetRaw("count")));

                Assert.Equal(new[] { "a", "b", "3" }, config.GetStringList("tags").ToArray());
                Assert.Equal(new[] { "one" }, config.GetStringList("single").ToArray());
                Assert.Empty(config.GetStringList("missing"));

                IReadOnlyDictionary<string, object> section = config.GetSection("dispatch");
                Assert.Equal(30L, section["interval"]);
                Assert.Empty(config.GetSection("missing"));

                IReadOnlyList<IReadOnlyDictionary<string, object>> templates = config.GetObjectList("templates");
                Assert.Equal(2, templates.Count);
                Assert.Equal("T1", templates[0]["title"]);
                Assert.Equal(5L, templates[1]["extra"]);
                Assert.Empty(config.GetObjectList("missing"));
            }
        }

        [Fact]
        public void Reload_AppliesNewValues_AndRaisesSucceededEvent()
        {
            using (TempDirectory temp = new TempDirectory())
            {
                string path = temp.Combine("config.json");
                File.WriteAllText(path, "{ \"value\": 1 }");
                ResourceConfig config = new ResourceConfig("Alpha", path, new TestLogger());
                var events = new List<ConfigReloadedEventArgs>();
                config.Reloaded += delegate(object sender, ConfigReloadedEventArgs e) { events.Add(e); };

                File.WriteAllText(path, "{ \"value\": 2 }");
                bool succeeded = config.Reload();

                Assert.True(succeeded);
                Assert.Equal(2, config.GetInt("value"));
                Assert.Single(events);
                Assert.True(events[0].Succeeded);
                Assert.Null(events[0].Error);
                Assert.Equal("Alpha", events[0].ResourceName);
                Assert.Null(config.LastError);
            }
        }

        [Fact]
        public void Reload_InvalidJson_KeepsPreviousValues_AndReportsError()
        {
            using (TempDirectory temp = new TempDirectory())
            {
                string path = temp.Combine("config.json");
                File.WriteAllText(path, "{ \"value\": 1 }");
                TestLogger log = new TestLogger();
                ResourceConfig config = new ResourceConfig("Alpha", path, log);
                var events = new List<ConfigReloadedEventArgs>();
                config.Reloaded += delegate(object sender, ConfigReloadedEventArgs e) { events.Add(e); };

                File.WriteAllText(path, "{ this is not json");
                bool succeeded = config.Reload();

                Assert.False(succeeded);
                Assert.Equal(1, config.GetInt("value"));
                Assert.NotNull(config.LastError);
                Assert.Single(events);
                Assert.False(events[0].Succeeded);
                Assert.False(string.IsNullOrEmpty(events[0].Error));
                Assert.True(log.Contains("Could not load configuration"));
            }
        }

        [Fact]
        public void Reload_RootMustBeAnObject()
        {
            using (TempDirectory temp = new TempDirectory())
            {
                string path = temp.Combine("config.json");
                File.WriteAllText(path, "[1, 2, 3]");
                TestLogger log = new TestLogger();

                ResourceConfig config = new ResourceConfig("Alpha", path, log);

                Assert.Equal(DateTimeOffset.MinValue, config.LastLoadedAt);
                Assert.NotNull(config.LastError);
                Assert.Equal("d", config.GetString("anything", "d"));
                Assert.True(log.Contains("root JSON value must be an object"));
            }
        }

        [Fact]
        public void Reload_MissingFile_FailsKeepsValues_AndRecoversWhenRecreated()
        {
            using (TempDirectory temp = new TempDirectory())
            {
                string path = temp.Combine("config.json");
                File.WriteAllText(path, "{ \"value\": 5 }");
                ResourceConfig config = new ResourceConfig("Alpha", path, new TestLogger());

                File.Delete(path);
                Assert.False(config.Reload());
                Assert.Equal(5, config.GetInt("value"));

                File.WriteAllText(path, "{ \"value\": 6 }");
                Assert.True(config.Reload());
                Assert.Equal(6, config.GetInt("value"));
            }
        }

        [Fact]
        public void MissingFileAtConstruction_UsesDefaults()
        {
            using (TempDirectory temp = new TempDirectory())
            {
                TestLogger log = new TestLogger();
                ResourceConfig config = new ResourceConfig("Ghost", temp.Combine("nope.json"), log);

                Assert.Equal(DateTimeOffset.MinValue, config.LastLoadedAt);
                Assert.Equal(3, config.GetInt("x", 3));
                Assert.True(log.Contains("Could not load configuration"));
            }
        }

        [Fact]
        public void NullPath_IsInMemoryConfiguration()
        {
            ResourceConfig config = new ResourceConfig("Memory", null, new TestLogger());

            Assert.Null(config.FilePath);
            Assert.False(config.Reload());
            Assert.NotNull(config.LastError);
            Assert.Equal(3, config.GetInt("x", 3));
            Assert.Equal("d", config.GetString("x", "d"));
            Assert.False(config.GetBool("x", false));
        }
    }
}
