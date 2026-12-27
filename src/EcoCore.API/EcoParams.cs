using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Reflection;

namespace EcoCore.API
{
    /// <summary>Helpers to build SQL parameter dictionaries.</summary>
    public static class EcoParams
    {
        private static readonly IReadOnlyDictionary<string, object> EmptyParameters =
            new ReadOnlyDictionary<string, object>(new Dictionary<string, object>());

        /// <summary>An empty parameter set.</summary>
        public static IReadOnlyDictionary<string, object> Empty
        {
            get { return EmptyParameters; }
        }

        /// <summary>
        /// Creates parameters from the public readable properties of an object, usually an anonymous type:
        /// <c>EcoParams.From(new { id = 7, title = "Alarm" })</c> binds @id and @title.
        /// </summary>
        public static IReadOnlyDictionary<string, object> From(object anonymousObject)
        {
            if (anonymousObject == null) return EmptyParameters;

            var values = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            foreach (PropertyInfo property in anonymousObject.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (!property.CanRead || property.GetIndexParameters().Length != 0) continue;
                values[property.Name] = property.GetValue(anonymousObject, null);
            }
            return new ReadOnlyDictionary<string, object>(values);
        }
    }
}
