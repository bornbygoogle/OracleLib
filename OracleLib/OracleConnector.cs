using System;
using System.Collections.Generic;
using System.Data.Common;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
// Logging types referenced by fully-qualified names to avoid requiring an explicit using when the package isn't referenced.
using Oracle.ManagedDataAccess.Client;
using Microsoft.Extensions.Logging;

namespace OracleLib
{
    public interface IOracleConnector
    {
        OracleConnection CreateConnection();
        Task<OracleConnection> CreateOpenConnectionAsync(CancellationToken cancellationToken = default);

        Task<IEnumerable<IDictionary<string, object>>> ExecuteQueryAsync(string sql, CancellationToken cancellationToken = default);

        // Parameterized query overload
        Task<IEnumerable<IDictionary<string, object>>> ExecuteQueryAsync(string sql, IEnumerable<DbParameter> parameters, CancellationToken cancellationToken = default);

        // Execute a non-query command (INSERT/UPDATE/DELETE/MERGE) and return number of affected rows
        Task<int> ExecuteNonQueryAsync(string sql, CancellationToken cancellationToken = default);

        // Parameterized non-query overload
        Task<int> ExecuteNonQueryAsync(string sql, IEnumerable<DbParameter> parameters, CancellationToken cancellationToken = default);

        // Execute non-query using an existing transaction
        Task<int> ExecuteNonQueryAsync(string sql, IEnumerable<DbParameter> parameters, DbTransaction? transaction, CancellationToken cancellationToken = default);

        // Stream results asynchronously to avoid buffering large result sets in memory.
        IAsyncEnumerable<IDictionary<string, object>> ExecuteQueryStreamAsync(string sql, IEnumerable<DbParameter> parameters, CancellationToken cancellationToken = default);

        // Generic mapper that maps each row to T using a user-provided mapper delegate.
        IAsyncEnumerable<T> ExecuteQueryStreamAsync<T>(string sql, IEnumerable<DbParameter> parameters, Func<DbDataReader, T> mapRow, CancellationToken cancellationToken = default);

        // Begin a transaction. Caller must dispose the returned transaction which holds the connection open.
        Task<DbTransaction> BeginTransactionAsync(System.Data.IsolationLevel isolationLevel = System.Data.IsolationLevel.ReadCommitted, CancellationToken cancellationToken = default);

    // Convenience helper: run a delegate inside a transaction and commit/rollback automatically
    Task<T> ExecuteInTransactionAsync<T>(Func<DbTransaction, Task<T>> work, System.Data.IsolationLevel isolationLevel = System.Data.IsolationLevel.ReadCommitted, CancellationToken cancellationToken = default);

    Task ExecuteInTransactionAsync(Func<DbTransaction, Task> work, System.Data.IsolationLevel isolationLevel = System.Data.IsolationLevel.ReadCommitted, CancellationToken cancellationToken = default);

    // Overload that passes both connection and transaction to the delegate
    Task<T> ExecuteInTransactionAsync<T>(Func<DbConnection, DbTransaction, Task<T>> work, System.Data.IsolationLevel isolationLevel = System.Data.IsolationLevel.ReadCommitted, CancellationToken cancellationToken = default);

    Task ExecuteInTransactionAsync(Func<DbConnection, DbTransaction, Task> work, System.Data.IsolationLevel isolationLevel = System.Data.IsolationLevel.ReadCommitted, CancellationToken cancellationToken = default);

    // Return a disposable transaction scope owning the connection and transaction for advanced scenarios
    Task<DbTransactionScope> CreateTransactionScopeAsync(System.Data.IsolationLevel isolationLevel = System.Data.IsolationLevel.ReadCommitted, CancellationToken cancellationToken = default);

    // Convenience: provide the DbTransactionScope to the delegate and let the helper manage commit/rollback/dispose
    Task<T> ExecuteInTransactionAsync<T>(Func<DbTransactionScope, Task<T>> work, System.Data.IsolationLevel isolationLevel = System.Data.IsolationLevel.ReadCommitted, CancellationToken cancellationToken = default);

    Task ExecuteInTransactionAsync(Func<DbTransactionScope, Task> work, System.Data.IsolationLevel isolationLevel = System.Data.IsolationLevel.ReadCommitted, CancellationToken cancellationToken = default);

    // Execute against an existing transaction (do not dispose connection)
    Task<T> ExecuteInExistingTransactionAsync<T>(DbTransaction transaction, Func<DbTransaction, Task<T>> work, CancellationToken cancellationToken = default);

    Task ExecuteInExistingTransactionAsync(DbTransaction transaction, Func<DbTransaction, Task> work, CancellationToken cancellationToken = default);

    // Execute against an existing scope (scope will be committed/disposed by helper)
    Task<T> ExecuteInTransactionAsync<T>(DbTransactionScope scope, Func<DbTransactionScope, Task<T>> work, CancellationToken cancellationToken = default);

    Task ExecuteInTransactionAsync(DbTransactionScope scope, Func<DbTransactionScope, Task> work, CancellationToken cancellationToken = default);

        // Execute a scalar query (single value)
        Task<object?> ExecuteScalarAsync(string sql, IEnumerable<DbParameter>? parameters = null, CancellationToken cancellationToken = default);

        // Convenience helper: create a DbParameter appropriate for the provider
        DbParameter CreateParameter(string name, object? value);

        // Extended overload to specify DbType, size, direction, and numeric precision/scale where applicable
        DbParameter CreateParameter(string name, object? value, System.Data.DbType? dbType = null, int? size = null, System.Data.ParameterDirection? direction = null, byte? precision = null, byte? scale = null);
    }

    public class OracleConnector : IOracleConnector
    {
        private readonly OracleOptions _opts;
        private readonly string _wallet_folder;
        private readonly Microsoft.Extensions.Logging.ILogger? _logger;

        public OracleConnector(Microsoft.Extensions.Options.IOptions<OracleOptions> options, Microsoft.Extensions.Logging.ILogger<OracleConnector>? logger = null)
        {
            _opts = options?.Value ?? throw new ArgumentNullException(nameof(options));
            _logger = logger;

            if (string.IsNullOrWhiteSpace(_opts.User) || string.IsNullOrWhiteSpace(_opts.Password) || string.IsNullOrWhiteSpace(_opts.DataSource))
                throw new ArgumentException("OracleOptions: User, Password and DataSource are required.");

			// prefer provided wallet folder, otherwise try app base + "Wallet" / "OracleWallet"
            if (!string.IsNullOrWhiteSpace(_opts.WalletFolder))
            {
                _wallet_folder = _opts.WalletFolder!;
            }
            else
            {
                var runtimeFolder = AppContext.BaseDirectory;
                var candidate = Path.Combine(runtimeFolder, "Wallet");
				var candidate2 = Path.Combine(runtimeFolder, "OracleWallet");
                _wallet_folder = Directory.Exists(candidate) ? candidate 
                                                            : Directory.Exists(candidate2) ? candidate2
                                                                                           : runtimeFolder;
            }

            if (!Directory.Exists(_wallet_folder))
            {
                throw new DirectoryNotFoundException($"Wallet folder not found: {_wallet_folder}");
            }

            // Configure Oracle client to use the wallet files
            OracleConfiguration.TnsAdmin = _wallet_folder;
            OracleConfiguration.WalletLocation = _wallet_folder;
        }

        // Create a connection (not opened)
        public OracleConnection CreateConnection()
        {
            var builder = new OracleConnectionStringBuilder
            {
                UserID = _opts.User,
                Password = _opts.Password,
                DataSource = _opts.DataSource,
                PersistSecurityInfo = _opts.PersistSecurityInfo,
                Pooling = _opts.Pooling,
                MinPoolSize = _opts.MinPoolSize,
                // OracleConnectionStringBuilder does not expose ConnectionLifetime directly in this provider.
                // Connection timeout and pool sizes are configured below.
                ConnectionTimeout = _opts.ConnectionTimeout,
                MaxPoolSize = _opts.MaxPoolSize,
                ValidateConnection = _opts.ValidateConnection
            };

            if (_opts.StatementCacheSize > 0)
            {
                // OracleConnectionStringBuilder does not have a strongly-typed property for statement cache size in some versions.
                // Use the indexer to set provider-specific key if present.
                builder["Statement Cache Size"] = _opts.StatementCacheSize;
            }

            var cs = builder.ConnectionString;
            try { _logger?.LogDebug("OracleConnector.CreateConnection DataSource={DataSource} Pooling={Pooling} MaxPoolSize={MaxPoolSize}", _opts.DataSource, _opts.Pooling, _opts.MaxPoolSize); } catch { }
            return new OracleConnection(cs);
        }

        /// <summary>
        /// Create a DbParameter (OracleParameter) with the given name and value.
        /// This is a convenience helper to encourage parameterized queries.
        /// </summary>
        public DbParameter CreateParameter(string name, object? value)
        {
            return CreateParameter(name, value, dbType: null, size: null, direction: null);
        }

        public DbParameter CreateParameter(string name, object? value, System.Data.DbType? dbType = null, int? size = null, System.Data.ParameterDirection? direction = null)
        {
            return CreateParameter(name, value, dbType, size, direction, precision: null, scale: null);
        }

        public DbParameter CreateParameter(string name, object? value, System.Data.DbType? dbType = null, int? size = null, System.Data.ParameterDirection? direction = null, byte? precision = null, byte? scale = null)
        {
            if (string.IsNullOrWhiteSpace(name)) throw new ArgumentNullException(nameof(name));
            var paramName = name;
            var p = new OracleParameter(paramName, value ?? DBNull.Value);
            if (dbType.HasValue) p.DbType = dbType.Value;
            if (size.HasValue) p.Size = size.Value;
            if (direction.HasValue) p.Direction = direction.Value;
            if (precision.HasValue) p.Precision = precision.Value;
            if (scale.HasValue) p.Scale = scale.Value;
            return p;
        }

        public DbParameter CreateParameter<T>(string name, T? value)
        {
            return CreateParameter(name, (object?)value);
        }

        /// <summary>
        /// Create a parameter and optionally infer numeric precision/scale for decimal values.
        /// </summary>
        public DbParameter CreateParameter(string name, object? value, bool inferNumericPrecision)
        {
            if (!inferNumericPrecision || !_opts.InferNumericPrecisionEnabled)
                return CreateParameter(name, value);

            if (value is decimal dec)
            {
                var (p, s) = InferPrecisionScale(dec);
                p = (byte)Math.Min(p, _opts.InferNumericMaxPrecision);
                return CreateParameter(name, value, dbType: null, size: null, direction: null, precision: p, scale: s);
            }

            // For other numerics attempt to infer; on failure use configured fallbacks
            try
            {
                if (value == null)
                {
                    return CreateParameter(name, value, dbType: null, size: null, direction: null, precision: _opts.InferNumericDefaultPrecision, scale: _opts.InferNumericDefaultScale);
                }
                var inferred = InferPrecisionScale(value);
                var p = (byte)Math.Min(inferred.precision, _opts.InferNumericMaxPrecision);
                var s = inferred.scale;
                return CreateParameter(name, value, dbType: null, size: null, direction: null, precision: p, scale: s);
            }
            catch
            {
                return CreateParameter(name, value, dbType: null, size: null, direction: null, precision: _opts.InferNumericDefaultPrecision, scale: _opts.InferNumericDefaultScale);
            }
        }

        public DbParameter CreateParameter<T>(string name, T? value, bool inferNumericPrecision)
        {
            return CreateParameter(name, (object?)value, inferNumericPrecision);
        }

        private static (byte precision, byte scale) InferPrecisionScale(decimal v)
        {
            // scale is stored in the decimal bits
            var bits = decimal.GetBits(v);
            var scale = (bits[3] >> 16) & 0xFF;
            var abs = Math.Abs(v);
            var integerPart = decimal.Truncate(abs);
            int intDigits = 0;
            if (integerPart == 0) intDigits = 1;
            else
            {
                while (integerPart >= 1)
                {
                    integerPart /= 10;
                    intDigits++;
                }
            }
            int precision = intDigits + scale;
            if (precision < 1) precision = 1;
            if (precision > 38) precision = 38; // Oracle max precision for NUMBER
            return ((byte)precision, (byte)scale);
        }

        private static (byte precision, byte scale) InferPrecisionScale(object value)
        {
            if (value == null) return (1, 0);

            switch (value)
            {
                case decimal dec:
                    return InferPrecisionScale(dec);
                case double d:
                case float f:
                    try
                    {
                        var decv = Convert.ToDecimal(value);
                        return InferPrecisionScale(decv);
                    }
                    catch
                    {
                        // fall through to conservative default
                        return (38, 6);
                    }
                case sbyte sb:
                    return InferPrecisionScale((long)sb);
                case byte b:
                    return InferPrecisionScale((long)b);
                case short s:
                    return InferPrecisionScale((long)s);
                case ushort us:
                    return InferPrecisionScale((long)us);
                case int i:
                    return InferPrecisionScale((long)i);
                case uint ui:
                    return InferPrecisionScale((long)ui);
                case long l:
                    {
                        var abs = Math.Abs(l);
                        int digits = abs == 0 ? 1 : (int)Math.Floor(Math.Log10(abs) + 1);
                        int precision = digits;
                        if (precision > 38) precision = 38;
                        return ((byte)precision, 0);
                    }
                case ulong ul:
                    {
                        var abs = ul;
                        int digits = abs == 0 ? 1 : (int)Math.Floor(Math.Log10(abs) + 1);
                        int precision = digits;
                        if (precision > 38) precision = 38;
                        return ((byte)precision, 0);
                    }
                default:
                    return (1, 0);
            }
        }

        /// <summary>
        /// Create a DbCommand instance. Tests can override this to provide a fake command that captures parameters.
        /// </summary>
        protected virtual DbCommand CreateCommand(DbConnection connection)
        {
            return connection.CreateCommand();
        }

        // Open and return an open connection asynchronously
        public Task<OracleConnection> CreateOpenConnectionAsync()
            => CreateOpenConnectionAsync(CancellationToken.None);

        public async Task<OracleConnection> CreateOpenConnectionAsync(CancellationToken cancellationToken = default)
        {
            var conn = CreateConnection();
            var sw = Stopwatch.StartNew();
            try
            {
                await conn.OpenAsync(cancellationToken);
                sw.Stop();
                if (sw.ElapsedMilliseconds > 1000)
                {
                    _logger?.LogWarning("Oracle connection open took {Elapsed}ms to {DataSource}", sw.ElapsedMilliseconds, _opts.DataSource);
                }
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Failed to open Oracle connection to {DataSource}", _opts.DataSource);
                throw;
            }

            return conn;
        }

        // Execute a simple text query and return rows as dictionary<string, object>
        // Note: Prefer the parameterized overload below to avoid SQL injection.
        [Obsolete("Use the parameterized overload ExecuteQueryAsync(sql, parameters) to avoid SQL injection.")]
        public Task<IEnumerable<IDictionary<string, object>>> ExecuteQueryAsync(string sql)
            => ExecuteQueryAsync(sql, Array.Empty<DbParameter>());

        [Obsolete("Use the parameterized overload ExecuteQueryAsync(sql, parameters) to avoid SQL injection.")]
        public Task<IEnumerable<IDictionary<string, object>>> ExecuteQueryAsync(string sql, CancellationToken cancellationToken = default)
            => ExecuteQueryAsync(sql, Array.Empty<DbParameter>(), cancellationToken);

        // Parameterized query overload - safer and preferred for untrusted input
        public async Task<IEnumerable<IDictionary<string, object>>> ExecuteQueryAsync(string sql, IEnumerable<DbParameter> parameters, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(sql)) throw new ArgumentNullException(nameof(sql));
            await using var conn = await CreateOpenConnectionAsync(cancellationToken);
            using var cmd = CreateCommand(conn);
            cmd.CommandText = sql;
            cmd.CommandType = System.Data.CommandType.Text;

            // Apply configured command timeout (in seconds). 0 means infinite.
            cmd.CommandTimeout = _opts.CommandTimeout;

            // Oracle-specific tuning where available
            if (cmd is OracleCommand oCmd)
            {
                oCmd.BindByName = _opts.BindByName;

                if (_opts.FetchSize > 0)
                {
                    oCmd.FetchSize = _opts.FetchSize;
                }

                // Statement caching can be set on the connection level as a connection string property -
                // but some providers also expose a property. We set a connection-level property below when building.
            }

            if (parameters != null)
            {
                foreach (var p in parameters)
                {
                    if (p == null) continue;
                    cmd.Parameters.Add(p);
                }
            }

            using var reader = await cmd.ExecuteReaderAsync(cancellationToken);

            var results = new List<IDictionary<string, object>>();

            while (await reader.ReadAsync(cancellationToken))
            {
                var row = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < reader.FieldCount; i++)
                {
                    var name = reader.GetName(i);
                    var val = reader.IsDBNull(i) ? null! : reader.GetValue(i);
                    row[name] = val!;
                }
                results.Add(row);
            }

            return results;
        }

        // (removed wrapper) - the parameterized implementation above accepts a CancellationToken

        // Stream results to the caller to avoid buffering all rows in memory
        public async IAsyncEnumerable<IDictionary<string, object>> ExecuteQueryStreamAsync(string sql, IEnumerable<DbParameter> parameters, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(sql)) throw new ArgumentNullException(nameof(sql));
            await using var conn = await CreateOpenConnectionAsync(cancellationToken);
            using var cmd = CreateCommand(conn);
            cmd.CommandText = sql;
            cmd.CommandType = System.Data.CommandType.Text;
            cmd.CommandTimeout = _opts.CommandTimeout;

            if (cmd is OracleCommand oCmd)
            {
                oCmd.BindByName = _opts.BindByName;
                if (_opts.FetchSize > 0) oCmd.FetchSize = _opts.FetchSize;
            }

            if (parameters != null)
            {
                foreach (var p in parameters)
                {
                    if (p == null) continue;
                    cmd.Parameters.Add(p);
                }
            }

            using var reader = await cmd.ExecuteReaderAsync(cancellationToken);

            while (await reader.ReadAsync(cancellationToken))
            {
                var row = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < reader.FieldCount; i++)
                {
                    var name = reader.GetName(i);
                    var val = reader.IsDBNull(i) ? null! : reader.GetValue(i);
                    row[name] = val!;
                }
                yield return row;
            }
        }

        // (removed wrapper) - the streaming implementation above consumes the enumerator cancellation token

        public async IAsyncEnumerable<T> ExecuteQueryStreamAsync<T>(string sql, IEnumerable<DbParameter> parameters, Func<DbDataReader, T> mapRow, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(sql)) throw new ArgumentNullException(nameof(sql));
            if (mapRow == null) throw new ArgumentNullException(nameof(mapRow));
            await using var conn = await CreateOpenConnectionAsync(cancellationToken);
            using var cmd = CreateCommand(conn);
            cmd.CommandText = sql;
            cmd.CommandType = System.Data.CommandType.Text;
            cmd.CommandTimeout = _opts.CommandTimeout;

            if (cmd is OracleCommand oCmd)
            {
                oCmd.BindByName = _opts.BindByName;
                if (_opts.FetchSize > 0) oCmd.FetchSize = _opts.FetchSize;
            }

            if (parameters != null)
            {
                foreach (var p in parameters)
                {
                    if (p == null) continue;
                    cmd.Parameters.Add(p);
                }
            }

            using var reader = await cmd.ExecuteReaderAsync(cancellationToken);

            while (await reader.ReadAsync(cancellationToken))
            {
                yield return mapRow(reader);
            }
        }

        // (removed wrapper) - the generic streaming implementation above consumes the enumerator cancellation token

        // Execute scalar
        public async Task<object?> ExecuteScalarAsync(string sql, IEnumerable<DbParameter>? parameters = null, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(sql)) throw new ArgumentNullException(nameof(sql));
            await using var conn = await CreateOpenConnectionAsync(cancellationToken);
            using var cmd = CreateCommand(conn);
            cmd.CommandText = sql;
            cmd.CommandType = System.Data.CommandType.Text;
            cmd.CommandTimeout = _opts.CommandTimeout;

            if (cmd is OracleCommand oCmd)
            {
                oCmd.BindByName = _opts.BindByName;
                if (_opts.FetchSize > 0) oCmd.FetchSize = _opts.FetchSize;
            }

            if (parameters != null)
            {
                foreach (var p in parameters)
                {
                    if (p == null) continue;
                    cmd.Parameters.Add(p);
                }
            }

            var val = await cmd.ExecuteScalarAsync(cancellationToken);
            return val == DBNull.Value ? null : val;
        }

        // Execute a non-query (INSERT/UPDATE/DELETE/MERGE) and return the number of rows affected
        [Obsolete("Use the parameterized overload ExecuteNonQueryAsync(sql, parameters) to avoid SQL injection.")]
        public Task<int> ExecuteNonQueryAsync(string sql)
            => ExecuteNonQueryAsync(sql, Array.Empty<DbParameter>());

        [Obsolete("Use the parameterized overload ExecuteNonQueryAsync(sql, parameters) to avoid SQL injection.")]
        public Task<int> ExecuteNonQueryAsync(string sql, CancellationToken cancellationToken = default)
            => ExecuteNonQueryAsync(sql, Array.Empty<DbParameter>(), cancellationToken);

        public Task<int> ExecuteNonQueryAsync(string sql, IEnumerable<DbParameter> parameters)
            => ExecuteNonQueryAsync(sql, parameters, null, CancellationToken.None);

        public Task<int> ExecuteNonQueryAsync(string sql, IEnumerable<DbParameter> parameters, CancellationToken cancellationToken)
            => ExecuteNonQueryAsync(sql, parameters, null, cancellationToken);

        public async Task<int> ExecuteNonQueryAsync(string sql, IEnumerable<DbParameter> parameters, DbTransaction? transaction, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(sql)) throw new ArgumentNullException(nameof(sql));

            if (transaction != null)
            {
                if (transaction.Connection == null) throw new InvalidOperationException("Transaction has no associated connection.");
                    using var cmd = CreateCommand(transaction.Connection!);
                cmd.Transaction = transaction;
                cmd.CommandText = sql;
                cmd.CommandType = System.Data.CommandType.Text;
                cmd.CommandTimeout = _opts.CommandTimeout;

                if (cmd is OracleCommand oCmd)
                {
                    oCmd.BindByName = _opts.BindByName;
                    if (_opts.FetchSize > 0) oCmd.FetchSize = _opts.FetchSize;
                }

                if (parameters != null)
                {
                    foreach (var p in parameters)
                    {
                        if (p == null) continue;
                        cmd.Parameters.Add(p);
                    }
                }

                var result = await cmd.ExecuteNonQueryAsync(cancellationToken);
                return result;
            }

            await using var conn = await CreateOpenConnectionAsync(cancellationToken);
            using var cmd2 = CreateCommand(conn);
            cmd2.CommandText = sql;
            cmd2.CommandType = System.Data.CommandType.Text;
            cmd2.CommandTimeout = _opts.CommandTimeout;

            if (cmd2 is OracleCommand oCmd2)
            {
                oCmd2.BindByName = _opts.BindByName;
                if (_opts.FetchSize > 0) oCmd2.FetchSize = _opts.FetchSize;
            }

            if (parameters != null)
            {
                foreach (var p in parameters)
                {
                    if (p == null) continue;
                    cmd2.Parameters.Add(p);
                }
            }

            var result2 = await cmd2.ExecuteNonQueryAsync(cancellationToken);
            return result2;
        }

        public async Task<DbTransaction> BeginTransactionAsync(System.Data.IsolationLevel isolationLevel = System.Data.IsolationLevel.ReadCommitted, CancellationToken cancellationToken = default)
        {
            var conn = await CreateOpenConnectionAsync(cancellationToken);
            var tx = conn.BeginTransaction(isolationLevel);
            return tx;
        }

        // Execute a delegate inside a transaction scope, committing on success and rolling back on exception.
        public async Task<T> ExecuteInTransactionAsync<T>(Func<DbTransaction, Task<T>> work, System.Data.IsolationLevel isolationLevel = System.Data.IsolationLevel.ReadCommitted, CancellationToken cancellationToken = default)
        {
            if (work == null) throw new ArgumentNullException(nameof(work));

            var conn = await CreateOpenConnectionAsync(cancellationToken);
            // BeginTransaction is synchronous; the connection must remain open until tx disposed/committed
            var tx = conn.BeginTransaction(isolationLevel);
            try
            {
                var result = await work(tx);
                tx.Commit();
                return result;
            }
            catch
            {
                try { tx.Rollback(); } catch { }
                throw;
            }
            finally
            {
                try { tx.Dispose(); } catch { }
                try { conn.Dispose(); } catch { }
            }
        }

        public async Task ExecuteInTransactionAsync(Func<DbTransaction, Task> work, System.Data.IsolationLevel isolationLevel = System.Data.IsolationLevel.ReadCommitted, CancellationToken cancellationToken = default)
        {
            if (work == null) throw new ArgumentNullException(nameof(work));

            var conn = await CreateOpenConnectionAsync(cancellationToken);
            var tx = conn.BeginTransaction(isolationLevel);
            try
            {
                await work(tx);
                tx.Commit();
            }
            catch
            {
                try { tx.Rollback(); } catch { }
                throw;
            }
            finally
            {
                try { tx.Dispose(); } catch { }
                try { conn.Dispose(); } catch { }
            }
        }

        public async Task<T> ExecuteInTransactionAsync<T>(Func<DbConnection, DbTransaction, Task<T>> work, System.Data.IsolationLevel isolationLevel = System.Data.IsolationLevel.ReadCommitted, CancellationToken cancellationToken = default)
        {
            if (work == null) throw new ArgumentNullException(nameof(work));

            var conn = await CreateOpenConnectionAsync(cancellationToken);
            var tx = conn.BeginTransaction(isolationLevel);
            try
            {
                var result = await work(conn, tx);
                tx.Commit();
                return result;
            }
            catch
            {
                try { tx.Rollback(); } catch { }
                throw;
            }
            finally
            {
                try { tx.Dispose(); } catch { }
                try { conn.Dispose(); } catch { }
            }
        }

        public async Task ExecuteInTransactionAsync(Func<DbConnection, DbTransaction, Task> work, System.Data.IsolationLevel isolationLevel = System.Data.IsolationLevel.ReadCommitted, CancellationToken cancellationToken = default)
        {
            if (work == null) throw new ArgumentNullException(nameof(work));

            var conn = await CreateOpenConnectionAsync(cancellationToken);
            var tx = conn.BeginTransaction(isolationLevel);
            try
            {
                await work(conn, tx);
                tx.Commit();
            }
            catch
            {
                try { tx.Rollback(); } catch { }
                throw;
            }
            finally
            {
                try { tx.Dispose(); } catch { }
                try { conn.Dispose(); } catch { }
            }
        }

        public async Task<DbTransactionScope> CreateTransactionScopeAsync(System.Data.IsolationLevel isolationLevel = System.Data.IsolationLevel.ReadCommitted, CancellationToken cancellationToken = default)
        {
            var conn = await CreateOpenConnectionAsync(cancellationToken);
            var tx = conn.BeginTransaction(isolationLevel);
            return new DbTransactionScope(conn, tx);
        }

        public async Task<T> ExecuteInTransactionAsync<T>(Func<DbTransactionScope, Task<T>> work, System.Data.IsolationLevel isolationLevel = System.Data.IsolationLevel.ReadCommitted, CancellationToken cancellationToken = default)
        {
            if (work == null) throw new ArgumentNullException(nameof(work));

            var scope = await CreateTransactionScopeAsync(isolationLevel, cancellationToken);
            try
            {
                var result = await work(scope);
                scope.Commit();
                return result;
            }
            catch
            {
                try { scope.Rollback(); } catch { }
                throw;
            }
            finally
            {
                await scope.DisposeAsync();
            }
        }

        public async Task ExecuteInTransactionAsync(Func<DbTransactionScope, Task> work, System.Data.IsolationLevel isolationLevel = System.Data.IsolationLevel.ReadCommitted, CancellationToken cancellationToken = default)
        {
            if (work == null) throw new ArgumentNullException(nameof(work));

            var scope = await CreateTransactionScopeAsync(isolationLevel, cancellationToken);
            try
            {
                await work(scope);
                scope.Commit();
            }
            catch
            {
                try { scope.Rollback(); } catch { }
                throw;
            }
            finally
            {
                await scope.DisposeAsync();
            }

        }

        public async Task<T> ExecuteInExistingTransactionAsync<T>(DbTransaction transaction, Func<DbTransaction, Task<T>> work, CancellationToken cancellationToken = default)
        {
            if (transaction == null) throw new ArgumentNullException(nameof(transaction));
            if (work == null) throw new ArgumentNullException(nameof(work));

            // Use the provided transaction; do not dispose connection/transaction here
            return await work(transaction);
        }

        public async Task ExecuteInExistingTransactionAsync(DbTransaction transaction, Func<DbTransaction, Task> work, CancellationToken cancellationToken = default)
        {
            if (transaction == null) throw new ArgumentNullException(nameof(transaction));
            if (work == null) throw new ArgumentNullException(nameof(work));

            await work(transaction);
        }

        public async Task<T> ExecuteInTransactionAsync<T>(DbTransactionScope scope, Func<DbTransactionScope, Task<T>> work, CancellationToken cancellationToken = default)
        {
            if (scope == null) throw new ArgumentNullException(nameof(scope));
            if (work == null) throw new ArgumentNullException(nameof(work));

            try
            {
                var result = await work(scope);
                scope.Commit();
                return result;
            }
            catch
            {
                try { scope.Rollback(); } catch { }
                throw;
            }
            finally
            {
                await scope.DisposeAsync();
            }
        }

        public async Task ExecuteInTransactionAsync(DbTransactionScope scope, Func<DbTransactionScope, Task> work, CancellationToken cancellationToken = default)
        {
            if (scope == null) throw new ArgumentNullException(nameof(scope));
            if (work == null) throw new ArgumentNullException(nameof(work));

            try
            {
                await work(scope);
                scope.Commit();
            }
            catch
            {
                try { scope.Rollback(); } catch { }
                throw;
            }
            finally
            {
                await scope.DisposeAsync();
            }
        }
    }
}
