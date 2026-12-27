using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace EcoCore.Config
{
    /// <summary>Simple INI document with ordered sections and atomic save (temporary file + replace).</summary>
    public sealed class IniFile
    {
        private sealed class Section
        {
            public string Name;
            public readonly Dictionary<string, string> Values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public readonly List<string> Keys = new List<string>();
        }

        private readonly List<Section> _order = new List<Section>();
        private readonly Dictionary<string, Section> _sections = new Dictionary<string, Section>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Loads an INI file. Returns an empty document when the file does not exist.</summary>
        public static IniFile Load(string path)
        {
            if (!File.Exists(path)) return new IniFile();
            return Parse(File.ReadAllText(path, Encoding.UTF8));
        }

        /// <summary>Parses INI text. Supports ';' and '#' comments, sections, and key=value pairs.</summary>
        public static IniFile Parse(string text)
        {
            var ini = new IniFile();
            if (text == null) return ini;

            string currentSection = string.Empty;
            string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0 || line[0] == ';' || line[0] == '#') continue;
                if (line[0] == '\uFEFF') line = line.Substring(1).Trim();
                if (line.Length == 0) continue;

                if (line[0] == '[')
                {
                    int close = line.IndexOf(']');
                    if (close > 1)
                    {
                        currentSection = line.Substring(1, close - 1).Trim();
                        ini.GetOrCreateSection(currentSection);
                    }
                    continue;
                }

                int equals = line.IndexOf('=');
                if (equals <= 0) continue;

                string key = line.Substring(0, equals).Trim();
                if (key.Length == 0) continue;
                string value = StripInlineComment(line.Substring(equals + 1)).Trim();
                ini.Set(currentSection, key, value);
            }
            return ini;
        }

        private static string StripInlineComment(string value)
        {
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if ((c == ';' || c == '#') && (i == 0 || char.IsWhiteSpace(value[i - 1])))
                    return value.Substring(0, i);
            }
            return value;
        }

        private Section GetOrCreateSection(string section)
        {
            Section existing;
            if (_sections.TryGetValue(section, out existing)) return existing;

            Section created = new Section { Name = section };
            _sections[section] = created;
            _order.Add(created);
            return created;
        }

        public bool TryGet(string section, string key, out string value)
        {
            value = null;
            if (section == null || key == null) return false;
            Section found;
            if (!_sections.TryGetValue(section, out found)) return false;
            return found.Values.TryGetValue(key, out value);
        }

        public string Get(string section, string key, string defaultValue = null)
        {
            string value;
            return TryGet(section, key, out value) ? value : defaultValue;
        }

        public void Set(string section, string key, string value)
        {
            if (key == null) throw new ArgumentNullException("key");
            Section target = GetOrCreateSection(section ?? string.Empty);
            if (!target.Values.ContainsKey(key)) target.Keys.Add(key);
            target.Values[key] = value ?? string.Empty;
        }

        public bool ContainsSection(string section)
        {
            return section != null && _sections.ContainsKey(section);
        }

        public IEnumerable<string> Sections
        {
            get
            {
                for (int i = 0; i < _order.Count; i++) yield return _order[i].Name;
            }
        }

        public IEnumerable<KeyValuePair<string, string>> GetSection(string section)
        {
            Section found;
            if (section == null || !_sections.TryGetValue(section, out found)) yield break;
            for (int i = 0; i < found.Keys.Count; i++)
            {
                string key = found.Keys[i];
                yield return new KeyValuePair<string, string>(key, found.Values[key]);
            }
        }

        public string ToText()
        {
            var builder = new StringBuilder();
            for (int s = 0; s < _order.Count; s++)
            {
                Section section = _order[s];
                if (!string.IsNullOrEmpty(section.Name))
                {
                    if (builder.Length > 0) builder.AppendLine();
                    builder.Append('[').Append(section.Name).Append(']').AppendLine();
                }
                for (int k = 0; k < section.Keys.Count; k++)
                {
                    string key = section.Keys[k];
                    builder.Append(key).Append('=').Append(section.Values[key]).AppendLine();
                }
            }
            return builder.ToString();
        }

        /// <summary>Writes the document atomically: a temporary file in the same directory replaces the target.</summary>
        public void Save(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("A path is required.", "path");
            string fullPath = Path.GetFullPath(path);
            string directory = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

            string temporary = fullPath + ".tmp";
            File.WriteAllText(temporary, ToText(), new UTF8Encoding(false));
            try
            {
                if (File.Exists(fullPath)) File.Replace(temporary, fullPath, null);
                else File.Move(temporary, fullPath);
            }
            catch
            {
                File.Copy(temporary, fullPath, true);
                try { File.Delete(temporary); }
                catch { }
            }
        }
    }
}
