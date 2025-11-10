using System;
using System.Data.Common;
using System.Threading.Tasks;

namespace OracleLib
{
    // A simple transaction scope that owns a connection and a transaction.
    // Caller must call Commit() to commit; Dispose will rollback if not committed.
    public sealed class DbTransactionScope : IAsyncDisposable, IDisposable
    {
        public DbConnection Connection { get; }
        public DbTransaction Transaction { get; }

        private bool _completed;

        public DbTransactionScope(DbConnection connection, DbTransaction transaction)
        {
            Connection = connection ?? throw new ArgumentNullException(nameof(connection));
            Transaction = transaction ?? throw new ArgumentNullException(nameof(transaction));
        }

        public void Commit()
        {
            Transaction.Commit();
            _completed = true;
        }

        public void Rollback()
        {
            try { Transaction.Rollback(); } catch { }
            _completed = true;
        }

        public void Dispose()
        {
            if (!_completed)
            {
                try { Transaction.Rollback(); } catch { }
            }
            try { Transaction.Dispose(); } catch { }
            try { Connection.Dispose(); } catch { }
        }

        public async ValueTask DisposeAsync()
        {
            if (!_completed)
            {
                try { Transaction.Rollback(); } catch { }
            }
            try { Transaction.Dispose(); } catch { }
            try { await Connection.DisposeAsync(); } catch { }
        }
    }
}
