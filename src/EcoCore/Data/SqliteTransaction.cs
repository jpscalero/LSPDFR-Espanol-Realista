using System;
using System.Collections.Generic;
using System.Data.SQLite;
using EcoCore.API;

namespace EcoCore.Data
{
    /// <summary>Transaction wrapper. Disposing without Commit rolls back and releases the database lock.</summary>
    internal sealed class SqliteTransaction : IEcoTransaction
    {
        private readonly SqliteDatabase _database;
        private readonly SQLiteTransaction _transaction;
        private bool _completed;
        private bool _disposed;

        internal SqliteTransaction(SqliteDatabase database, SQLiteTransaction transaction)
        {
            _database = database;
            _transaction = transaction;
        }

        public int Execute(string sql, IReadOnlyDictionary<string, object> parameters = null)
        {
            EnsureActive();
            return _database.ExecuteCore(_transaction, sql, parameters);
        }

        public IReadOnlyList<EcoRow> Query(string sql, IReadOnlyDictionary<string, object> parameters = null)
        {
            EnsureActive();
            return _database.QueryCore(_transaction, sql, parameters);
        }

        public object Scalar(string sql, IReadOnlyDictionary<string, object> parameters = null)
        {
            EnsureActive();
            return _database.ScalarCore(_transaction, sql, parameters);
        }

        public T Scalar<T>(string sql, IReadOnlyDictionary<string, object> parameters = null)
        {
            EnsureActive();
            return EcoConvert.To<T>(_database.ScalarCore(_transaction, sql, parameters), "scalar");
        }

        public void Commit()
        {
            EnsureNotCompleted();
            try
            {
                _transaction.Commit();
            }
            finally
            {
                Release();
            }
        }

        public void Rollback()
        {
            EnsureNotCompleted();
            try
            {
                _transaction.Rollback();
            }
            finally
            {
                Release();
            }
        }

        private void Release()
        {
            if (_completed) return;
            _completed = true;
            try { _transaction.Dispose(); }
            finally { _database.CompleteTransaction(); }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            if (!_completed)
            {
                _completed = true;
                try { _transaction.Rollback(); }
                catch { }
                try { _transaction.Dispose(); }
                finally { _database.CompleteTransaction(); }
            }
        }

        private void EnsureActive()
        {
            if (_disposed || _completed) throw new InvalidOperationException("The transaction is already completed.");
        }

        private void EnsureNotCompleted()
        {
            if (_disposed || _completed) throw new InvalidOperationException("The transaction is already completed.");
        }
    }
}
