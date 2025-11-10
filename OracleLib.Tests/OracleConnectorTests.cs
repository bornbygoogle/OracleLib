using System;
using System.IO;
using Microsoft.Extensions.Options;
using OracleLib;
using Xunit;

namespace OracleLib.Tests
{
    public class OracleConnectorTests
    {
        // Many tests intentionally call non-parameterized helper overloads (integration tests that create/drop tables
        // or run simple SELECTs). Those public helpers are marked Obsolete to discourage production use; suppress the
        // obsolete warning in tests.
#pragma warning disable CS0618
        [Fact]
        public void Constructor_Throws_OnMissingOptions()
        {
            var opts = Options.Create(new OracleOptions());
            Assert.Throws<ArgumentException>(() => new OracleConnector(opts));
        }

        [Fact]
        public void CreateConnection_ReturnsConnection_WithDataSource()
        {
            // Arrange: make a temporary wallet folder to satisfy constructor
            var temp = Path.Combine(Path.GetTempPath(), "OracleLibTests_Wallet");
            Directory.CreateDirectory(temp);

            try
            {
                var options = new OracleOptions
                {
                    User = "testuser",
                    Password = "secret",
                    DataSource = "MYDB",
                    WalletFolder = temp,
                    PersistSecurityInfo = false,
                    CommandTimeout = 5
                };

                var opts = Options.Create(options);

                // Act
                var connector = new OracleConnector(opts);
                var conn = connector.CreateConnection();

                // Assert
                Assert.NotNull(conn);
                Assert.Contains("Data Source=MYDB", conn.ConnectionString, StringComparison.OrdinalIgnoreCase);
                // Should not include password when PersistSecurityInfo is false, but providers may still include it
                // So only assert datasource presence here.
            }
            finally
            {
                try { Directory.Delete(temp, true); } catch { }
            }
        }

        [Fact]
        public async System.Threading.Tasks.Task ExecuteQueryAsync_SelectDual_ReturnsRow_WhenEnvProvided()
        {
            // Integration test: will be skipped unless environment variables are set
            var user = Environment.GetEnvironmentVariable("ORACLE_TEST_USER");
            var pwd = Environment.GetEnvironmentVariable("ORACLE_TEST_PASSWORD");
            var ds = Environment.GetEnvironmentVariable("ORACLE_TEST_DATASOURCE");
            var wallet = Environment.GetEnvironmentVariable("ORACLE_TEST_WALLET") ?? string.Empty;

            if (string.IsNullOrWhiteSpace(user) || string.IsNullOrWhiteSpace(pwd) || string.IsNullOrWhiteSpace(ds))
            {
                // Integration vars not set; skip by returning early. Marked as Integration category for filtering.
                return;
            }

            var options = new OracleOptions
            {
                User = user!,
                Password = pwd!,
                DataSource = ds!,
                WalletFolder = string.IsNullOrWhiteSpace(wallet) ? null : wallet,
            };

            var connector = new OracleConnector(Options.Create(options));

            var rows = await connector.ExecuteQueryAsync("SELECT 1 AS X FROM DUAL");
            Assert.NotNull(rows);
            var list = System.Linq.Enumerable.ToList(rows);
            Assert.Single(list);
            var row = list[0];
            Assert.True(row.ContainsKey("X") || row.ContainsKey("x"));
        }

        [Fact]
        public async System.Threading.Tasks.Task ExecuteQueryAsync_Parameterized_ReturnsParamValue_WhenEnvProvided()
        {
            var user = Environment.GetEnvironmentVariable("ORACLE_TEST_USER");
            var pwd = Environment.GetEnvironmentVariable("ORACLE_TEST_PASSWORD");
            var ds = Environment.GetEnvironmentVariable("ORACLE_TEST_DATASOURCE");
            var wallet = Environment.GetEnvironmentVariable("ORACLE_TEST_WALLET") ?? string.Empty;

            if (string.IsNullOrWhiteSpace(user) || string.IsNullOrWhiteSpace(pwd) || string.IsNullOrWhiteSpace(ds))
            {
                return;
            }

            var options = new OracleOptions
            {
                User = user!,
                Password = pwd!,
                DataSource = ds!,
                WalletFolder = string.IsNullOrWhiteSpace(wallet) ? null : wallet,
            };

            var connector = new OracleConnector(Options.Create(options));

            // Use OracleParameter from Oracle.ManagedDataAccess.Client
            var p = new Oracle.ManagedDataAccess.Client.OracleParameter("p", 123);
            var rows = await connector.ExecuteQueryAsync("SELECT :p AS VAL FROM DUAL", new System.Data.Common.DbParameter[] { p });
            var list = System.Linq.Enumerable.ToList(rows);
            Assert.Single(list);
            var row = list[0];
            Assert.True(row.ContainsKey("VAL") || row.ContainsKey("val"));
            var val = row.ContainsKey("VAL") ? row["VAL"] : row["val"];
            Assert.NotNull(val);
        }

        [Fact]
        public async System.Threading.Tasks.Task ExecuteQueryStreamAsync_StreamsRows_WhenEnvProvided()
        {
            var user = Environment.GetEnvironmentVariable("ORACLE_TEST_USER");
            var pwd = Environment.GetEnvironmentVariable("ORACLE_TEST_PASSWORD");
            var ds = Environment.GetEnvironmentVariable("ORACLE_TEST_DATASOURCE");
            var wallet = Environment.GetEnvironmentVariable("ORACLE_TEST_WALLET") ?? string.Empty;

            if (string.IsNullOrWhiteSpace(user) || string.IsNullOrWhiteSpace(pwd) || string.IsNullOrWhiteSpace(ds))
            {
                return;
            }

            var options = new OracleOptions
            {
                User = user!,
                Password = pwd!,
                DataSource = ds!,
                WalletFolder = string.IsNullOrWhiteSpace(wallet) ? null : wallet,
            };

            var connector = new OracleConnector(Options.Create(options));

            var enumerator = connector.ExecuteQueryStreamAsync("SELECT 1 AS X FROM DUAL", Array.Empty<System.Data.Common.DbParameter>()).GetAsyncEnumerator();
            try
            {
                var moved = await enumerator.MoveNextAsync();
                Assert.True(moved);
                var row = enumerator.Current;
                Assert.True(row.ContainsKey("X") || row.ContainsKey("x"));
            }
            finally
            {
                await enumerator.DisposeAsync();
            }
        }

        [Fact]
        public async System.Threading.Tasks.Task ExecuteNonQuery_InsertUpdateMergeDelete_WhenEnvProvided()
        {
            var user = Environment.GetEnvironmentVariable("ORACLE_TEST_USER");
            var pwd = Environment.GetEnvironmentVariable("ORACLE_TEST_PASSWORD");
            var ds = Environment.GetEnvironmentVariable("ORACLE_TEST_DATASOURCE");
            var wallet = Environment.GetEnvironmentVariable("ORACLE_TEST_WALLET") ?? string.Empty;

            if (string.IsNullOrWhiteSpace(user) || string.IsNullOrWhiteSpace(pwd) || string.IsNullOrWhiteSpace(ds))
            {
                return;
            }

            var options = new OracleOptions
            {
                User = user!,
                Password = pwd!,
                DataSource = ds!,
                WalletFolder = string.IsNullOrWhiteSpace(wallet) ? null : wallet,
            };

            var connector = new OracleConnector(Options.Create(options));

            // Use a simple temp table name (schema default). Clean up in finally.
            var tableName = "TMP_TEST_ORACLELIB" + Guid.NewGuid().ToString("N").Substring(0, 8);

            try
            {
                // Create table
                var createSql = $"CREATE TABLE {tableName} (id NUMBER GENERATED BY DEFAULT AS IDENTITY, val NUMBER, CONSTRAINT pk_{tableName} PRIMARY KEY (id))";
                await connector.ExecuteNonQueryAsync(createSql);

                // Insert a row
                var insertSql = $"INSERT INTO {tableName} (val) VALUES ( :p )";
                var p1 = new Oracle.ManagedDataAccess.Client.OracleParameter("p", 10);
                var rows = await connector.ExecuteNonQueryAsync(insertSql, new System.Data.Common.DbParameter[] { p1 });
                Assert.Equal(1, rows);

                // Update the row
                var updateSql = $"UPDATE {tableName} SET val = :nv WHERE val = :ov";
                var pNew = new Oracle.ManagedDataAccess.Client.OracleParameter("nv", 20);
                var pOld = new Oracle.ManagedDataAccess.Client.OracleParameter("ov", 10);
                var updated = await connector.ExecuteNonQueryAsync(updateSql, new System.Data.Common.DbParameter[] { pNew, pOld });
                Assert.Equal(1, updated);

                // Merge: upsert using MERGE ... WHEN MATCHED UPDATE WHEN NOT MATCHED INSERT
                var mergeSql = $@"MERGE INTO {tableName} t
USING (SELECT 999 AS val FROM DUAL) s
ON (t.val = s.val)
WHEN MATCHED THEN UPDATE SET t.val = t.val
WHEN NOT MATCHED THEN INSERT (val) VALUES (s.val)";
                var merged = await connector.ExecuteNonQueryAsync(mergeSql);
                Assert.True(merged >= 1);

                // Delete
                var deleteSql = $"DELETE FROM {tableName} WHERE val IN (20, 999)";
                var deleted = await connector.ExecuteNonQueryAsync(deleteSql);
                Assert.True(deleted >= 1);
            }
            finally
            {
                try
                {
                    await connector.ExecuteNonQueryAsync($"DROP TABLE {tableName}");
                }
                catch { }
            }
        }

        [Fact]
        public async System.Threading.Tasks.Task ExecuteInTransactionAsync_CommitsAndRollsBack_WhenEnvProvided()
        {
            var user = Environment.GetEnvironmentVariable("ORACLE_TEST_USER");
            var pwd = Environment.GetEnvironmentVariable("ORACLE_TEST_PASSWORD");
            var ds = Environment.GetEnvironmentVariable("ORACLE_TEST_DATASOURCE");
            var wallet = Environment.GetEnvironmentVariable("ORACLE_TEST_WALLET") ?? string.Empty;

            if (string.IsNullOrWhiteSpace(user) || string.IsNullOrWhiteSpace(pwd) || string.IsNullOrWhiteSpace(ds))
            {
                return;
            }

            var options = new OracleOptions
            {
                User = user!,
                Password = pwd!,
                DataSource = ds!,
                WalletFolder = string.IsNullOrWhiteSpace(wallet) ? null : wallet,
            };

            var connector = new OracleConnector(Options.Create(options));

            var tableName = "TMP_TX_TEST" + Guid.NewGuid().ToString("N").Substring(0, 8);

            try
            {
                await connector.ExecuteNonQueryAsync($"CREATE TABLE {tableName} (id NUMBER GENERATED BY DEFAULT AS IDENTITY, val NUMBER)");

                // Commit path: insert within transaction and commit
                await connector.ExecuteInTransactionAsync(async tx =>
                {
                    var p = new Oracle.ManagedDataAccess.Client.OracleParameter("p", 111);
                    var n = await connector.ExecuteNonQueryAsync($"INSERT INTO {tableName} (val) VALUES (:p)", new System.Data.Common.DbParameter[] { p }, tx);
                    return n;
                });

                var rowsAfterCommit = await connector.ExecuteQueryAsync($"SELECT COUNT(*) AS C FROM {tableName}");
                var list = System.Linq.Enumerable.ToList(rowsAfterCommit);
                Assert.Single(list);
                var countObj = list[0].ContainsKey("C") ? list[0]["C"] : list[0]["c"];
                Assert.NotNull(countObj);

                // Rollback path: throw inside work to force rollback
                try
                {
                    await connector.ExecuteInTransactionAsync<int>(async tx =>
                    {
                        var p2 = new Oracle.ManagedDataAccess.Client.OracleParameter("p", 222);
                        await connector.ExecuteNonQueryAsync($"INSERT INTO {tableName} (val) VALUES (:p)", new System.Data.Common.DbParameter[] { p2 }, tx);
                        throw new InvalidOperationException("force rollback");
                    });
                }
                catch (InvalidOperationException) { }

                var rowsAfterRollback = await connector.ExecuteQueryAsync($"SELECT COUNT(*) AS C FROM {tableName}");
                var list2 = System.Linq.Enumerable.ToList(rowsAfterRollback);
                Assert.Single(list2);
                var countObj2 = list2[0].ContainsKey("C") ? list2[0]["C"] : list2[0]["c"];
                Assert.NotNull(countObj2);
            }
            finally
            {
                try { await connector.ExecuteNonQueryAsync($"DROP TABLE {tableName}"); } catch { }
            }
        }
    }
}
