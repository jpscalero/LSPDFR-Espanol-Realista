using System;
using System.Collections.Generic;
using System.IO;
using EcoCore.API;
using EcoCore.Data;
using EcoCore.Tests.TestHelpers;
using Xunit;

namespace EcoCore.Tests
{
    public class DatabaseTests
    {
        private static SqliteDatabase CreateDatabase()
        {
            SqliteDatabase db = new SqliteDatabase(":memory:");
            db.ExecuteScript(
                "CREATE TABLE items (" +
                "id INTEGER PRIMARY KEY AUTOINCREMENT, " +
                "name TEXT NOT NULL, " +
                "qty INTEGER, " +
                "price REAL, " +
                "active INTEGER NOT NULL DEFAULT 0, " +
                "note TEXT, " +
                "created_utc TEXT, " +
                "token TEXT);");
            return db;
        }

        [Fact]
        public void ExecuteQueryScalar_AndTypedRowConversions()
        {
            using (SqliteDatabase db = CreateDatabase())
            {
                Guid token = Guid.NewGuid();
                DateTimeOffset created = new DateTimeOffset(2026, 12, 22, 10, 30, 0, TimeSpan.Zero);

                int inserted = db.Execute(
                    "INSERT INTO items (name, qty, price, active, note, created_utc, token) VALUES (@name, @qty, @price, @active, @note, @created, @token)",
                    EcoParams.From(new { name = "Widget", qty = 5, price = 9.5, active = true, note = (string)null, created = created, token = token }));
                Assert.Equal(1, inserted);

                db.Execute(
                    "INSERT INTO items (name, qty, price, active, note) VALUES (@n, @q, @p, @a, @note)",
                    new Dictionary<string, object> { { "n", "Gadget" }, { "q", 2L }, { "p", 1.25 }, { "a", false }, { "note", "fragile" } });

                IReadOnlyList<EcoRow> rows = db.Query("SELECT * FROM items ORDER BY id");
                Assert.Equal(2, rows.Count);

                EcoRow first = rows[0];
                Assert.Equal("Widget", first.Get<string>("NAME"));
                Assert.Equal(5, first.Get<int>("qty"));
                Assert.Equal(5L, first.Get<long>("qty"));
                Assert.Equal(9.5, first.Get<double>("price"));
                Assert.True(first.Get<bool>("active"));
                Assert.True(first.IsNull("note"));
                Assert.Null(first["note"]);
                Assert.Equal(created, first.Get<DateTimeOffset>("created_utc"));
                Assert.Equal(token, first.Get<Guid>("token"));
                Assert.Equal("Widget", first.GetRaw("name"));

                string noteValue = "not-null";
                Assert.False(first.TryGet<string>("note", out noteValue));
                Assert.Null(noteValue);
                int qtyValue;
                Assert.True(first.TryGet<int>("qty", out qtyValue));
                Assert.Equal(5, qtyValue);
                Assert.False(first.TryGet<int>("missing", out qtyValue));
                Assert.Throws<KeyNotFoundException>(() => first.GetRaw("missing"));

                EcoRow second = rows[1];
                Assert.False(second.Get<bool>("active"));
                Assert.Equal(1.25, second.Get<double>("price"));
                Assert.Equal("fragile", second.Get<string>("note"));

                Assert.Equal(2L, db.Scalar<long>("SELECT COUNT(*) FROM items"));
                Assert.Equal("Widget", db.Scalar<string>("SELECT name FROM items WHERE id = 1"));
                Assert.Null(db.Scalar("SELECT note FROM items WHERE id = 1"));
                Assert.Equal(5L, db.Scalar<long>("SELECT qty FROM items WHERE id = @id", EcoParams.From(new { id = 1 })));
                Assert.Throws<ArgumentNullException>(() => db.Execute(null));
            }
        }

        [Fact]
        public void Transactions_CommitRollbackAndDispose()
        {
            using (SqliteDatabase db = CreateDatabase())
            {
                using (IEcoTransaction tx = db.BeginTransaction())
                {
                    tx.Execute("INSERT INTO items (name) VALUES (@name)", EcoParams.From(new { name = "Committed" }));
                    Assert.Equal(1L, tx.Scalar<long>("SELECT COUNT(*) FROM items"));
                    Assert.Throws<InvalidOperationException>(() => db.Execute("INSERT INTO items (name) VALUES ('Outside')"));
                    Assert.Throws<InvalidOperationException>(() => db.BeginTransaction());
                    tx.Commit();
                    Assert.Throws<InvalidOperationException>(() => tx.Execute("INSERT INTO items (name) VALUES ('After')"));
                }
                Assert.Equal(1L, db.Scalar<long>("SELECT COUNT(*) FROM items"));

                using (IEcoTransaction tx = db.BeginTransaction())
                {
                    tx.Execute("INSERT INTO items (name) VALUES ('Rolled back')");
                    tx.Rollback();
                }
                Assert.Equal(1L, db.Scalar<long>("SELECT COUNT(*) FROM items"));

                using (IEcoTransaction tx = db.BeginTransaction())
                {
                    tx.Execute("INSERT INTO items (name) VALUES ('Disposed')");
                    // No Commit: Dispose must roll the transaction back.
                }
                Assert.Equal(1L, db.Scalar<long>("SELECT COUNT(*) FROM items"));

                db.Execute("INSERT INTO items (name) VALUES ('After transactions')");
                Assert.Equal(2L, db.Scalar<long>("SELECT COUNT(*) FROM items"));
            }
        }

        [Fact]
        public void ExecuteScript_RunsMultipleStatements()
        {
            using (SqliteDatabase db = new SqliteDatabase(":memory:"))
            {
                db.ExecuteScript("CREATE TABLE a (id INTEGER); CREATE TABLE b (id INTEGER); INSERT INTO a (id) VALUES (1); INSERT INTO b (id) VALUES (2);");
                Assert.Equal(1L, db.Scalar<long>("SELECT COUNT(*) FROM a"));
                Assert.Equal(1L, db.Scalar<long>("SELECT COUNT(*) FROM b"));
            }
        }

        [Fact]
        public void FileDatabase_PersistsDataAcrossReopen_AndAppliesSchema()
        {
            using (TempDirectory temp = new TempDirectory())
            {
                string path = temp.Combine("data", "ecocore.db");
                using (SqliteDatabase db = new SqliteDatabase(path))
                {
                    db.ExecuteScript(TestPaths.ReadFrameworkSchema());
                    db.Execute(
                        "INSERT INTO eco_kv (key, value, updated_at_utc) VALUES (@key, @value, @now)",
                        EcoParams.From(new { key = "k", value = "v", now = DateTimeOffset.UtcNow }));
                    Assert.Equal(Path.GetFullPath(path), db.DatabasePath);
                }
                using (SqliteDatabase reopened = new SqliteDatabase(path))
                {
                    reopened.ExecuteScript(TestPaths.ReadFrameworkSchema());
                    Assert.Equal("v", reopened.Scalar<string>("SELECT value FROM eco_kv WHERE key = 'k'"));
                }
            }
        }

        [Fact]
        public void DisposedDatabase_ThrowsOnUse()
        {
            SqliteDatabase db = CreateDatabase();
            db.Dispose();
            db.Dispose();
            Assert.Throws<ObjectDisposedException>(() => db.Execute("SELECT 1"));
            Assert.Throws<ObjectDisposedException>(() => db.Query("SELECT 1"));
            Assert.Throws<ObjectDisposedException>(() => db.BeginTransaction());
        }
    }
}
