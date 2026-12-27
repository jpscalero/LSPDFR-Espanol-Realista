using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using EcoCore.API;

namespace EcoCore.Data
{
    /// <summary>A versioned SQL migration applied by <see cref="DatabaseManager.ApplyMigrations"/>.</summary>
    public sealed class DatabaseMigration
    {
        public DatabaseMigration(int version, string name, string sql)
        {
            if (version <= 0) throw new ArgumentOutOfRangeException("version", "Migration version must be greater than zero.");
            if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("A migration name is required.", "name");
            if (sql == null) throw new ArgumentNullException("sql");

            Version = version;
            Name = name.Trim();
            Sql = sql;
        }

        public int Version { get; private set; }
        public string Name { get; private set; }
        public string Sql { get; private set; }
    }

    /// <summary>One row of the framework key/value store (eco_kv).</summary>
    public sealed class EcoKeyValueEntry
    {
        public EcoKeyValueEntry(string key, string value, DateTimeOffset updatedAtUtc)
        {
            Key = key ?? string.Empty;
            Value = value;
            UpdatedAtUtc = updatedAtUtc;
        }

        public string Key { get; private set; }
        public string Value { get; private set; }
        public DateTimeOffset UpdatedAtUtc { get; private set; }
    }

    /// <summary>
    /// High-level database helper: versioned migrations (table eco_schema_migrations),
    /// CRUD over the eco_kv key/value table and online backups of the SQLite file.
    /// </summary>
    public sealed class DatabaseManager : IDisposable
    {
        public const int FrameworkSchemaVersion = 1;

        private readonly SqliteDatabase _database;
        private readonly bool _ownsDatabase;
        private bool _disposed;

        /// <summary>Wraps an existing database connection without taking ownership of it.</summary>
        public DatabaseManager(SqliteDatabase database) : this(database, false)
        {
        }

        /// <summary>Opens (or creates) a database file and takes ownership of the connection.</summary>
        public DatabaseManager(string databasePath) : this(new SqliteDatabase(databasePath), true)
        {
        }

        private DatabaseManager(SqliteDatabase database, bool ownsDatabase)
        {
            if (database == null) throw new ArgumentNullException("database");
            _database = database;
            _ownsDatabase = ownsDatabase;
        }

        public SqliteDatabase Database { get { return _database; } }

        public string DatabasePath { get { return _database.DatabasePath; } }

        /// <summary>Highest applied migration version, or 0 when no migration was applied.</summary>
        public int CurrentVersion
        {
            get
            {
                EnsureNotDisposed();
                EnsureMigrationsTable();
                object value = _database.Scalar("SELECT COALESCE(MAX(version), 0) FROM eco_schema_migrations");
                return Convert.ToInt32(value, CultureInfo.InvariantCulture);
            }
        }

        /// <summary>Applies the embedded framework schema (eco_resources, eco_kv and indexes) as migration 1.</summary>
        public int ApplyFrameworkMigrations()
        {
            var migrations = new[]
            {
                new DatabaseMigration(FrameworkSchemaVersion, "framework_schema", ReadFrameworkSchema())
            };
            return ApplyMigrations(migrations);
        }

        /// <summary>
        /// Applies pending migrations in ascending version order. Every migration and its version
        /// row are committed in one transaction. Already applied versions are skipped. Idempotent.
        /// </summary>
        public int ApplyMigrations(IEnumerable<DatabaseMigration> migrations)
        {
            EnsureNotDisposed();
            if (migrations == null) throw new ArgumentNullException("migrations");

            List<DatabaseMigration> ordered = new List<DatabaseMigration>();
            foreach (DatabaseMigration migration in migrations)
            {
                if (migration != null) ordered.Add(migration);
            }
            ordered.Sort(delegate(DatabaseMigration a, DatabaseMigration b) { return a.Version.CompareTo(b.Version); });

            var seen = new HashSet<int>();
            for (int i = 0; i < ordered.Count; i++)
            {
                if (!seen.Add(ordered[i].Version))
                    throw new InvalidOperationException("Duplicate migration version " + ordered[i].Version + ".");
            }

            EnsureMigrationsTable();

            int applied = 0;
            for (int i = 0; i < ordered.Count; i++)
            {
                DatabaseMigration migration = ordered[i];
                if (IsApplied(migration.Version)) continue;

                using (IEcoTransaction transaction = _database.BeginTransaction())
                {
                    transaction.Execute(migration.Sql);
                    transaction.Execute(
                        "INSERT INTO eco_schema_migrations (version, name, applied_at_utc) VALUES (@version, @name, @appliedAtUtc)",
                        EcoParams.From(new { version = migration.Version, name = migration.Name, appliedAtUtc = DateTimeOffset.UtcNow }));
                    transaction.Commit();
                }
                applied++;
            }
            return applied;
        }

        /// <summary>Returns the applied migration versions in ascending order.</summary>
        public IReadOnlyList<int> GetAppliedMigrations()
        {
            EnsureNotDisposed();
            EnsureMigrationsTable();
            IReadOnlyList<EcoRow> rows = _database.Query("SELECT version FROM eco_schema_migrations ORDER BY version");
            var result = new List<int>(rows.Count);
            for (int i = 0; i < rows.Count; i++) result.Add(rows[i].Get<int>("version"));
            return result;
        }

        private bool IsApplied(int version)
        {
            return _database.Scalar<long>(
                "SELECT COUNT(*) FROM eco_schema_migrations WHERE version = @version",
                EcoParams.From(new { version = version })) > 0;
        }

        private void EnsureMigrationsTable()
        {
            _database.ExecuteScript(
                "CREATE TABLE IF NOT EXISTS eco_schema_migrations (" +
                "version INTEGER PRIMARY KEY, " +
                "name TEXT NOT NULL, " +
                "applied_at_utc TEXT NOT NULL);");
        }

        // ---------------------------------------------------------------- eco_kv CRUD

        /// <summary>Creates or updates a key in eco_kv.</summary>
        public void SetValue(string key, string value)
        {
            EnsureNotDisposed();
            if (string.IsNullOrWhiteSpace(key)) throw new ArgumentException("A key is required.", "key");

            _database.Execute(
                "INSERT INTO eco_kv (key, value, updated_at_utc) VALUES (@key, @value, @updatedAtUtc) " +
                "ON CONFLICT(key) DO UPDATE SET value = excluded.value, updated_at_utc = excluded.updated_at_utc",
                EcoParams.From(new { key = key.Trim(), value = value, updatedAtUtc = DateTimeOffset.UtcNow }));
        }

        /// <summary>Reads a key. Returns false when the key does not exist (value is then null).</summary>
        public bool TryGetValue(string key, out string value)
        {
            EnsureNotDisposed();
            value = null;
            if (string.IsNullOrWhiteSpace(key)) return false;

            IReadOnlyList<EcoRow> rows = _database.Query(
                "SELECT value FROM eco_kv WHERE key = @key",
                EcoParams.From(new { key = key.Trim() }));
            if (rows.Count == 0) return false;

            value = rows[0].IsNull("value") ? null : rows[0].Get<string>("value");
            return true;
        }

        /// <summary>Reads a key or returns defaultValue when it is missing.</summary>
        public string GetValue(string key, string defaultValue = null)
        {
            string value;
            return TryGetValue(key, out value) ? value : defaultValue;
        }

        public bool ContainsKey(string key)
        {
            EnsureNotDisposed();
            if (string.IsNullOrWhiteSpace(key)) return false;
            return _database.Scalar<long>(
                "SELECT COUNT(*) FROM eco_kv WHERE key = @key",
                EcoParams.From(new { key = key.Trim() })) > 0;
        }

        /// <summary>Deletes a key. Returns true when a row was removed.</summary>
        public bool DeleteValue(string key)
        {
            EnsureNotDisposed();
            if (string.IsNullOrWhiteSpace(key)) return false;
            return _database.Execute(
                "DELETE FROM eco_kv WHERE key = @key",
                EcoParams.From(new { key = key.Trim() })) > 0;
        }

        /// <summary>Returns every key/value pair ordered by key.</summary>
        public IReadOnlyList<EcoKeyValueEntry> GetEntries()
        {
            EnsureNotDisposed();
            IReadOnlyList<EcoRow> rows = _database.Query("SELECT key, value, updated_at_utc FROM eco_kv ORDER BY key");
            var result = new List<EcoKeyValueEntry>(rows.Count);
            for (int i = 0; i < rows.Count; i++)
            {
                EcoRow row = rows[i];
                string value = row.IsNull("value") ? null : row.Get<string>("value");
                DateTimeOffset updated = row.IsNull("updated_at_utc") ? DateTimeOffset.MinValue : row.Get<DateTimeOffset>("updated_at_utc");
                result.Add(new EcoKeyValueEntry(row.Get<string>("key"), value, updated));
            }
            return result;
        }

        // ---------------------------------------------------------------- backups

        /// <summary>
        /// Creates a consistent SQLite backup using the online backup API. When destinationPath
        /// is null the backup is written to a backups folder next to the database file with a
        /// timestamped name. Returns the full path of the backup file.
        /// </summary>
        public string CreateBackup(string destinationPath = null)
        {
            EnsureNotDisposed();

            string fullPath;
            if (string.IsNullOrWhiteSpace(destinationPath))
            {
                if (string.Equals(_database.DatabasePath, ":memory:", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("An in-memory database requires an explicit backup path.");

                string databaseDirectory = Path.GetDirectoryName(_database.DatabasePath) ?? ".";
                string backupDirectory = Path.Combine(databaseDirectory, "backups");
                Directory.CreateDirectory(backupDirectory);

                string baseName = Path.GetFileNameWithoutExtension(_database.DatabasePath) + "-" +
                    DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
                fullPath = Path.Combine(backupDirectory, baseName + ".db");
                int suffix = 1;
                while (File.Exists(fullPath))
                {
                    fullPath = Path.Combine(backupDirectory, baseName + "-" + suffix.ToString(CultureInfo.InvariantCulture) + ".db");
                    suffix++;
                }
            }
            else
            {
                fullPath = Path.GetFullPath(destinationPath);
                string directory = Path.GetDirectoryName(fullPath);
                if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            }

            _database.BackupTo(fullPath);
            return fullPath;
        }

        private static string ReadFrameworkSchema()
        {
            Assembly assembly = typeof(DatabaseManager).Assembly;
            using (Stream stream = assembly.GetManifestResourceStream("EcoCore.schema.sql"))
            {
                if (stream == null)
                    throw new InvalidOperationException("Embedded SQL schema 'EcoCore.schema.sql' was not found in EcoCore.dll.");
                using (var reader = new StreamReader(stream, Encoding.UTF8))
                {
                    return reader.ReadToEnd();
                }
            }
        }

        private void EnsureNotDisposed()
        {
            if (_disposed) throw new ObjectDisposedException("DatabaseManager");
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_ownsDatabase)
            {
                try { _database.Dispose(); }
                catch { }
            }
        }
    }
}
