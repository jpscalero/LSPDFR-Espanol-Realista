using System;
using System.Collections.Generic;
using System.Globalization;

namespace EcoCore.Config
{
    /// <summary>JSON value types supported by <see cref="ConfigSchema"/> rules.</summary>
    public enum ConfigValueType
    {
        Bool,
        Int,
        Double,
        String,
        Array,
        Object
    }

    /// <summary>One declarative validation rule for a config.json key (dotted paths allowed).</summary>
    public sealed class ConfigSchemaRule
    {
        public ConfigSchemaRule(string key, ConfigValueType type, bool required = false, double? min = null, double? max = null)
        {
            if (string.IsNullOrWhiteSpace(key)) throw new ArgumentException("A key is required.", "key");
            if (min.HasValue && max.HasValue && min.Value > max.Value)
                throw new ArgumentException("min must be less than or equal to max.", "min");
            if ((min.HasValue || max.HasValue) && type != ConfigValueType.Int && type != ConfigValueType.Double)
                throw new ArgumentException("Numeric ranges are only valid for Int and Double rules.", "type");

            Key = key.Trim();
            Type = type;
            Required = required;
            Min = min;
            Max = max;
        }

        public string Key { get; private set; }
        public ConfigValueType Type { get; private set; }
        public bool Required { get; private set; }
        public double? Min { get; private set; }
        public double? Max { get; private set; }
    }

    /// <summary>
    /// Lightweight declarative schema for config.json: required keys, expected JSON types
    /// (bool, int, double, string, array, object) and optional numeric ranges. It runs on the
    /// initial load and on every <see cref="ResourceConfig.Reload"/> when assigned to
    /// <see cref="ResourceConfig.Schema"/>.
    /// </summary>
    public sealed class ConfigSchema
    {
        private readonly List<ConfigSchemaRule> _rules = new List<ConfigSchemaRule>();

        /// <summary>Rules in declaration order.</summary>
        public IReadOnlyList<ConfigSchemaRule> Rules
        {
            get { return new List<ConfigSchemaRule>(_rules).AsReadOnly(); }
        }

        public ConfigSchema Add(ConfigSchemaRule rule)
        {
            if (rule == null) throw new ArgumentNullException("rule");
            _rules.Add(rule);
            return this;
        }

        public ConfigSchema RequireBool(string key) { return Add(new ConfigSchemaRule(key, ConfigValueType.Bool, true)); }
        public ConfigSchema OptionalBool(string key) { return Add(new ConfigSchemaRule(key, ConfigValueType.Bool, false)); }

        public ConfigSchema RequireInt(string key, double? min = null, double? max = null) { return Add(new ConfigSchemaRule(key, ConfigValueType.Int, true, min, max)); }
        public ConfigSchema OptionalInt(string key, double? min = null, double? max = null) { return Add(new ConfigSchemaRule(key, ConfigValueType.Int, false, min, max)); }

        public ConfigSchema RequireDouble(string key, double? min = null, double? max = null) { return Add(new ConfigSchemaRule(key, ConfigValueType.Double, true, min, max)); }
        public ConfigSchema OptionalDouble(string key, double? min = null, double? max = null) { return Add(new ConfigSchemaRule(key, ConfigValueType.Double, false, min, max)); }

        public ConfigSchema RequireString(string key) { return Add(new ConfigSchemaRule(key, ConfigValueType.String, true)); }
        public ConfigSchema OptionalString(string key) { return Add(new ConfigSchemaRule(key, ConfigValueType.String, false)); }

        public ConfigSchema RequireArray(string key) { return Add(new ConfigSchemaRule(key, ConfigValueType.Array, true)); }
        public ConfigSchema OptionalArray(string key) { return Add(new ConfigSchemaRule(key, ConfigValueType.Array, false)); }

        public ConfigSchema RequireObject(string key) { return Add(new ConfigSchemaRule(key, ConfigValueType.Object, true)); }
        public ConfigSchema OptionalObject(string key) { return Add(new ConfigSchemaRule(key, ConfigValueType.Object, false)); }

        /// <summary>
        /// Validates a parsed JSON root object. Returns false and sets <paramref name="error"/>
        /// with the failing key when a rule does not match.
        /// </summary>
        public bool Validate(IReadOnlyDictionary<string, object> root, out string error)
        {
            error = null;
            for (int i = 0; i < _rules.Count; i++)
            {
                ConfigSchemaRule rule = _rules[i];
                object value;
                if (!TryResolve(root, rule.Key, out value))
                {
                    if (rule.Required)
                    {
                        error = "Required key '" + rule.Key + "' is missing.";
                        return false;
                    }
                    continue;
                }

                if (!MatchesType(value, rule.Type))
                {
                    error = "Key '" + rule.Key + "' must be " + DescribeType(rule.Type) + "; found " + DescribeValue(value) + ".";
                    return false;
                }

                if ((rule.Type == ConfigValueType.Int || rule.Type == ConfigValueType.Double) && (rule.Min.HasValue || rule.Max.HasValue))
                {
                    double number = value is long ? (long)value : (double)value;
                    if (rule.Min.HasValue && number < rule.Min.Value)
                    {
                        error = "Key '" + rule.Key + "' must be >= " + FormatNumber(rule.Min.Value) + " (found " + FormatNumber(number) + ").";
                        return false;
                    }
                    if (rule.Max.HasValue && number > rule.Max.Value)
                    {
                        error = "Key '" + rule.Key + "' must be <= " + FormatNumber(rule.Max.Value) + " (found " + FormatNumber(number) + ").";
                        return false;
                    }
                }
            }
            return true;
        }

        private static bool TryResolve(IReadOnlyDictionary<string, object> root, string key, out object value)
        {
            value = null;
            if (root == null) return false;

            object direct;
            if (root.TryGetValue(key, out direct))
            {
                value = direct;
                return true;
            }
            if (key.IndexOf('.') < 0) return false;

            string[] parts = key.Split('.');
            object current = root;
            for (int i = 0; i < parts.Length; i++)
            {
                IReadOnlyDictionary<string, object> dictionary = current as IReadOnlyDictionary<string, object>;
                if (dictionary == null) return false;
                if (!dictionary.TryGetValue(parts[i], out current)) return false;
            }
            value = current;
            return true;
        }

        private static bool MatchesType(object value, ConfigValueType type)
        {
            switch (type)
            {
                case ConfigValueType.Bool: return value is bool;
                case ConfigValueType.Int: return value is long;
                case ConfigValueType.Double: return value is long || value is double;
                case ConfigValueType.String: return value is string;
                case ConfigValueType.Array: return value is List<object>;
                case ConfigValueType.Object: return value is IReadOnlyDictionary<string, object>;
                default: return false;
            }
        }

        private static string DescribeType(ConfigValueType type)
        {
            switch (type)
            {
                case ConfigValueType.Bool: return "a boolean";
                case ConfigValueType.Int: return "an integer";
                case ConfigValueType.Double: return "a number";
                case ConfigValueType.String: return "a string";
                case ConfigValueType.Array: return "an array";
                case ConfigValueType.Object: return "an object";
                default: return type.ToString();
            }
        }

        private static string DescribeValue(object value)
        {
            if (value == null) return "null";
            if (value is bool) return "a boolean";
            if (value is long) return "an integer";
            if (value is double) return "a number";
            if (value is string) return "a string";
            if (value is List<object>) return "an array";
            if (value is IReadOnlyDictionary<string, object>) return "an object";
            return value.GetType().Name;
        }

        private static string FormatNumber(double value)
        {
            return value.ToString("0.############", CultureInfo.InvariantCulture);
        }
    }
}
