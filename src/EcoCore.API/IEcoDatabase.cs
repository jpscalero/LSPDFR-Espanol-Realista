using System.Collections.Generic;

namespace EcoCore.API
{
    /// <summary>Shared SQLite database. Parameter keys may be written as "@name" or "name".</summary>
    public interface IEcoDatabase
    {
        /// <summary>Full path of the database file (or ":memory:").</summary>
        string DatabasePath { get; }

        /// <summary>Executes a statement and returns the number of affected rows.</summary>
        int Execute(string sql, IReadOnlyDictionary<string, object> parameters = null);

        /// <summary>Executes a query and returns all rows.</summary>
        IReadOnlyList<EcoRow> Query(string sql, IReadOnlyDictionary<string, object> parameters = null);

        /// <summary>Executes a query and returns the first column of the first row, or null.</summary>
        object Scalar(string sql, IReadOnlyDictionary<string, object> parameters = null);

        /// <summary>Executes a query and converts the first column of the first row to <typeparamref name="T"/>.</summary>
        T Scalar<T>(string sql, IReadOnlyDictionary<string, object> parameters = null);

        /// <summary>Executes a batch of SQL statements (no parameters). Useful for schema scripts.</summary>
        int ExecuteScript(string sql);

        /// <summary>Starts a transaction. The returned object holds the database lock until it is committed, rolled back or disposed. Nested transactions are not supported.</summary>
        IEcoTransaction BeginTransaction();
    }

    /// <summary>A database transaction. Disposing without Commit rolls the transaction back.</summary>
    public interface IEcoTransaction : System.IDisposable
    {
        int Execute(string sql, IReadOnlyDictionary<string, object> parameters = null);
        IReadOnlyList<EcoRow> Query(string sql, IReadOnlyDictionary<string, object> parameters = null);
        object Scalar(string sql, IReadOnlyDictionary<string, object> parameters = null);
        T Scalar<T>(string sql, IReadOnlyDictionary<string, object> parameters = null);
        void Commit();
        void Rollback();
    }
}
