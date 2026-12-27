using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace EcoCore.Config
{
    /// <summary>Error raised when a JSON document is malformed.</summary>
    public sealed class JsonParseException : Exception
    {
        public JsonParseException(string message, int position) : base(message + " (position " + position + ")")
        {
            Position = position;
        }

        public int Position { get; private set; }
    }

    /// <summary>
    /// Small dependency-free JSON reader/writer. Objects become case-insensitive
    /// Dictionary&lt;string, object&gt;, arrays become List&lt;object&gt;, integers become long and
    /// decimals become double. Line and block comments are accepted while reading.
    /// </summary>
    public static class SimpleJson
    {
        public static object Parse(string json)
        {
            if (json == null) throw new ArgumentNullException("json");
            return new Parser(json).ParseDocument();
        }

        public static string Serialize(object value, bool indented = true)
        {
            StringBuilder builder = new StringBuilder();
            WriteValue(builder, value, indented, 0);
            return builder.ToString();
        }

        private static void WriteValue(StringBuilder builder, object value, bool indented, int depth)
        {
            if (value == null)
            {
                builder.Append("null");
                return;
            }

            string text = value as string;
            if (text != null)
            {
                WriteString(builder, text);
                return;
            }

            if (value is bool)
            {
                builder.Append(((bool)value) ? "true" : "false");
                return;
            }

            if (value is double)
            {
                double d = (double)value;
                if (double.IsNaN(d) || double.IsInfinity(d)) builder.Append("null");
                else builder.Append(d.ToString("R", CultureInfo.InvariantCulture));
                return;
            }

            if (value is float)
            {
                float f = (float)value;
                if (float.IsNaN(f) || float.IsInfinity(f)) builder.Append("null");
                else builder.Append(f.ToString("R", CultureInfo.InvariantCulture));
                return;
            }

            if (value is decimal)
            {
                builder.Append(((decimal)value).ToString(CultureInfo.InvariantCulture));
                return;
            }

            IDictionary<string, object> genericDictionary = value as IDictionary<string, object>;
            if (genericDictionary != null)
            {
                WriteObject(builder, genericDictionary, indented, depth);
                return;
            }

            IDictionary dictionary = value as IDictionary;
            if (dictionary != null)
            {
                var copy = new List<KeyValuePair<string, object>>();
                foreach (DictionaryEntry entry in dictionary)
                    copy.Add(new KeyValuePair<string, object>(Convert.ToString(entry.Key, CultureInfo.InvariantCulture), entry.Value));
                WriteObject(builder, copy, indented, depth);
                return;
            }

            IEnumerable sequence = value as IEnumerable;
            if (sequence != null)
            {
                WriteArray(builder, sequence, indented, depth);
                return;
            }

            if (value is long || value is int || value is short || value is byte || value is uint || value is ulong || value is ushort || value is sbyte)
            {
                builder.Append(Convert.ToString(value, CultureInfo.InvariantCulture));
                return;
            }

            IFormattable formattable = value as IFormattable;
            if (formattable != null)
            {
                builder.Append(formattable.ToString(null, CultureInfo.InvariantCulture));
                return;
            }

            WriteString(builder, value.ToString());
        }

        private static void WriteObject(StringBuilder builder, IEnumerable<KeyValuePair<string, object>> entries, bool indented, int depth)
        {
            builder.Append('{');
            bool first = true;
            foreach (KeyValuePair<string, object> entry in entries)
            {
                if (!first) builder.Append(',');
                first = false;
                if (indented) NewLine(builder, depth + 1);
                WriteString(builder, entry.Key ?? string.Empty);
                builder.Append(indented ? ": " : ":");
                WriteValue(builder, entry.Value, indented, depth + 1);
            }
            if (indented && !first) NewLine(builder, depth);
            builder.Append('}');
        }

        private static void WriteArray(StringBuilder builder, IEnumerable items, bool indented, int depth)
        {
            builder.Append('[');
            bool first = true;
            foreach (object item in items)
            {
                if (!first) builder.Append(',');
                first = false;
                if (indented) NewLine(builder, depth + 1);
                WriteValue(builder, item, indented, depth + 1);
            }
            if (indented && !first) NewLine(builder, depth);
            builder.Append(']');
        }

        private static void NewLine(StringBuilder builder, int depth)
        {
            builder.Append('\n');
            builder.Append(' ', depth * 2);
        }

        private static void WriteString(StringBuilder builder, string text)
        {
            builder.Append('"');
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                switch (c)
                {
                    case '"': builder.Append("\\\""); break;
                    case '\\': builder.Append("\\\\"); break;
                    case '\b': builder.Append("\\b"); break;
                    case '\f': builder.Append("\\f"); break;
                    case '\n': builder.Append("\\n"); break;
                    case '\r': builder.Append("\\r"); break;
                    case '\t': builder.Append("\\t"); break;
                    default:
                        if (c < 0x20) builder.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else builder.Append(c);
                        break;
                }
            }
            builder.Append('"');
        }

        private sealed class Parser
        {
            private readonly string _text;
            private int _pos;

            public Parser(string text)
            {
                _text = text;
            }

            public object ParseDocument()
            {
                SkipTrivia();
                if (_pos >= _text.Length) throw Error("The JSON document is empty.");
                object value = ParseValue();
                SkipTrivia();
                if (_pos < _text.Length) throw Error("Unexpected character '" + _text[_pos] + "' after the JSON value.");
                return value;
            }

            private object ParseValue()
            {
                SkipTrivia();
                if (_pos >= _text.Length) throw Error("Unexpected end of JSON input.");

                char c = _text[_pos];
                switch (c)
                {
                    case '{': return ParseObject();
                    case '[': return ParseArray();
                    case '"': return ParseString();
                    case 't': ExpectLiteral("true"); return true;
                    case 'f': ExpectLiteral("false"); return false;
                    case 'n': ExpectLiteral("null"); return null;
                    default:
                        if (c == '-' || (c >= '0' && c <= '9')) return ParseNumber();
                        throw Error("Unexpected character '" + c + "'.");
                }
            }

            private Dictionary<string, object> ParseObject()
            {
                var result = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                _pos++; // {
                SkipTrivia();
                if (Peek() == '}') { _pos++; return result; }

                while (true)
                {
                    SkipTrivia();
                    if (Peek() != '"') throw Error("Expected a property name in double quotes.");
                    string key = ParseString();
                    SkipTrivia();
                    if (Peek() != ':') throw Error("Expected ':' after property name '" + key + "'.");
                    _pos++;
                    result[key] = ParseValue();
                    SkipTrivia();
                    char next = Peek();
                    if (next == ',')
                    {
                        _pos++;
                        SkipTrivia();
                        if (Peek() == '}') { _pos++; return result; }
                        continue;
                    }
                    if (next == '}') { _pos++; return result; }
                    throw Error("Expected ',' or '}' in object.");
                }
            }

            private List<object> ParseArray()
            {
                var result = new List<object>();
                _pos++; // [
                SkipTrivia();
                if (Peek() == ']') { _pos++; return result; }

                while (true)
                {
                    result.Add(ParseValue());
                    SkipTrivia();
                    char next = Peek();
                    if (next == ',')
                    {
                        _pos++;
                        SkipTrivia();
                        if (Peek() == ']') { _pos++; return result; }
                        continue;
                    }
                    if (next == ']') { _pos++; return result; }
                    throw Error("Expected ',' or ']' in array.");
                }
            }

            private string ParseString()
            {
                _pos++; // opening quote
                var builder = new StringBuilder();
                while (true)
                {
                    if (_pos >= _text.Length) throw Error("Unterminated string.");
                    char c = _text[_pos++];
                    if (c == '"') return builder.ToString();
                    if (c == '\\')
                    {
                        if (_pos >= _text.Length) throw Error("Unterminated escape sequence.");
                        char escape = _text[_pos++];
                        switch (escape)
                        {
                            case '"': builder.Append('"'); break;
                            case '\\': builder.Append('\\'); break;
                            case '/': builder.Append('/'); break;
                            case 'b': builder.Append('\b'); break;
                            case 'f': builder.Append('\f'); break;
                            case 'n': builder.Append('\n'); break;
                            case 'r': builder.Append('\r'); break;
                            case 't': builder.Append('\t'); break;
                            case 'u':
                                if (_pos + 4 > _text.Length) throw Error("Incomplete unicode escape.");
                                int code;
                                if (!int.TryParse(_text.Substring(_pos, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code))
                                    throw Error("Invalid unicode escape.");
                                builder.Append((char)code);
                                _pos += 4;
                                break;
                            default: throw Error("Invalid escape sequence '\\" + escape + "'.");
                        }
                    }
                    else if (c < 0x20)
                    {
                        throw Error("Control character in string.");
                    }
                    else
                    {
                        builder.Append(c);
                    }
                }
            }

            private object ParseNumber()
            {
                int start = _pos;
                if (Peek() == '-') _pos++;
                while (IsDigit(Peek())) _pos++;

                bool isFloat = false;
                if (Peek() == '.')
                {
                    isFloat = true;
                    _pos++;
                    if (!IsDigit(Peek())) throw Error("Invalid number.");
                    while (IsDigit(Peek())) _pos++;
                }
                if (Peek() == 'e' || Peek() == 'E')
                {
                    isFloat = true;
                    _pos++;
                    if (Peek() == '+' || Peek() == '-') _pos++;
                    if (!IsDigit(Peek())) throw Error("Invalid number.");
                    while (IsDigit(Peek())) _pos++;
                }

                string token = _text.Substring(start, _pos - start);
                if (!isFloat)
                {
                    long integer;
                    if (long.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out integer)) return integer;
                }
                double number;
                if (double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out number)) return number;
                throw Error("Invalid number '" + token + "'.");
            }

            private void ExpectLiteral(string literal)
            {
                if (_pos + literal.Length > _text.Length || string.CompareOrdinal(_text, _pos, literal, 0, literal.Length) != 0)
                    throw Error("Expected '" + literal + "'.");
                _pos += literal.Length;
            }

            private void SkipTrivia()
            {
                while (_pos < _text.Length)
                {
                    char c = _text[_pos];
                    if (char.IsWhiteSpace(c) || c == '\uFEFF')
                    {
                        _pos++;
                        continue;
                    }
                    if (c == '/' && _pos + 1 < _text.Length)
                    {
                        char next = _text[_pos + 1];
                        if (next == '/')
                        {
                            _pos += 2;
                            while (_pos < _text.Length && _text[_pos] != '\n') _pos++;
                            continue;
                        }
                        if (next == '*')
                        {
                            _pos += 2;
                            while (_pos + 1 < _text.Length && !(_text[_pos] == '*' && _text[_pos + 1] == '/')) _pos++;
                            if (_pos + 1 >= _text.Length) throw Error("Unterminated block comment.");
                            _pos += 2;
                            continue;
                        }
                    }
                    break;
                }
            }

            private char Peek()
            {
                return _pos < _text.Length ? _text[_pos] : '\0';
            }

            private static bool IsDigit(char c)
            {
                return c >= '0' && c <= '9';
            }

            private JsonParseException Error(string message)
            {
                return new JsonParseException(message, _pos);
            }
        }
    }
}
