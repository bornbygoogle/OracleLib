#nullable disable
using System;
using System.Data;
using System.Collections.Generic;
using System.Data.Common;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using OracleLib;
using Oracle.ManagedDataAccess.Client;
using Xunit;

namespace OracleLib.Tests
{
    internal class CapturingCommand : DbCommand
    {
        public List<DbParameter> CapturedParameters { get; } = new();
        protected override DbParameter CreateDbParameter() => new OracleParameter();
        public override string CommandText { get; set; } = string.Empty;
        public override int CommandTimeout { get; set; }
        public override System.Data.CommandType CommandType { get; set; }
        public override bool DesignTimeVisible { get; set; }
    protected override DbConnection DbConnection { get; set; }
    protected override DbParameterCollection DbParameterCollection { get; } = new CaptureParameterCollection();
    // Expose the parameter collection publicly for tests
    public DbParameterCollection PublicParameters => DbParameterCollection;
    protected override DbTransaction DbTransaction { get; set; }
        public override UpdateRowSource UpdatedRowSource { get; set; }
        public override void Cancel() { }
        public override int ExecuteNonQuery() => 1;
    public override object ExecuteScalar() => null;
        public override void Prepare() { }
        protected override DbDataReader ExecuteDbDataReader(System.Data.CommandBehavior behavior) => throw new NotSupportedException();
        protected override Task<DbDataReader> ExecuteDbDataReaderAsync(System.Data.CommandBehavior behavior, System.Threading.CancellationToken cancellationToken) => throw new NotSupportedException();

        private class CaptureParameterCollection : DbParameterCollection
        {
            private readonly List<DbParameter> _list = new();
            public override int Count => _list.Count;
            public override object SyncRoot => new object();
            public override int Add(object value) { _list.Add((DbParameter)value); return _list.Count - 1; }
            public override void AddRange(Array values) => throw new NotSupportedException();
            public override void Clear() => _list.Clear();
            public override bool Contains(object value) => _list.Contains((DbParameter)value);
            public override bool Contains(string value) => _list.Exists(p => p.ParameterName == value);
            public override void CopyTo(Array array, int index) => _list.CopyTo((DbParameter[])array, index);
            public override System.Collections.IEnumerator GetEnumerator() => _list.GetEnumerator();
            protected override DbParameter GetParameter(int index) => _list[index];
            protected override DbParameter GetParameter(string parameterName) => _list.Find(p => p.ParameterName == parameterName)!;
            public override int IndexOf(object value) => _list.IndexOf((DbParameter)value);
            public override int IndexOf(string parameterName) => _list.FindIndex(p => p.ParameterName == parameterName);
            public override void Insert(int index, object value) => _list.Insert(index, (DbParameter)value);
            public override void Remove(object value) => _list.Remove((DbParameter)value);
            public override void RemoveAt(int index) => _list.RemoveAt(index);
            public override void RemoveAt(string parameterName) => _list.RemoveAll(p => p.ParameterName == parameterName);
            protected override void SetParameter(int index, DbParameter value) => _list[index] = value;
            protected override void SetParameter(string parameterName, DbParameter value) { var i = _list.FindIndex(p => p.ParameterName == parameterName); if (i >= 0) _list[i] = value; else _list.Add(value); }
        }
    }

    internal class TestableConnector : OracleConnector
    {
        private readonly DbCommand _cmdToReturn;
        public TestableConnector(Microsoft.Extensions.Options.IOptions<OracleOptions> opts, DbCommand cmdToReturn) : base(opts) { _cmdToReturn = cmdToReturn; }
        protected override DbCommand CreateCommand(DbConnection connection) => _cmdToReturn;
    }

    public class CommandParameterCaptureTests
    {
        [Fact]
        public async Task ExecuteNonQueryAsync_AddsParameters_ToCommand()
        {
            var opts = new OracleOptions { User = "u", Password = "p", DataSource = "d", WalletFolder = System.IO.Path.GetTempPath() };
            var capturingCmd = new CapturingCommand();
            var connector = new TestableConnector(Options.Create(opts), capturingCmd);

            var p = connector.CreateParameter("p", 1);
            var affected = await connector.ExecuteNonQueryAsync("UPDATE T SET X=1", new DbParameter[] { p });
            Assert.Equal(1, affected);
            // underlying command's parameter collection should contain our parameter
            Assert.True(capturingCmd.PublicParameters.Count >= 1);
        }

        [Fact]
        public async Task ExecuteQueryAsync_AddsParameters_ToCommand()
        {
            var opts = new OracleOptions { User = "u", Password = "p", DataSource = "d", WalletFolder = System.IO.Path.GetTempPath() };
            var capturingCmd = new CapturingCommand();
            var connector = new TestableConnector(Options.Create(opts), capturingCmd);

            var p = connector.CreateParameter("p", 1);
            var rows = await connector.ExecuteQueryAsync("SELECT 1 FROM DUAL", new DbParameter[] { p });
            Assert.NotNull(rows);
            Assert.True(capturingCmd.PublicParameters.Count >= 1);
        }
    }
}
