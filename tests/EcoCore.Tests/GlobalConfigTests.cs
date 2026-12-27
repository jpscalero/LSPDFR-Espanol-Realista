using System.IO;
using EcoCore.Config;
using EcoCore.Tests.TestHelpers;
using Xunit;

namespace EcoCore.Tests
{
    public class GlobalConfigTests
    {
        [Fact]
        public void Constructor_CreatesDefaultFile_WhenMissing()
        {
            using (TempDirectory temp = new TempDirectory())
            {
                string path = temp.Combine("ecocore.ini");
                TestLogger log = new TestLogger();

                GlobalConfig config = new GlobalConfig(path, log);

                Assert.True(File.Exists(path));
                Assert.Equal(GlobalConfig.DefaultContent, File.ReadAllText(path));
                Assert.Equal(path, config.FilePath);
                Assert.Equal("Info", config.GetString("Core", "LogLevel"));
                Assert.Equal(500, config.GetInt("Core", "ConfigPollIntervalMs", 0, 50, 60000));
                Assert.True(config.GetBool("Core", "ConfigHotReload", false));
                Assert.True(log.Contains("Created default global configuration"));
            }
        }

        [Fact]
        public void InvalidValues_FallBackToDefaults_WithWarnings()
        {
            using (TempDirectory temp = new TempDirectory())
            {
                string path = temp.Combine("ecocore.ini");
                File.WriteAllText(path, "[Core]\nConfigHotReload=maybe\nConfigPollIntervalMs=abc\nMaxConsecutiveErrors=0\n");
                TestLogger log = new TestLogger();

                GlobalConfig config = new GlobalConfig(path, log);

                Assert.True(config.GetBool("Core", "ConfigHotReload", true));
                Assert.True(log.Contains("Invalid boolean"));
                Assert.Equal(500, config.GetInt("Core", "ConfigPollIntervalMs", 500, 50, 60000));
                Assert.True(log.Contains("Invalid integer"));
                Assert.Equal(1, config.GetInt("Core", "MaxConsecutiveErrors", 5, 1, 100));
                Assert.True(log.Contains("clamped to 1"));
            }
        }

        [Fact]
        public void Reload_RereadsFile_AndRaisesEvent()
        {
            using (TempDirectory temp = new TempDirectory())
            {
                string path = temp.Combine("ecocore.ini");
                File.WriteAllText(path, "[Core]\nLogLevel=Info\n");
                GlobalConfig config = new GlobalConfig(path, new TestLogger());
                int reloads = 0;
                config.Reloaded += delegate { reloads++; };

                File.WriteAllText(path, "[Core]\nLogLevel=Debug\n");
                config.Reload();

                Assert.Equal(1, reloads);
                Assert.Equal("Debug", config.GetString("Core", "LogLevel"));
            }
        }

        [Theory]
        [InlineData("true", true)]
        [InlineData("TRUE", true)]
        [InlineData("1", true)]
        [InlineData("yes", true)]
        [InlineData("on", true)]
        [InlineData("false", false)]
        [InlineData("0", false)]
        [InlineData("no", false)]
        [InlineData("off", false)]
        public void TryParseBool_AcceptsCommonForms(string text, bool expected)
        {
            bool value;
            Assert.True(GlobalConfig.TryParseBool(text, out value));
            Assert.Equal(expected, value);
        }

        [Fact]
        public void TryParseBool_RejectsOtherText()
        {
            bool value;
            Assert.False(GlobalConfig.TryParseBool("maybe", out value));
            Assert.False(GlobalConfig.TryParseBool(null, out value));
        }
    }
}
