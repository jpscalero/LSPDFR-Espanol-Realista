using System.IO;
using System.Linq;
using EcoCore.Config;
using EcoCore.Tests.TestHelpers;
using Xunit;

namespace EcoCore.Tests
{
    public class IniFileTests
    {
        [Fact]
        public void Parse_ReadsSectionsKeysAndComments()
        {
            string text =
                "; leading comment\n" +
                "# another comment\n" +
                "[Core]\n" +
                "LogLevel = Debug ; inline comment\n" +
                "Name=Hello # trailing comment\n" +
                "Path=C:\\a\\b\n" +
                "Empty=\n" +
                "\n" +
                "[Other]\n" +
                "Flag=1\n" +
                "Extra=value;not-a-comment\n";

            IniFile ini = IniFile.Parse(text);

            Assert.Equal("Debug", ini.Get("core", "loglevel"));
            Assert.Equal("Hello", ini.Get("Core", "Name"));
            Assert.Equal("C:\\a\\b", ini.Get("Core", "Path"));
            Assert.Equal("", ini.Get("Core", "Empty"));
            Assert.Equal("1", ini.Get("Other", "Flag"));
            Assert.Equal("value;not-a-comment", ini.Get("Other", "Extra"));
            Assert.Null(ini.Get("Other", "Missing"));
            Assert.Equal("fallback", ini.Get("Missing", "key", "fallback"));
            Assert.True(ini.ContainsSection("core"));
            Assert.False(ini.ContainsSection("Nope"));
            Assert.Equal(new[] { "Core", "Other" }, ini.Sections.ToArray());
        }

        [Fact]
        public void Parse_DuplicateKeys_LastValueWins()
        {
            IniFile ini = IniFile.Parse("[A]\nk=1\nk=2\n");
            Assert.Equal("2", ini.Get("A", "k"));
        }

        [Fact]
        public void Load_MissingFile_ReturnsEmptyDocument()
        {
            using (TempDirectory temp = new TempDirectory())
            {
                IniFile ini = IniFile.Load(temp.Combine("missing.ini"));
                Assert.Empty(ini.Sections.ToArray());
                Assert.Null(ini.Get("Core", "LogLevel"));
            }
        }

        [Fact]
        public void Save_WritesAtomically_AndRoundTrips()
        {
            using (TempDirectory temp = new TempDirectory())
            {
                string path = temp.Combine("nested", "settings.ini");
                IniFile ini = new IniFile();
                ini.Set("Core", "A", "1");
                ini.Set("Core", "B", "two words");
                ini.Set("Other", "C", "3");

                ini.Save(path);

                Assert.True(File.Exists(path));
                Assert.False(File.Exists(path + ".tmp"));
                IniFile loaded = IniFile.Load(path);
                Assert.Equal("1", loaded.Get("Core", "A"));
                Assert.Equal("two words", loaded.Get("Core", "B"));
                Assert.Equal("3", loaded.Get("Other", "C"));
                Assert.Equal(new[] { "Core", "Other" }, loaded.Sections.ToArray());

                loaded.Set("Core", "A", "updated");
                loaded.Save(path);
                Assert.Equal("updated", IniFile.Load(path).Get("Core", "A"));
                Assert.False(File.Exists(path + ".tmp"));
            }
        }
    }
}
