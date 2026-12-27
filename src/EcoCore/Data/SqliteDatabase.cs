using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.Globalization;
using System.IO;
using System.Threading;
using EcoCore.API;

namespace EcoCore.Data
{
    /// <summary>
    /// SQLite implementation of <see cref="IEcoDatabase"/> (System.Data.SQLite). All access is
    /// serialized through one connection; transactions hold the connection lock until they finish.
    /// </summary>
    public sealed class SqliteDatabase : IEcoDatabase, IDisposable
    {
        private readonly object _gate = new object();
        private SQLiteConnection _connection;
        private bool _disposed;
        private bool _transactionActive;

        public SqliteDatabase(string databasePath)
        {
            if (string.IsNullOrWhiteSpace(databasePath)) throw new ArgumentException("A database path is required.", "databasePath");

            bool inMemory = string.Equals(databasePath, ":memory:", StringComparison.OrdinalIgnoreCase);
            if (inMemory)
            {
                DatabasePath = ":memory:";
            }
            else
            {
                string fullPath = Path.GetFullPath(databasePath);
                string directory = Path.GetDirectoryName(fullPath);
                if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory)) Directory.CreateDirectory(directory);
                DatabasePath = fullPath;
            }

            var builder = new SQLiteConnectionStringBuilder();
            builder.DataSource = DatabasePath;
            builder.Version = 3;
            _connection = new SQLiteConnection(builder.ToString());
            _connection.Open();

            try
            {
                ExecuteScriptInternal("PRAGMA foreign_keys=ON; PRAGMA busy_timeout=5000;");
                if (!inMemory)
                {
                    using (SQLiteCommand command = _connection.CreateCommand())
                    {
                        command.CommandText = "PRAGMA journal_mode=WAL;";
                        command.ExecuteScalar();
                    }
                    ExecuteScriptInternal("PRAGMA synchronous=NORMAL;");
                }
            }
            catch
            {
                _connection.Dispose();
                _connection = null;
                _disposed = true;
                throw;
            }
        }

        public string DatabasePath { get; private set; }

        public int Execute(string sql, IReadOnlyDictionary<string, object> parameters = null)
        {
            lock (_gate)
            {
                ThrowIfDisposed();
                EnsureNoTransaction();
                return ExecuteCore(null, sql, parameters);
            }
        }

        public IReadOnlyList<EcoRow> Query(string sql, IReadOnlyDictionary<string, object> parameters = null)
        {
            lock (_gate)
            {
                ThrowIfDisposed();
                EnsureNoTransaction();
                return QueryCore(null, sql, parameters);
            }
        }

        public object Scalar(string sql, IReadOnlyDictionary<string, object> parameters = null)
        {
            lock (_gate)
            {
                ThrowIfDisposed();
                EnsureNoTransaction();
                return ScalarCore(null, sql, parameters);
            }
        }

        public T Scalar<T>(string sql, IReadOnlyDictionary<string, object> parameters = null)
        {
            lock (_gate)
            {
                ThrowIfDisposed();
                EnsureNoTransaction();
                return EcoConvert.To<T>(ScalarCore(null, sql, parameters), "scalar");
            }
        }

        public int ExecuteScript(string sql)
        {
            lock (_gate)
            {
                ThrowIfDisposed();
                EnsureNoTransaction();
                return ExecuteScriptInternal(sql);
            }
        }

        public IEcoTransaction BeginTransaction()
        {
            Monitor.Enter(_gate);
            try
            {
                ThrowIfDisposed();
                if (_transactionActive) throw new InvalidOperationException("Nested transactions are not supported.");

                SQLiteTransaction transaction = _connection.BeginTransaction();
                _transactionActive = true;
                return new SqliteTransaction(this, transaction);
            }
            catch
            {
                Monitor.Exit(_gate);
                throw;
            }
        }

        private int ExecuteScriptInternal(string sql)
        {
            if (sql == null) throw new ArgumentNullException("sql");
            using (SQLiteCommand command = _connection.CreateCommand())
            {
                command.CommandText = sql;
                return command.ExecuteNonQuery();
            }
        }

        internal int ExecuteCore(SQLiteTransaction transaction, string sql, IReadOnlyDictionary<string, object> parameters)
        {
            using (SQLiteCommand command = CreateCommand(transaction, sql, parameters))
            {
                return command.ExecuteNonQuery();
            }
        }

        internal IReadOnlyList<EcoRow> QueryCore(SQLiteTransaction transaction, string sql, IReadOnlyDictionary<string, object> parameters)
        {
            using (SQLiteCommand command = CreateCommand(transaction, sql, parameters))
            using (SQLiteDataReader reader = command.ExecuteReader())
            {
                var rows = new List<EcoRow>();
                while (reader.Read())
                {
                    var values = new Dictionary<string, object>(reader.FieldCount, StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < reader.FieldCount; i++)
                    {
                        object value = reader.GetValue(i);
                        values[reader.GetName(i)] = value == DBNull.Value ? null : value;
                    }
                    rows.Add(new EcoRow(values));
                }
                return rows;
            }
        }

        internal object ScalarCore(SQLiteTransaction transaction, string sql, IReadOnlyDictionary<string, object> parameters)
        {
            using (SQLiteCommand command = CreateCommand(transaction, sql, parameters))
            {
                object value = command.ExecuteScalar();
                return value == DBNull.Value ? null : value;
            }
        }

        /// <summary>Copies the whole database to destinationPath using the SQLite online backup API.</summary>
        internal void BackupTo(string destinationPath)
        {
            if (string.IsNullOrWhiteSpace(destinationPath)) throw new ArgumentException("A destination path is required.", "destinationPath");

            lock (_gate)
            {
                ThrowIfDisposed();
                EnsureNoTransaction();

                if (File.Exists(destinationPath)) File.Delete(destinationPath);

                var builder = new SQLiteConnectionStringBuilder();
                builder.DataSource = destinationPath;
                builder.Version = 3;
                using (var destination = new SQLiteConnection(builder.ToString()))
                {
                    destination.Open();
                    _connection.BackupDatabase(destination, "main", "main", -1, null, 0);
                }
            }
        }

        /// <summary>Releases the transaction lock. Called exactly once by SqliteTransaction.</summary>
        internal void CompleteTransaction()
        {
            _transactionActive = false;
            Monitor.Exit(_gate);
        }

        private SQLiteCommand CreateCommand(SQLiteTransaction transaction, string sql, IReadOnlyDictionary<string, object> parameters)
        {
            if (sql == null) throw new ArgumentNullException("sql");
            SQLiteCommand command = _connection.CreateCommand();
            try
            {
                command.CommandText = sql;
                if (transaction != null) command.Transaction = transaction;
                BindParameters(command, parameters);
            }
            catch
            {
                command.Dispose();
                throw;
            }
            return command;
        }

        private static void BindParameters(SQLiteCommand command, IReadOnlyDictionary<string, object> parameters)
        {
            if (parameters == null) return;
            foreach (KeyValuePair<string, object> pair in parameters)
            {
                string name = pair.Key;
                if (string.IsNullOrEmpty(name)) throw new ArgumentException("Parameter names cannot be empty.");

                char first = name[0];
                if (first != '@' && first != '$' && first != ':') name = "@" + name;

                object value = pair.Value;
                if (value == null || value is DBNull)
                {
                    value = DBNull.Value;
                }
                else if (value is DateTime)
                {
                    value = ((DateTime)value).ToUniversalTime().ToString("o", CultureInfo.InvariantCulture);
                }
                else if (value is DateTimeOffset)
                {
                    value = ((DateTimeOffset)value).UtcDateTime.ToString("o", CultureInfo.InvariantCulture);
                }
                else if (value is Guid)
                {
                    value = value.ToString();
                }
                else if (value is bool)
                {
                    value = ((bool)value) ? 1 : 0;
                }
                else if (value is decimal)
                {
                    value = (double)(decimal)value;
                }
                else if (value is Enum)
                {
                    value = Convert.ToInt64(value, CultureInfo.InvariantCulture);
                }
                command.Parameters.AddWithValue(name, value);
            }
        }

        private void ThrowIfDisposed()
        {
            if (_disposed) throw new ObjectDisposedException("SqliteDatabase");
        }

        private void EnsureNoTransaction()
        {
            if (_transactionActive)
                throw new InvalidOperationException("A transaction is active. Execute commands through the IEcoTransaction object.");
        }

        public void Dispose()
        {
            lock (_gate)
            {
                if (_disposed && _connection == null) return;
                _disposed = true;
                if (_connection != null)
                {
                    try { _connection.Dispose(); }
                    catch { }
                    _connection = null;
                }
            }
        }
    }
}
