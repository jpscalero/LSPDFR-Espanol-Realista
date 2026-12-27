using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Text;
using EcoCore.API;

namespace EcoCore.Config
{
    /// <summary>
    /// JSON configuration of one resource. Reads are thread-safe; a failed reload keeps the
    /// previous values and records the error in <see cref="LastError"/>.
    /// </summary>
    public sealed class ResourceConfig : IEcoConfig
    {
        private static readonly IReadOnlyDictionary<string, object> EmptySection =
            new ReadOnlyDictionary<string, object>(new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase));

        private static readonly IReadOnlyList<IReadOnlyDictionary<string, object>> EmptyObjectList =
            new ReadOnlyCollection<IReadOnlyDictionary<string, object>>(new List<IReadOnlyDictionary<string, object>>());

        private readonly object _sync = new object();
        private readonly IEcoLogger _log;
        private Dictionary<string, object> _root = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        private ConfigSchema _schema;

        public ResourceConfig(string resourceName, string filePath, IEcoLogger log, ConfigSchema schema = null)
        {
            if (string.IsNullOrWhiteSpace(resourceName)) throw new ArgumentException("A resource name is required.", "resourceName");
            ResourceName = resourceName;
            FilePath = string.IsNullOrEmpty(filePath) ? null : Path.GetFullPath(filePath);
            _log = log;
            _schema = schema;
            if (FilePath != null) LoadFile(false);
        }

        public string ResourceName { get; private set; }
        public string FilePath { get; private set; }
        public DateTimeOffset LastLoadedAt { get; private set; }
        public string LastError { get; private set; }

        /// <summary>Optional declarative schema validated on the initial load and on every Reload().</summary>
        public ConfigSchema Schema
        {
            get { lock (_sync) return _schema; }
            set { lock (_sync) _schema = value; }
        }

        public event EventHandler<ConfigReloadedEventArgs> Reloaded;

        public bool Reload()
        {
            bool transientIoError;
            return LoadFile(true, out transientIoError);
        }

        internal bool Reload(out bool transientIoError)
        {
            return LoadFile(true, out transientIoError);
        }

        private bool LoadFile(bool raiseEvent)
        {
            bool transientIoError;
            return LoadFile(raiseEvent, out transientIoError);
        }

        private bool LoadFile(bool raiseEvent, out bool transientIoError)
        {
            transientIoError = false;
            bool succeeded = false;
            string error = null;

            try
            {
                if (FilePath == null) throw new InvalidOperationException("This configuration has no backing file.");
                object parsed = SimpleJson.Parse(ReadText(FilePath));
                Dictionary<string, object> root = parsed as Dictionary<string, object>;
                if (root == null) throw new JsonParseException("The root JSON value must be an object.", 0);

                ConfigSchema schema;
                lock (_sync) schema = _schema;
                if (schema != null)
                {
                    string validationError;
                    if (!schema.Validate(root, out validationError))
                        throw new InvalidOperationException("Schema validation failed: " + validationError);
                }

                lock (_sync)
                {
                    _root = root;
                    LastLoadedAt = DateTimeOffset.UtcNow;
                    LastError = null;
                }
                succeeded = true;
            }
            catch (Exception ex)
            {
                transientIoError = ex is IOException && !(ex is FileNotFoundException) && !(ex is DirectoryNotFoundException);
                error = ex.Message;
                lock (_sync) LastError = error;
                if (_log != null) _log.Warn("Could not load configuration '" + (FilePath ?? ResourceName) + "': " + error);
            }

            if (raiseEvent)
            {
                EventHandler<ConfigReloadedEventArgs> handler = Reloaded;
                if (handler != null)
                {
                    try { handler(this, new ConfigReloadedEventArgs(ResourceName, FilePath, succeeded, error)); }
                    catch (Exception ex) { if (_log != null) _log.Error("A Reloaded handler failed for '" + ResourceName + "'.", ex); }
                }
            }
            return succeeded;
        }

        private static string ReadText(string path)
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var reader = new StreamReader(stream, Encoding.UTF8, true))
            {
                return reader.ReadToEnd();
            }
        }

        private object Resolve(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            lock (_sync)
            {
                object direct;
                if (_root.TryGetValue(key, out direct)) return direct;
                if (key.IndexOf('.') < 0) return null;

                string[] parts = key.Split('.');
                object current = _root;
                for (int i = 0; i < parts.Length; i++)
                {
                    Dictionary<string, object> dictionary = current as Dictionary<string, object>;
                    if (dictionary == null) return null;
                    if (!dictionary.TryGetValue(parts[i], out current)) return null;
                    if (current == null) return null;
                }
                return current;
            }
        }

        public bool Has(string key)
        {
            return Resolve(key) != null;
        }

        public object GetRaw(string key)
        {
            return Resolve(key);
        }

        public IReadOnlyDictionary<string, object> GetSection(string key)
        {
            object value = Resolve(key);
            if (value == null) return EmptySection;
            Dictionary<string, object> dictionary = value as Dictionary<string, object>;
            if (dictionary == null)
            {
                WarnType(key, "an object");
                return EmptySection;
            }
            lock (_sync)
            {
                return new ReadOnlyDictionary<string, object>(new Dictionary<string, object>(dictionary, StringComparer.OrdinalIgnoreCase));
            }
        }

        public IReadOnlyList<IReadOnlyDictionary<string, object>> GetObjectList(string key)
        {
            object value = Resolve(key);
            if (value == null) return EmptyObjectList;
            List<object> list = value as List<object>;
            if (list == null)
            {
                WarnType(key, "an array of objects");
                return EmptyObjectList;
            }

            var result = new List<IReadOnlyDictionary<string, object>>();
            for (int i = 0; i < list.Count; i++)
            {
                Dictionary<string, object> item = list[i] as Dictionary<string, object>;
                if (item == null)
                {
                    WarnType(key, "an array of objects");
                    continue;
                }
                lock (_sync)
                {
                    result.Add(new ReadOnlyDictionary<string, object>(new Dictionary<string, object>(item, StringComparer.OrdinalIgnoreCase)));
                }
            }
            return new ReadOnlyCollection<IReadOnlyDictionary<string, object>>(result);
        }

        public string GetString(string key, string defaultValue = "")
        {
            object value = Resolve(key);
            if (value == null) return defaultValue;
            string text = value as string;
            if (text != null) return text;
            if (value is Dictionary<string, object> || value is List<object>)
            {
                WarnType(key, "a string");
                return defaultValue;
            }
            return Convert.ToString(value, CultureInfo.InvariantCulture);
        }

        public bool GetBool(string key, bool defaultValue = false)
        {
            object value = Resolve(key);
            if (value == null) return defaultValue;
            if (value is bool) return (bool)value;
            string text = value as string;
            if (text != null)
            {
                bool parsed;
                if (GlobalConfig.TryParseBool(text, out parsed)) return parsed;
                WarnType(key, "a boolean");
                return defaultValue;
            }
            if (value is long) return (long)value != 0;
            if (value is double) return (double)value != 0d;
            WarnType(key, "a boolean");
            return defaultValue;
        }

        public int GetInt(string key, int defaultValue = 0)
        {
            object value = Resolve(key);
            if (value == null) return defaultValue;

            if (value is long)
            {
                long l = (long)value;
                if (l >= int.MinValue && l <= int.MaxValue) return (int)l;
            }
            else if (value is double)
            {
                double d = (double)value;
                if (!double.IsNaN(d) && !double.IsInfinity(d) && d >= int.MinValue && d <= int.MaxValue) return (int)Math.Round(d);
            }
            else if (value is string)
            {
                int parsed;
                if (int.TryParse((string)value, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed)) return parsed;
            }

            WarnType(key, "an integer");
            return defaultValue;
        }

        public int GetInt(string key, int defaultValue, int min, int max)
        {
            if (min > max) throw new ArgumentException("min must be less than or equal to max.");
            int value = GetInt(key, defaultValue);
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }

        public double GetDouble(string key, double defaultValue = 0d)
        {
            object value = Resolve(key);
            if (value == null) return defaultValue;
            if (value is long) return (long)value;
            if (value is double) return (double)value;
            if (value is string)
            {
                double parsed;
                if (double.TryParse((string)value, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)) return parsed;
            }
            WarnType(key, "a number");
            return defaultValue;
        }

        public double GetDouble(string key, double defaultValue, double min, double max)
        {
            if (min > max) throw new ArgumentException("min must be less than or equal to max.");
            double value = GetDouble(key, defaultValue);
            if (double.IsNaN(value)) return defaultValue;
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }

        public IReadOnlyList<string> GetStringList(string key)
        {
            object value = Resolve(key);
            if (value == null) return new string[0];

            string single = value as string;
            if (single != null) return new[] { single };

            List<object> list = value as List<object>;
            if (list != null)
            {
                var result = new List<string>();
                for (int i = 0; i < list.Count; i++)
                {
                    object item = list[i];
                    if (item == null) continue;
                    if (item is Dictionary<string, object> || item is List<object>) continue;
                    result.Add(Convert.ToString(item, CultureInfo.InvariantCulture));
                }
                return result;
            }

            WarnType(key, "a string or a list of strings");
            return new string[0];
        }

        private void WarnType(string key, string expected)
        {
            if (_log != null) _log.Warn("Config key '" + key + "' in '" + ResourceName + "' should be " + expected + "; using the default value.");
        }
    }
}
