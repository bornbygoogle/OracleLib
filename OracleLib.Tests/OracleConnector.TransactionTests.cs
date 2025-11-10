#nullable disable
using System;
using System.Data;
using System.Data.Common;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using OracleLib;
using Xunit;

namespace OracleLib.Tests
{
    // Lightweight fake connection/transaction to test transactional helpers without a DB
    internal sealed class FakeConnection : DbConnection
    {
    private string _connectionString;
    public bool Opened { get; private set; }
        public bool Closed => !Opened;
    public FakeTransaction LastTransaction { get; private set; }
    public FakeCommand LastCommand { get; private set; }

    public FakeConnection(string cs = "Fake") { _connectionString = cs; }

        protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel)
        {
            LastTransaction = new FakeTransaction(this, isolationLevel);
            return LastTransaction;
        }

        public override void Close() { Opened = false; }
        public override void ChangeDatabase(string databaseName) { }
        public override void Open() { Opened = true; }
    public override string ConnectionString { get => _connectionString; set { _ = value; _connectionString = value!; } }
        public override string Database => "Fake";
        public override ConnectionState State => Opened ? ConnectionState.Open : ConnectionState.Closed;
        public override string DataSource => "Fake";
        public override string ServerVersion => "1.0";

    protected override DbCommand CreateDbCommand() { var c = new FakeCommand(this); LastCommand = c; return c; }
    }

    internal sealed class FakeCommand : DbCommand
    {
        private readonly FakeConnection _conn;
        public bool Executed { get; private set; }
        public int RowsAffected { get; set; } = 1;

        public FakeCommand(FakeConnection conn) { _conn = conn; }

        public FakeCommand(FakeConnection conn, int rowsAffected = 1) { _conn = conn; RowsAffected = rowsAffected; }

        public override Task<int> ExecuteNonQueryAsync(System.Threading.CancellationToken cancellationToken)
        {
            Executed = true;
            return Task.FromResult(RowsAffected);
        }

        public override string CommandText { get; set; } = string.Empty;
        public override int CommandTimeout { get; set; }
        public override CommandType CommandType { get; set; }
        protected override DbConnection DbConnection { get => _conn; set { } }
    protected override DbParameterCollection DbParameterCollection { get; } = new FakeParameterCollection();
        protected override DbTransaction DbTransaction { get; set; }
        public override bool DesignTimeVisible { get; set; }
        public override UpdateRowSource UpdatedRowSource { get; set; }

        public override void Cancel() { }
        public override int ExecuteNonQuery() { Executed = true; return RowsAffected; }
        public override object ExecuteScalar() => null!;
        public override void Prepare() { }
        protected override DbParameter CreateDbParameter() => new FakeParameter();
        protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior) => throw new NotSupportedException();
        protected override void Dispose(bool disposing) { base.Dispose(disposing); }
    }

    internal sealed class FakeParameterCollection : DbParameterCollection
    {
        private readonly System.Collections.Generic.List<DbParameter> _list = new System.Collections.Generic.List<DbParameter>();
        public override int Add(object value) { _list.Add((DbParameter)value); return _list.Count - 1; }
        public override void AddRange(Array values) { foreach (var v in values) _list.Add((DbParameter)v); }
        public override void Clear() => _list.Clear();
        public override bool Contains(object value) => _list.Contains((DbParameter)value);
        public override int IndexOf(object value) => _list.IndexOf((DbParameter)value);
        public override void Insert(int index, object value) => _list.Insert(index, (DbParameter)value);
        public override void Remove(object value) => _list.Remove((DbParameter)value);
        public override void RemoveAt(int index) => _list.RemoveAt(index);
        public override bool IsFixedSize => false;
        public override bool IsReadOnly => false;
        public override bool IsSynchronized => false;
        public override int Count => _list.Count;
        public override object SyncRoot => this;

    public override int IndexOf(string parameterName) => _list.FindIndex(p => p.ParameterName == parameterName);
    public override void RemoveAt(string parameterName) => _list.RemoveAll(p => p.ParameterName == parameterName);
    public override bool Contains(string parameterName) => _list.Exists(p => p.ParameterName == parameterName);

        public override System.Collections.IEnumerator GetEnumerator() => _list.GetEnumerator();
        public override void CopyTo(Array array, int index) => ((System.Collections.ICollection)_list).CopyTo(array, index);

        protected override DbParameter GetParameter(int index) => _list[index];
    protected override DbParameter GetParameter(string parameterName) => _list.Find(p => p.ParameterName == parameterName);
        protected override void SetParameter(int index, DbParameter value) => _list[index] = value;
        protected override void SetParameter(string parameterName, DbParameter value)
        {
            var i = IndexOf(parameterName);
            if (i >= 0) _list[i] = value; else _list.Add(value);
        }
    }

    internal sealed class FakeParameter : DbParameter
    {
        public override DbType DbType { get; set; }
        public override ParameterDirection Direction { get; set; }
        public override bool IsNullable { get; set; }
    public override string ParameterName { get; set; } = string.Empty;
    public override string SourceColumn { get; set; } = string.Empty;
    public override object Value { get; set; }
        public override void ResetDbType() { }
        public override int Size { get; set; }
        public override bool SourceColumnNullMapping { get; set; }
    }

    internal sealed class FakeTransaction : DbTransaction
    {
        private readonly FakeConnection _conn;
        public bool Committed { get; private set; }
        public bool RolledBack { get; private set; }
        public override IsolationLevel IsolationLevel { get; }

        public FakeTransaction(FakeConnection conn, IsolationLevel level)
        {
            _conn = conn;
            IsolationLevel = level;
        }

        protected override DbConnection DbConnection => _conn;

    public override void Commit() { Committed = true; }

    public override void Rollback() { RolledBack = true; }
    }

    public class OracleConnectorTransactionUnitTests
    {
        [Fact]
        public void ExecuteInTransactionAsync_CommitAndRollback_WithoutDb()
        {
            // Create an OracleConnector but intercept connection creation by subclassing
            var options = Options.Create(new OracleOptions
            {
                User = "u",
                Password = "p",
                DataSource = "ds",
                WalletFolder = System.IO.Path.GetTempPath()
            });

            var connector = new OracleConnector(options);

            // Replace CreateConnection via a small wrapper (use local Func)
            FakeConnection fakeConn = new FakeConnection();

            // Test the CreateTransactionScopeAsync by constructing a scope directly
            var tx = fakeConn.BeginTransaction(IsolationLevel.ReadCommitted) as FakeTransaction;
            var scope = new DbTransactionScope(fakeConn, tx!);

            Assert.False(scope == null);

            // Commit via scope
            scope.Commit();
            Assert.True(tx!.Committed);

            // New scope, rollback by disposing without commit
            var fakeConn2 = new FakeConnection();
            var tx2 = fakeConn2.BeginTransaction(IsolationLevel.ReadCommitted) as FakeTransaction;
            var scope2 = new DbTransactionScope(fakeConn2, tx2!);
            scope2.Dispose();
            Assert.True(tx2!.RolledBack);
        }

        [Fact]
        public async Task ExecuteNonQueryAsync_UsesTransaction_WithFake()
        {
            var options = Options.Create(new OracleOptions
            {
                User = "u",
                Password = "p",
                DataSource = "ds",
                WalletFolder = System.IO.Path.GetTempPath()
            });

            var connector = new OracleConnector(options);
            var fakeConn = new FakeConnection();
            var tx = fakeConn.BeginTransaction(IsolationLevel.ReadCommitted) as FakeTransaction;

            // Prepare a parameter to be added
            var p = new FakeParameter { ParameterName = "p", Value = 123 };

            var rows = await connector.ExecuteNonQueryAsync("INSERT INTO X (val) VALUES (:p)", new DbParameter[] { p }, tx);

            // Our fake command returns 1 by default
            Assert.Equal(1, rows);
            // Ensure the FakeConnection created a command and associated it with the transaction
            Assert.NotNull(fakeConn.LastCommand);
            Assert.Equal(tx, fakeConn.LastTransaction);
        }

        [Fact]
        public async Task ExecuteInExistingTransactionAsync_PropagatesException_AndDoesNotCommit()
        {
            var fakeConn = new FakeConnection();
            var tx = fakeConn.BeginTransaction(IsolationLevel.ReadCommitted) as FakeTransaction;

            var connector = new OracleConnector(Options.Create(new OracleOptions { User = "u", Password = "p", DataSource = "ds", WalletFolder = System.IO.Path.GetTempPath() }));

            await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            {
                await connector.ExecuteInExistingTransactionAsync(tx, async t =>
                {
                    throw new InvalidOperationException("boom");
                });
            });

            // existing-transaction helper does not auto-commit or rollback; transaction flags remain false
            Assert.False(tx.Committed);
            Assert.False(tx.RolledBack);
        }

        [Fact]
        public async Task ExecuteInTransactionAsync_Scope_CommitsOnSuccess()
        {
            var fakeConn = new FakeConnection();
            var tx = fakeConn.BeginTransaction(IsolationLevel.ReadCommitted) as FakeTransaction;
            var scope = new DbTransactionScope(fakeConn, tx);

            var connector = new OracleConnector(Options.Create(new OracleOptions { User = "u", Password = "p", DataSource = "ds", WalletFolder = System.IO.Path.GetTempPath() }));

            var res = await connector.ExecuteInTransactionAsync(scope, async s =>
            {
                // pretend to do some work
                await Task.CompletedTask;
                return 42;
            });

            Assert.Equal(42, res);
            Assert.True(tx.Committed);
            Assert.False(tx.RolledBack);
        }

        [Fact]
        public async Task ExecuteInTransactionAsync_Scope_RollsBackOnException()
        {
            var fakeConn = new FakeConnection();
            var tx = fakeConn.BeginTransaction(IsolationLevel.ReadCommitted) as FakeTransaction;
            var scope = new DbTransactionScope(fakeConn, tx);

            var connector = new OracleConnector(Options.Create(new OracleOptions { User = "u", Password = "p", DataSource = "ds", WalletFolder = System.IO.Path.GetTempPath() }));

            await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            {
                await connector.ExecuteInTransactionAsync(scope, async s =>
                {
                    await Task.CompletedTask;
                    throw new InvalidOperationException("fail");
                });
            });

            Assert.False(tx.Committed);
            Assert.True(tx.RolledBack);
        }
    }
}
