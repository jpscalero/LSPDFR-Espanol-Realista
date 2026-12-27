using System;
using System.Collections.Generic;
using System.IO;
using EcoCore.API;
using EcoCore.Data;
using EcoCore.Tests.TestHelpers;
using Xunit;

namespace EcoCore.Tests
{
    public class DatabaseManagerTests
    {
        [Fact]
        public void KeyValueCrud_CreateReadUpdateDelete()
        {
            using (TempDirectory temp = new TempDirectory())
            using (DatabaseManager manager = new DatabaseManager(temp.Combine("ecocore.db")))
            {
                manager.ApplyFrameworkMigrations();

                string value;
                Assert.False(manager.TryGetValue("greeting", out value));
                Assert.Null(value);
                Assert.Null(manager.GetValue("greeting"));
                Assert.Equal("fallback", manager.GetValue("greeting", "fallback"));
                Assert.False(manager.ContainsKey("greeting"));

                manager.SetValue("greeting", "hola");
                manager.SetValue("count", "5");

                Assert.True(manager.TryGetValue("greeting", out value));
                Assert.Equal("hola", value);
                Assert.Equal("5", manager.GetValue("count"));
                Assert.True(manager.ContainsKey("greeting"));

                IReadOnlyList<EcoKeyValueEntry> entries = manager.GetEntries();
                Assert.Equal(2, entries.Count);
                Assert.Equal("count", entries[0].Key);
                Assert.Equal("5", entries[0].Value);
                Assert.Equal("greeting", entries[1].Key);
                Assert.Equal("hola", entries[1].Value);
                Assert.True(entries[1].UpdatedAtUtc > DateTimeOffset.MinValue);

                // Update keeps a single row per key.
                manager.SetValue("greeting", "buenas");
                Assert.Equal("buenas", manager.GetValue("greeting"));
                Assert.Equal(2L, manager.Database.Scalar<long>("SELECT COUNT(*) FROM eco_kv"));

                // Delete.
                Assert.True(manager.DeleteValue("greeting"));
                Assert.False(manager.DeleteValue("greeting"));
                Assert.False(manager.TryGetValue("greeting", out value));
                Assert.Null(value);
                Assert.False(manager.ContainsKey("greeting"));
                Assert.Single(manager.GetEntries());

                Assert.Throws<ArgumentException>(() => manager.SetValue(" ", "x"));
                Assert.False(manager.TryGetValue("", out value));
                Assert.False(manager.DeleteValue(null));
            }
        }

        [Fact]
        public void Migrations_AreAppliedInOrderOnce_AndRecorded()
        {
            using (TempDirectory temp = new TempDirectory())
            {
                using (DatabaseManager manager = new DatabaseManager(temp.Combine("migrate.db")))
                {
                    Assert.Equal(0, manager.CurrentVersion);
                    Assert.Empty(manager.GetAppliedMigrations());

                    // Out of order on purpose: migrations run by ascending version.
                    int applied = manager.ApplyMigrations(new[]
                    {
                        new DatabaseMigration(2, "add_extra_column", "ALTER TABLE demo ADD COLUMN extra TEXT;"),
                        new DatabaseMigration(1, "create_demo", "CREATE TABLE demo (id INTEGER PRIMARY KEY AUTOINCREMENT, name TEXT NOT NULL);")
                    });
                    Assert.Equal(2, applied);
                    Assert.Equal(2, manager.CurrentVersion);
                    Assert.Equal(new[] { 1, 2 }, new List<int>(manager.GetAppliedMigrations()).ToArray());

                    // Idempotent: already applied versions are skipped.
                    Assert.Equal(0, manager.ApplyMigrations(new[]
                    {
                        new DatabaseMigration(1, "create_demo", "CREATE TABLE demo (id INTEGER);"),
                        new DatabaseMigration(2, "add_extra_column", "ALTER TABLE demo ADD COLUMN extra TEXT;")
                    }));

                    manager.Database.Execute("INSERT INTO demo (name, extra) VALUES ('x', 'y')");
                    Assert.Equal("y", manager.Database.Scalar<string>("SELECT extra FROM demo"));
                    Assert.Equal(2L, manager.Database.Scalar<long>("SELECT COUNT(*) FROM eco_schema_migrations"));

                    // A new migration is applied on top.
                    Assert.Equal(1, manager.ApplyMigrations(new[]
                    {
                        new DatabaseMigration(3, "third", "CREATE TABLE third_table (id INTEGER PRIMARY KEY);")
                    }));
                    Assert.Equal(3, manager.CurrentVersion);
                    Assert.Equal(new[] { 1, 2, 3 }, new List<int>(manager.GetAppliedMigrations()).ToArray());

                    // Duplicate versions inside one batch are rejected.
                    Assert.Throws<InvalidOperationException>(() => manager.ApplyMigrations(new[]
                    {
                        new DatabaseMigration(4, "a", "SELECT 1;"),
                        new DatabaseMigration(4, "b", "SELECT 2;")
                    }));
                    Assert.Throws<ArgumentOutOfRangeException>(() => new DatabaseMigration(0, "bad", "SELECT 1;"));
                    Assert.Throws<ArgumentException>(() => new DatabaseMigration(1, " ", "SELECT 1;"));
                    Assert.Throws<ArgumentNullException>(() => manager.ApplyMigrations(null));
                }

                // The embedded framework schema is applied as migration 1.
                using (DatabaseManager framework = new DatabaseManager(temp.Combine("framework.db")))
                {
                    Assert.Equal(1, framework.ApplyFrameworkMigrations());
                    Assert.Equal(1, framework.CurrentVersion);
                    Assert.Equal(0, framework.ApplyFrameworkMigrations());
                    framework.SetValue("k", "v");
                    Assert.Equal("v", framework.GetValue("k"));
                    Assert.Equal(0L, framework.Database.Scalar<long>("SELECT COUNT(*) FROM eco_resources"));
                    Assert.Equal(3L, framework.Database.Scalar<long>("SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name IN ('eco_resources', 'eco_kv', 'eco_schema_migrations')"));
                }
            }
        }

        [Fact]
        public void Backup_CreatesValidSqliteCopies_AndAutomaticTimestampedPath()
        {
            using (TempDirectory temp = new TempDirectory())
            {
                string dbPath = temp.Combine("ecocore.db");
                using (DatabaseManager manager = new DatabaseManager(dbPath))
                {
                    manager.ApplyFrameworkMigrations();
                    manager.SetValue("persist", "valor");

                    // Explicit destination.
                    string explicitPath = temp.Combine("backups", "manual.db");
                    string created = manager.CreateBackup(explicitPath);
                    Assert.Equal(Path.GetFullPath(explicitPath), created);
                    Assert.True(File.Exists(created));

                    // Automatic destination next to the database.
                    string automatic = manager.CreateBackup();
                    Assert.True(File.Exists(automatic));
                    string backupDirectory = Path.Combine(temp.Path, "backups");
                    Assert.StartsWith(backupDirectory + Path.DirectorySeparatorChar, automatic, StringComparison.OrdinalIgnoreCase);

                    // A second automatic backup in the same second gets a unique name.
                    string automatic2 = manager.CreateBackup();
                    Assert.True(File.Exists(automatic2));
                    Assert.NotEqual(automatic, automatic2);

                    // The backup is a valid SQLite database with the same data.
                    using (DatabaseManager restored = new DatabaseManager(created))
                    {
                        Assert.Equal("valor", restored.GetValue("persist"));
                        Assert.Equal(1, restored.CurrentVersion);
                    }
                    using (DatabaseManager restored = new DatabaseManager(automatic))
                    {
                        Assert.Equal("valor", restored.GetValue("persist"));
                    }

                    // Overwriting an explicit existing backup works.
                    manager.SetValue("persist", "nuevo");
                    Assert.Equal(Path.GetFullPath(explicitPath), manager.CreateBackup(explicitPath));
                    using (DatabaseManager restored = new DatabaseManager(explicitPath))
                    {
                        Assert.Equal("nuevo", restored.GetValue("persist"));
                    }
                }

                // In-memory databases need an explicit destination.
                using (DatabaseManager memory = new DatabaseManager(":memory:"))
                {
                    memory.ApplyFrameworkMigrations();
                    memory.SetValue("m", "v");
                    Assert.Throws<InvalidOperationException>(() => memory.CreateBackup());
                    string memoryBackup = memory.CreateBackup(temp.Combine("memory-copy.db"));
                    Assert.True(File.Exists(memoryBackup));
                    using (DatabaseManager restored = new DatabaseManager(memoryBackup))
                    {
                        Assert.Equal("v", restored.GetValue("m"));
                    }
                }
            }
        }
    }
}
