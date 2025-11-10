OracleLib
=========

OracleLib is a lightweight helper around Oracle.ManagedDataAccess that provides safe, async-first helpers for executing SQL, streaming results, and transaction management.

This README explains the recommended usage, security best-practices, configuration options, and tuning tips.

Installation
------------

Add the `OracleLib` project or NuGet package to your solution. Make sure you also reference the Oracle provider package used by the project (the repo currently references `Oracle.ManagedDataAccess.Core`).

Configuration
-------------

Configure the connection options via `OracleOptions` (IConfiguration binding or programmatically). Key properties:
- User: database username
- Password: database password (provide via secure configuration / secrets store)
- DataSource: TNS name or Easy Connect string
- WalletFolder: optional path to wallet/TNS admin files
- CommandTimeout: command timeout in seconds (0 = infinite)
- BindByName: whether to bind parameters by name (recommended for Oracle)
- FetchSize: prefetch size in bytes (0 = default)
- StatementCacheSize: statement cache size
- Pooling / MinPoolSize / MaxPoolSize / ConnectionTimeout / ConnectionLifetime

Registering with DI
--------------------

Use the provided extension to register `OracleConnector` in an `IServiceCollection`:

```csharp
OracleLib — README
===================

This README documents the current `OracleLib` API and best-practices after recent enhancements (parameter factory helpers, numeric inference, logging, and test seams).

Overview
--------

OracleLib is a small helper library that wraps the Oracle ADO.NET provider to provide:
- Safe, async-first helpers for executing parameterized SQL
- Streaming support to avoid buffering large result sets
- Transaction helpers and a disposable transaction scope
- Convenience `CreateParameter` helpers with precision/scale support and numeric inference
- Optional lightweight logging hooks (no sensitive data logged)

Prerequisites
-------------

- .NET 9.0 (project targets net9.0)
- Oracle provider: this project uses `Oracle.ManagedDataAccess.Core` (make sure your runtime has any native prerequisites if needed)

Installation and DI
-------------------

Register the connector in your app's DI container. You can bind `OracleOptions` from configuration or configure programmatically:

```csharp
// Configuration-based
services.AddOracleConnector(configuration.GetSection("Oracle"));

// Or programmatically
services.AddOracleConnector(opts =>
{
	opts.User = "dbuser";
	opts.Password = "secret"; // use a secrets store in production
	opts.DataSource = "mydb_high_avail";
	opts.WalletFolder = "/opt/app/wallet";
	opts.FetchSize = 64 * 1024;
	// Numeric inference configuration (optional)
	opts.InferNumericPrecisionEnabled = true;
	opts.InferNumericDefaultPrecision = 28;
	opts.InferNumericDefaultScale = 8;
	opts.InferNumericMaxPrecision = 28;
});
```

The connector constructor accepts an optional `ILogger<OracleConnector>` (via DI) if you want to capture debug/warning/error hints about connection opens and slow operations.

Key APIs and patterns
---------------------

1) Parameterized execution (preferred)

Always use the parameterized overloads to avoid SQL injection:

```csharp
var connector = serviceProvider.GetRequiredService<IOracleConnector>();
var p = connector.CreateParameter("p", 123);
var rows = await connector.ExecuteQueryAsync("SELECT :p AS VAL FROM DUAL", new DbParameter[] { p });
```

2) CreateParameter helpers

Convenience helpers reduce boilerplate. Supported overloads include:

- CreateParameter(string name, object? value)
- CreateParameter(string name, object? value, DbType? dbType = null, int? size = null, ParameterDirection? direction = null, byte? precision = null, byte? scale = null)
- CreateParameter<T>(string name, T? value)
- CreateParameter(string name, object? value, bool inferNumericPrecision)
- CreateParameter<T>(string name, T? value, bool inferNumericPrecision)

Examples:

```csharp
// Basic
var p1 = connector.CreateParameter("id", 42);

// With precision/scale
var p2 = connector.CreateParameter("amt", 123.45m, precision: 10, scale: 2);

// Infer precision/scale automatically (decimal/double/float/int/long supported)
var p3 = connector.CreateParameter("amt", 12345.6789m, inferNumericPrecision: true);
var p4 = connector.CreateParameter("amt2", 12345.6789, inferNumericPrecision: true);
var p5 = connector.CreateParameter("n", 12345, inferNumericPrecision: true);
```

Inference notes:
- Inference computes precision and scale from the numeric value. For decimals it reads the decimal bits to obtain scale; for floats/doubles it converts to decimal when possible; for integers it counts digits (scale=0).
- If conversion for float/double fails (value out of decimal range), the connector falls back to configured defaults on `OracleOptions`.
- Inferred precision is clamped to `OracleOptions.InferNumericMaxPrecision` (default 38).

3) Streaming results (use for large resultsets)

```csharp
await foreach (var row in connector.ExecuteQueryStreamAsync("SELECT ...", Array.Empty<DbParameter>()))
{
	// process each row
}
```

4) Transactions

Helper that handles commit/rollback automatically:

```csharp
await connector.ExecuteInTransactionAsync(async tx =>
{
	var p = connector.CreateParameter("p", 111);
	await connector.ExecuteNonQueryAsync("INSERT INTO mytable (val) VALUES (:p)", new DbParameter[] { p }, tx);
});
```

5) Test seam

For unit tests you can subclass `OracleConnector` and override the protected `CreateCommand(DbConnection)` method to return a test-double `DbCommand` that captures parameters, enabling lightweight tests that assert parameter binding without an actual database.

Configuration: numeric inference and fallback
-------------------------------------------

`OracleOptions` contains inference-related settings:

- `InferNumericPrecisionEnabled` (bool) — enable inference when requested (default true)
- `InferNumericDefaultPrecision` (byte) — fallback precision used when inference fails (default 38)
- `InferNumericDefaultScale` (byte) — fallback scale used when inference fails (default 6)
- `InferNumericMaxPrecision` (byte) — maximum precision to clamp to (default 38)

Behavior on out-of-range floating values
---------------------------------------

If the connector cannot convert a floating value (double/float) to decimal (for example because it is outside the decimal range), the connector uses the configured fallback precision/scale instead of throwing. This prevents unexpected runtime failures while allowing you to tune defaults per environment.

Logging
-------

The connector logs minimal, non-sensitive information via the `ILogger<OracleConnector>` abstraction when available:
- Debug: connection creation hints (DataSource, pooling)
- Warning: slow connection open (duration threshold ~1s)
- Error: connection open failures

It intentionally avoids logging parameter values or passwords.

Testing
-------

- Unit tests in `OracleLib.Tests` demonstrate parameter creation, inference, and that parameters are attached to commands using the `CreateCommand` seam.
- Integration tests that require a live Oracle DB are gated by environment variables. Set `ORACLE_TEST_USER`, `ORACLE_TEST_PASSWORD`, `ORACLE_TEST_DATASOURCE`, and optionally `ORACLE_TEST_WALLET` to run them.

Running the Console sample

To run the `Console` sample that ships with this repository, provide Oracle connection configuration via `appsettings.json`, environment variables, or command-line args. The sample reads parameters in this order: command-line args -> configuration (IConfiguration) -> hardcoded defaults in the sample.

Expected configuration keys (under `Oracle` section or as environment variables / legacy fallbacks handled by the library):
- `User` (string) — DB username
- `Password` (string) — DB password (use a secrets store in production)
- `DataSource` (string) — TNS name or Easy Connect
- `WalletFolder` (string, optional) — path to wallet/TNS admin files if using a wallet

Sample `appsettings.json` (Console project):

```json
{
	"Oracle": {
		"User": "your_user",
		"Password": "your_password",
		"DataSource": "your_tns_or_connect_string",
		"WalletFolder": "./Wallet"
	},
	"Sample": {
		"City": "Seattle",
		"MinCredit": "1000"
	}
}
```

Command-line example (PowerShell) — parameters can be passed as args:

```powershell
dotnet run --project .\Console\Console.csproj -- city=Seattle minCredit=1000
```

Or use `dotnet run` from the solution root and rely on `appsettings.json` values.

Environment variables (legacy fallbacks used by the connector tests):
- `ORACLE_TEST_USER`, `ORACLE_TEST_PASSWORD`, `ORACLE_TEST_DATASOURCE`, `ORACLE_TEST_WALLET`

Note: Running the sample will attempt to connect to the configured Oracle database and execute the sample queries. Make sure the `Wallet`/TNS files and credentials are correct for your environment.

Running tests locally
---------------------

From the repository root (Windows PowerShell):

```powershell
dotnet test "g:\DiskG\Code\bottrade1\OracleLib.Tests\OracleLib.Tests.csproj" -c Debug
```

Migration notes & compatibility
------------------------------

- Non-parameterized convenience overloads remain available but are marked `[Obsolete]` — migrate callers to parameterized variants to avoid SQL injection risks.
- The `CreateParameter` helpers currently return `OracleParameter` instances (provider-specific). If you need cross-provider behavior we can add an `IParameterFactory` abstraction wired via DI.

Contributing
------------

PRs welcome. Keep examples free of secrets. If you change parameterization behavior, add unit tests that use the `CreateCommand` test seam.

License
-------

MIT (or whatever license you prefer)
int affected = await connector.ExecuteNonQueryAsync("INSERT INTO mytable (val) VALUES (:v)", new DbParameter[] { p1 });
```

Transactions
------------

Use the convenience helpers which open a connection, begin a transaction, and commit/rollback automatically:

```csharp
await connector.ExecuteInTransactionAsync(async tx =>
{
	var p = new Oracle.ManagedDataAccess.Client.OracleParameter("p", 111);
	await connector.ExecuteNonQueryAsync("INSERT INTO mytable (val) VALUES (:p)", new DbParameter[] { p }, tx);
	return 0; // or some value
});
```

If you need more control, create a `DbTransactionScope` via `CreateTransactionScopeAsync`, use it and then call `Commit()`.

Security best-practices
-----------------------

- Always use parameterized queries for any user-supplied input.
- Do not interpolate untrusted input into SQL. Identifiers (table/column names) cannot be parameterized. If you must construct identifiers dynamically, strictly validate allowed characters and lengths.
- Provide credentials from a secure store (Azure Key Vault, AWS Secrets Manager, environment variables at runtime). Avoid checking secrets into source control.
- The connector intentionally avoids logging sensitive values. If you enable logging, do not log parameter values that contain secrets.

Performance and tuning
----------------------

- Use `ExecuteQueryStreamAsync` for large result sets to avoid memory pressure.
- Tune `OracleOptions.FetchSize` (bytes) to control the provider prefetch size and improve throughput for wide rows.
- Configure connection pooling settings (`MinPoolSize`, `MaxPoolSize`, `ConnectionLifetime`) to match your workload and connection cost.
- Consider statement caching (StatementCacheSize) to reduce parse/execute overhead when reusing SQL patterns.

Testing guidance
---------------

- Integration tests that require an Oracle DB are present in `OracleLib.Tests` but are gated by environment variables. Set `ORACLE_TEST_USER`, `ORACLE_TEST_PASSWORD`, `ORACLE_TEST_DATASOURCE`, and optionally `ORACLE_TEST_WALLET` to run them.
- For unit tests that assert parameter binding behavior, prefer mocking `DbCommand` / `DbConnection` or wrapping the ADO APIs behind a small test seam.

Recommended next steps
----------------------

- Add a small `CreateParameter` helper if you want a provider-agnostic convenience factory for parameters.
- Add unit tests using mocks to verify parameters are added to commands and that streaming works as expected.
- Optionally add more logging (query durations, slow-query alerts) behind feature flags, avoiding logging sensitive data.

CreateParameter examples

Create parameters conveniently with the connector helper. Examples below show setting precision/scale and other options:

```csharp

Numeric inference example
-------------------------

You can ask the connector to infer precision and scale for numeric values. This is convenient when you want the parameter metadata set automatically for decimal/float/integer values:

```csharp
// Let the connector infer precision/scale for a decimal value
var inferred = connector.CreateParameter("amt", 12345.6789m, inferNumericPrecision: true);
// For a double or int
var inferredDouble = connector.CreateParameter("amt2", 12345.6789, inferNumericPrecision: true);
var inferredInt = connector.CreateParameter("n", 12345, inferNumericPrecision: true);
```

Inference fallbacks and configuration
-------------------------------------

The connector will attempt to infer precision and scale for numeric values. For floating types (double/float) the connector converts to decimal and infers precision/scale; if that conversion fails (value out of decimal range) the connector falls back to configured defaults.

You can control behavior via `OracleOptions`:

- `InferNumericPrecisionEnabled` (bool): whether inference is enabled by default when requested.
- `InferNumericDefaultPrecision` (byte): fallback precision used when inference fails (default 38).
- `InferNumericDefaultScale` (byte): fallback scale used when inference fails (default 6).
- `InferNumericMaxPrecision` (byte): maximum precision to clamp inferred precision to (default 38).

Example configuration in code:

```csharp
services.AddOracleConnector(opts =>
{
	opts.InferNumericPrecisionEnabled = true;
	opts.InferNumericDefaultPrecision = 28;
	opts.InferNumericDefaultScale = 8;
	opts.InferNumericMaxPrecision = 28;
});
```
var connector = serviceProvider.GetRequiredService<IOracleConnector>();

// Basic parameter
var p = connector.CreateParameter("p", 123);

// Generic convenience
var p2 = connector.CreateParameter<int>("id", 42);

// Specify DbType, size and direction
var p3 = connector.CreateParameter("name", "alice", System.Data.DbType.String, size: 200);

// Numeric precision and scale (for DECIMAL/NUMBER types)
var p4 = connector.CreateParameter("amt", 123.45m, precision: 10, scale: 2);
```

Contact / contributions
-----------------------

PRs welcome. Please keep sensitive data out of PRs and follow the security guidance above when adding examples.

License: MIT (or your preferred license)
