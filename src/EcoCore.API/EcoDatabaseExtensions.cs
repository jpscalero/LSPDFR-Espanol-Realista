using System.Collections.Generic;

namespace EcoCore.API
{
    public static class EcoDatabaseExtensions
    {
        /// <summary>Returns the first row of a query, or null when there is no row.</summary>
        public static EcoRow QuerySingle(this IEcoDatabase database, string sql, IReadOnlyDictionary<string, object> parameters = null)
        {
            if (database == null) return null;
            IReadOnlyList<EcoRow> rows = database.Query(sql, parameters);
            return rows != null && rows.Count > 0 ? rows[0] : null;
        }
    }
}
