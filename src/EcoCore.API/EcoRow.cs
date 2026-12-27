using System;
using System.Collections.Generic;
using System.Globalization;

namespace EcoCore.API
{
    /// <summary>One row returned by <see cref="IEcoDatabase.Query"/>. Column lookups are case-insensitive.</summary>
    public sealed class EcoRow
    {
        private readonly Dictionary<string, object> _values;

        public EcoRow(IDictionary<string, object> values)
        {
            if (values == null) throw new ArgumentNullException("values");
            _values = new Dictionary<string, object>(values, StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>Raw values of the row (NULL values are stored as null).</summary>
        public IReadOnlyDictionary<string, object> Values
        {
            get { return _values; }
        }

        /// <summary>Returns the raw value of a column, or null when the column is NULL.</summary>
        public object this[string column]
        {
            get { return GetRaw(column); }
        }

        /// <summary>True when the column is missing or NULL.</summary>
        public bool IsNull(string column)
        {
            object value;
            return !_values.TryGetValue(column, out value) || value == null || value == DBNull.Value;
        }

        /// <summary>Returns the raw value of a column (NULL becomes null). Throws when the column does not exist.</summary>
        public object GetRaw(string column)
        {
            object value;
            if (!_values.TryGetValue(column, out value))
                throw new KeyNotFoundException("Column '" + column + "' does not exist in the result row.");
            return value == DBNull.Value ? null : value;
        }

        /// <summary>Gets a typed value. Supports numeric conversions, enums, Guid, DateTime and DateTimeOffset.</summary>
        public T Get<T>(string column)
        {
            return EcoConvert.To<T>(GetRaw(column), column);
        }

        public string GetString(string column) { return IsNull(column) ? string.Empty : EcoConvert.To<string>(GetRaw(column), column); }
        public long GetLong(string column) { return IsNull(column) ? 0L : EcoConvert.To<long>(GetRaw(column), column); }
        public int GetInt(string column) { return IsNull(column) ? 0 : (int)EcoConvert.To<long>(GetRaw(column), column); }
        public double GetDouble(string column) { return IsNull(column) ? 0d : EcoConvert.To<double>(GetRaw(column), column); }
        public bool GetBool(string column) { return !IsNull(column) && EcoConvert.To<bool>(GetRaw(column), column); }

        /// <summary>Non-throwing typed read. Returns false when the column is missing or NULL.</summary>
        public bool TryGet<T>(string column, out T value)
        {
            try
            {
                if (!_values.ContainsKey(column) || IsNull(column))
                {
                    value = default(T);
                    return false;
                }
                value = Get<T>(column);
                return true;
            }
            catch
            {
                value = default(T);
                return false;
            }
        }
    }

    /// <summary>Value conversion helpers shared by database rows, transactions and resources.</summary>
    public static class EcoConvert
    {
        /// <summary>Converts a raw database or JSON value to <typeparamref name="T"/>.</summary>
        public static T To<T>(object value, string label = null)
        {
            Type target = typeof(T);
            Type underlying = Nullable.GetUnderlyingType(target);

            if (value == null || value == DBNull.Value)
            {
                if (target.IsValueType && underlying == null)
                    throw new InvalidCastException("Value" + (label == null ? "" : " '" + label + "'") + " is NULL and cannot be converted to " + target.Name + ".");
                return default(T);
            }

            if (underlying != null) target = underlying;

            if (target == typeof(object))
                return (T)value;

            if (target == typeof(string))
                return (T)(object)Convert.ToString(value, CultureInfo.InvariantCulture);

            if (target.IsEnum)
            {
                string text = value as string;
                if (text != null)
                    return (T)Enum.Parse(target, text, true);
                return (T)Enum.ToObject(target, Convert.ToInt64(value, CultureInfo.InvariantCulture));
            }

            if (target == typeof(Guid))
            {
                byte[] bytes = value as byte[];
                if (bytes != null) return (T)(object)new Guid(bytes);
                string text = value as string;
                if (text != null) return (T)(object)Guid.Parse(text);
            }

            if (target == typeof(bool))
            {
                string text = value as string;
                if (text != null)
                {
                    text = text.Trim();
                    if (text == "1" || text.Equals("true", StringComparison.OrdinalIgnoreCase)) return (T)(object)true;
                    if (text == "0" || text.Equals("false", StringComparison.OrdinalIgnoreCase)) return (T)(object)false;
                    throw new InvalidCastException("Value" + (label == null ? "" : " '" + label + "'") + " '" + text + "' is not a valid boolean.");
                }
                if (value is bool) return (T)value;
                return (T)(object)(Convert.ToInt64(value, CultureInfo.InvariantCulture) != 0);
            }

            if (target == typeof(DateTimeOffset))
            {
                if (value is DateTimeOffset) return (T)value;
                if (value is DateTime) return (T)(object)new DateTimeOffset((DateTime)value);
                string text = value as string;
                if (text != null) return (T)(object)DateTimeOffset.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
            }

            if (target == typeof(DateTime))
            {
                if (value is DateTime) return (T)value;
                if (value is DateTimeOffset) return (T)(object)((DateTimeOffset)value).UtcDateTime;
                string text = value as string;
                if (text != null) return (T)(object)DateTime.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
            }

            if (target.IsInstanceOfType(value))
                return (T)value;

            if (value is IConvertible && typeof(IConvertible).IsAssignableFrom(target))
                return (T)Convert.ChangeType(value, target, CultureInfo.InvariantCulture);

            throw new InvalidCastException("Value" + (label == null ? "" : " '" + label + "'") + " of type " + value.GetType().Name + " cannot be converted to " + target.Name + ".");
        }
    }
}
