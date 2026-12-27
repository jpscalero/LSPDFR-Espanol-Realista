using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;

namespace EcoCore.API
{
    /// <summary>Small dependency-free JSON reader/writer used by EcoSystem content files and web endpoints.</summary>
    public static class EcoJson
    {
        public static object Parse(string json)
        {
            if (json == null) throw new ArgumentNullException("json");
            int index = 0;
            object value = ParseValue(json, ref index);
            SkipWhite(json, ref index);
            if (index < json.Length) throw new FormatException("Unexpected JSON content at position " + index + ".");
            return value;
        }

        public static bool TryParse(string json, out object value)
        {
            try { value = Parse(json); return true; }
            catch { value = null; return false; }
        }

        public static Dictionary<string, object> ParseObject(string json)
        {
            return AsObject(Parse(json));
        }

        public static Dictionary<string, object> AsObject(object value)
        {
            Dictionary<string, object> obj = value as Dictionary<string, object>;
            return obj ?? new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        }

        public static List<object> AsArray(object value)
        {
            return value as List<object> ?? new List<object>();
        }

        public static string GetString(IDictionary<string, object> obj, string key, string fallback = "")
        {
            object value;
            if (obj == null || !obj.TryGetValue(key, out value) || value == null) return fallback;
            return Convert.ToString(value, CultureInfo.InvariantCulture);
        }

        public static int GetInt(IDictionary<string, object> obj, string key, int fallback = 0)
        {
            object value;
            if (obj == null || !obj.TryGetValue(key, out value) || value == null) return fallback;
            try
            {
                if (value is long) return (int)(long)value;
                if (value is double) return (int)(double)value;
                int parsed;
                if (int.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed)) return parsed;
            }
            catch { }
            return fallback;
        }

        public static double GetDouble(IDictionary<string, object> obj, string key, double fallback = 0d)
        {
            object value;
            if (obj == null || !obj.TryGetValue(key, out value) || value == null) return fallback;
            try
            {
                if (value is long) return (double)(long)value;
                if (value is double) return (double)value;
                double parsed;
                if (double.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)) return parsed;
            }
            catch { }
            return fallback;
        }

        public static bool GetBool(IDictionary<string, object> obj, string key, bool fallback = false)
        {
            object value;
            if (obj == null || !obj.TryGetValue(key, out value) || value == null) return fallback;
            if (value is bool) return (bool)value;
            string text = Convert.ToString(value, CultureInfo.InvariantCulture);
            bool parsed;
            if (bool.TryParse(text, out parsed)) return parsed;
            if (text == "1") return true;
            if (text == "0") return false;
            return fallback;
        }

        public static string Serialize(object value, bool indented = false)
        {
            StringBuilder sb = new StringBuilder();
            WriteValue(sb, value, indented, 0);
            return sb.ToString();
        }

        private static void WriteValue(StringBuilder sb, object value, bool indented, int depth)
        {
            if (value == null) { sb.Append("null"); return; }
            string text = value as string;
            if (text != null) { WriteString(sb, text); return; }
            if (value is bool) { sb.Append((bool)value ? "true" : "false"); return; }
            if (value is int || value is long || value is short || value is byte) { sb.Append(Convert.ToString(value, CultureInfo.InvariantCulture)); return; }
            if (value is float || value is double || value is decimal)
            {
                double number = Convert.ToDouble(value, CultureInfo.InvariantCulture);
                if (double.IsNaN(number) || double.IsInfinity(number)) sb.Append("0");
                else sb.Append(number.ToString("R", CultureInfo.InvariantCulture));
                return;
            }
            IDictionary<string, object> dict = value as IDictionary<string, object>;
            if (dict != null)
            {
                sb.Append('{');
                bool first = true;
                foreach (KeyValuePair<string, object> pair in dict)
                {
                    if (!first) sb.Append(',');
                    first = false;
                    if (indented) { sb.Append('\n'); sb.Append(' ', (depth + 1) * 2); }
                    WriteString(sb, pair.Key);
                    sb.Append(indented ? ": " : ":");
                    WriteValue(sb, pair.Value, indented, depth + 1);
                }
                if (indented && !first) { sb.Append('\n'); sb.Append(' ', depth * 2); }
                sb.Append('}');
                return;
            }
            IDictionary nonGeneric = value as IDictionary;
            if (nonGeneric != null)
            {
                Dictionary<string, object> converted = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                foreach (DictionaryEntry entry in nonGeneric) converted[Convert.ToString(entry.Key, CultureInfo.InvariantCulture)] = entry.Value;
                WriteValue(sb, converted, indented, depth);
                return;
            }
            IEnumerable enumerable = value as IEnumerable;
            if (enumerable != null)
            {
                sb.Append('[');
                bool first = true;
                foreach (object item in enumerable)
                {
                    if (!first) sb.Append(',');
                    first = false;
                    if (indented) { sb.Append('\n'); sb.Append(' ', (depth + 1) * 2); }
                    WriteValue(sb, item, indented, depth + 1);
                }
                if (indented && !first) { sb.Append('\n'); sb.Append(' ', depth * 2); }
                sb.Append(']');
                return;
            }
            WriteString(sb, Convert.ToString(value, CultureInfo.InvariantCulture));
        }

        private static void WriteString(StringBuilder sb, string text)
        {
            sb.Append('"');
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 32) sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }

        private static void SkipWhite(string json, ref int index)
        {
            while (index < json.Length)
            {
                char c = json[index];
                if (char.IsWhiteSpace(c)) { index++; continue; }
                break;
            }
        }

        private static object ParseValue(string json, ref int index)
        {
            SkipWhite(json, ref index);
            if (index >= json.Length) throw new FormatException("Unexpected end of JSON.");
            char c = json[index];
            if (c == '{') return ParseObjectValue(json, ref index);
            if (c == '[') return ParseArrayValue(json, ref index);
            if (c == '"') return ParseStringValue(json, ref index);
            if (c == 't') { Expect(json, ref index, "true"); return true; }
            if (c == 'f') { Expect(json, ref index, "false"); return false; }
            if (c == 'n') { Expect(json, ref index, "null"); return null; }
            return ParseNumberValue(json, ref index);
        }

        private static Dictionary<string, object> ParseObjectValue(string json, ref int index)
        {
            Dictionary<string, object> result = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            index++;
            SkipWhite(json, ref index);
            if (index < json.Length && json[index] == '}') { index++; return result; }
            while (true)
            {
                SkipWhite(json, ref index);
                if (index >= json.Length || json[index] != '"') throw new FormatException("Expected property name at position " + index + ".");
                string key = ParseStringValue(json, ref index);
                SkipWhite(json, ref index);
                if (index >= json.Length || json[index] != ':') throw new FormatException("Expected ':' at position " + index + ".");
                index++;
                object value = ParseValue(json, ref index);
                result[key] = value;
                SkipWhite(json, ref index);
                if (index >= json.Length) throw new FormatException("Unexpected end of JSON object.");
                if (json[index] == ',') { index++; continue; }
                if (json[index] == '}') { index++; return result; }
                throw new FormatException("Expected ',' or '}' at position " + index + ".");
            }
        }

        private static List<object> ParseArrayValue(string json, ref int index)
        {
            List<object> result = new List<object>();
            index++;
            SkipWhite(json, ref index);
            if (index < json.Length && json[index] == ']') { index++; return result; }
            while (true)
            {
                result.Add(ParseValue(json, ref index));
                SkipWhite(json, ref index);
                if (index >= json.Length) throw new FormatException("Unexpected end of JSON array.");
                if (json[index] == ',') { index++; continue; }
                if (json[index] == ']') { index++; return result; }
                throw new FormatException("Expected ',' or ']' at position " + index + ".");
            }
        }

        private static string ParseStringValue(string json, ref int index)
        {
            StringBuilder sb = new StringBuilder();
            index++;
            while (index < json.Length)
            {
                char c = json[index++];
                if (c == '"') return sb.ToString();
                if (c == '\\')
                {
                    if (index >= json.Length) break;
                    char esc = json[index++];
                    switch (esc)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u':
                            if (index + 4 <= json.Length)
                            {
                                int code;
                                if (int.TryParse(json.Substring(index, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code))
                                {
                                    sb.Append((char)code);
                                    index += 4;
                                    break;
                                }
                            }
                            throw new FormatException("Invalid unicode escape.");
                        default: throw new FormatException("Invalid escape sequence.");
                    }
                    continue;
                }
                sb.Append(c);
            }
            throw new FormatException("Unterminated JSON string.");
        }

        private static object ParseNumberValue(string json, ref int index)
        {
            int start = index;
            while (index < json.Length)
            {
                char c = json[index];
                if ((c >= '0' && c <= '9') || c == '-' || c == '+' || c == '.' || c == 'e' || c == 'E') index++;
                else break;
            }
            if (start == index) throw new FormatException("Unexpected character at position " + index + ".");
            string token = json.Substring(start, index - start);
            if (token.IndexOfAny(new[] { '.', 'e', 'E' }) >= 0)
            {
                double d;
                if (!double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) throw new FormatException("Invalid number '" + token + "'.");
                return d;
            }
            long l;
            if (!long.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out l)) throw new FormatException("Invalid integer '" + token + "'.");
            return l;
        }

        private static void Expect(string json, ref int index, string token)
        {
            if (index + token.Length > json.Length || string.CompareOrdinal(json, index, token, 0, token.Length) != 0)
                throw new FormatException("Invalid JSON token at position " + index + ".");
            index += token.Length;
        }
    }

    /// <summary>Loads JSON content from the resource folder first (hot-editable), then from embedded resources.</summary>
    public static class EcoContent
    {
        public static object LoadJson(Assembly assembly, string resourceDirectory, string relativePath, string embeddedResourceName)
        {
            try
            {
                if (!string.IsNullOrEmpty(resourceDirectory))
                {
                    string diskPath = Path.Combine(resourceDirectory, relativePath.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar));
                    if (File.Exists(diskPath))
                    {
                        object parsed;
                        if (EcoJson.TryParse(File.ReadAllText(diskPath, Encoding.UTF8), out parsed)) return parsed;
                    }
                }
            }
            catch { }

            try
            {
                if (assembly != null && !string.IsNullOrEmpty(embeddedResourceName))
                {
                    using (Stream stream = assembly.GetManifestResourceStream(embeddedResourceName))
                    {
                        if (stream != null)
                        {
                            using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
                            {
                                object parsed;
                                if (EcoJson.TryParse(reader.ReadToEnd(), out parsed)) return parsed;
                            }
                        }
                    }
                }
            }
            catch { }
            return null;
        }
    }

    /// <summary>Configurationurable keyboard bindings. "None" disables the key.</summary>
    [Flags]
    public enum EcoKey
    {
        None = 0,
        F1 = 1, F2 = 2, F3 = 3, F4 = 4, F5 = 5, F6 = 6, F7 = 7, F8 = 8, F9 = 9, F10 = 10, F11 = 11, F12 = 12,
        D0 = 0x30, D1 = 0x31, D2 = 0x32, D3 = 0x33, D4 = 0x34, D5 = 0x35, D6 = 0x36, D7 = 0x37, D8 = 0x38, D9 = 0x39,
        A = 0x41, B = 0x42, C = 0x43, D = 0x44, E = 0x45, F = 0x46, G = 0x47, H = 0x48, I = 0x49, J = 0x4A, K = 0x4B, L = 0x4C, M = 0x4D,
        N = 0x4E, O = 0x4F, P = 0x50, Q = 0x51, R = 0x52, S = 0x53, T = 0x54, U = 0x55, V = 0x56, W = 0x57, X = 0x58, Y = 0x59, Z = 0x5A,
        Ctrl = 0x1000, Shift = 0x2000, Alt = 0x4000
    }

    public static class EcoKeys
    {
        /// <summary>Returns the base key without modifier flags (1..12 for F-keys or ASCII for A-Z / 0-9).</summary>
        public static int BaseKey(EcoKey key) { return ((int)key) & 0xFF; }

        /// <summary>Returns the modifier flags (EcoKey.Ctrl, Shift, Alt) of a binding.</summary>
        public static int Modifiers(EcoKey key) { return ((int)key) & 0xF000; }

        public static EcoKey Parse(string value, EcoKey fallback = EcoKey.None)
        {
            if (string.IsNullOrWhiteSpace(value)) return fallback;
            string text = value.Trim();
            if (string.Equals(text, "None", StringComparison.OrdinalIgnoreCase)) return EcoKey.None;
            string[] parts = text.Split('+');
            int modifiers = 0;
            for (int i = 0; i < parts.Length - 1; i++)
            {
                string mod = parts[i].Trim();
                if (string.Equals(mod, "Ctrl", StringComparison.OrdinalIgnoreCase) || string.Equals(mod, "Control", StringComparison.OrdinalIgnoreCase)) modifiers |= (int)EcoKey.Ctrl;
                else if (string.Equals(mod, "Shift", StringComparison.OrdinalIgnoreCase)) modifiers |= (int)EcoKey.Shift;
                else if (string.Equals(mod, "Alt", StringComparison.OrdinalIgnoreCase)) modifiers |= (int)EcoKey.Alt;
                else return fallback;
            }
            string baseText = parts[parts.Length - 1].Trim();
            EcoKey key;
            if (Enum.TryParse<EcoKey>(baseText, true, out key) && Enum.IsDefined(typeof(EcoKey), key) && key != EcoKey.None && (int)key < 0x1000)
                return (EcoKey)((int)key | modifiers);
            return fallback;
        }
    }
}
