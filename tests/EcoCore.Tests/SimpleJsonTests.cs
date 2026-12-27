using System.Collections.Generic;
using EcoCore.Config;
using Xunit;

namespace EcoCore.Tests
{
    public class SimpleJsonTests
    {
        [Fact]
        public void Parse_ReadsNestedDocument_WithCommentsAndTrailingCommas()
        {
            string json = @"{
  // line comment
  ""name"": ""EcoCore"",
  ""count"": 42,
  ""ratio"": 1.5,
  ""enabled"": true,
  ""none"": null,
  ""items"": [1, ""two"", { ""nested"": ""yes"" },],
  /* block comment */
}";

            Dictionary<string, object> root = Assert.IsType<Dictionary<string, object>>(SimpleJson.Parse(json));

            Assert.Equal("EcoCore", root["name"]);
            Assert.Equal("EcoCore", root["NAME"]);
            Assert.Equal(42L, root["count"]);
            Assert.Equal(1.5d, root["ratio"]);
            Assert.Equal(true, root["enabled"]);
            Assert.Null(root["none"]);

            List<object> items = Assert.IsType<List<object>>(root["items"]);
            Assert.Equal(3, items.Count);
            Assert.Equal(1L, items[0]);
            Assert.Equal("two", items[1]);
            Dictionary<string, object> nested = Assert.IsType<Dictionary<string, object>>(items[2]);
            Assert.Equal("yes", nested["nested"]);
        }

        [Fact]
        public void Parse_DecodesStringEscapes()
        {
            object parsed = SimpleJson.Parse("\"line\\nquote\\\"slash\\\\tab\\tunicode\\u0041\"");
            Assert.Equal("line\nquote\"slash\\tab\tunicodeA", parsed);
        }

        [Fact]
        public void Parse_InvalidDocuments_ThrowWithPosition()
        {
            JsonParseException error = Assert.Throws<JsonParseException>(() => SimpleJson.Parse("{ \"a\": }"));
            Assert.True(error.Position > 0);
            Assert.Throws<JsonParseException>(() => SimpleJson.Parse("{"));
            Assert.Throws<JsonParseException>(() => SimpleJson.Parse(""));
            Assert.Throws<JsonParseException>(() => SimpleJson.Parse("{ \"a\": 1 } trailing"));
            Assert.Throws<JsonParseException>(() => SimpleJson.Parse("/* unterminated"));
        }

        [Fact]
        public void Serialize_RoundTripsSupportedValues()
        {
            var document = new Dictionary<string, object>
            {
                { "name", "Line\n\"quoted\"" },
                { "count", 7L },
                { "ratio", 0.25d },
                { "enabled", false },
                { "none", null },
                { "items", new List<object> { 1L, "two", true } },
                { "child", new Dictionary<string, object> { { "key", "value" } } }
            };

            string text = SimpleJson.Serialize(document, true);
            Dictionary<string, object> parsed = Assert.IsType<Dictionary<string, object>>(SimpleJson.Parse(text));

            Assert.Equal(document["name"], parsed["name"]);
            Assert.Equal(7L, parsed["count"]);
            Assert.Equal(0.25d, parsed["ratio"]);
            Assert.Equal(false, parsed["enabled"]);
            Assert.Null(parsed["none"]);
            List<object> items = Assert.IsType<List<object>>(parsed["items"]);
            Assert.Equal(3, items.Count);
            Dictionary<string, object> child = Assert.IsType<Dictionary<string, object>>(parsed["child"]);
            Assert.Equal("value", child["key"]);

            string compact = SimpleJson.Serialize(new Dictionary<string, object> { { "a", 1L } }, false);
            Assert.Equal("{\"a\":1}", compact);
        }
    }
}
