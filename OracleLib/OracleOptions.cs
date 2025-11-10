using System;

namespace OracleLib
{
    public sealed class OracleOptions
    {
        public string User { get; set; } = default!;
        public string Password { get; set; } = default!;
        public string DataSource { get; set; } = default!;
        public string? WalletFolder { get; set; }

        // Command timeout in seconds for executed commands. 0 means infinite.
        public int CommandTimeout { get; set; } = 30;

        // Whether to persist security info (e.g. keep password in connection string). Default false for security.
        public bool PersistSecurityInfo { get; set; } = false;

    // Performance tuning options
    // When true, commands will bind parameters by name (recommended for Oracle)
    public bool BindByName { get; set; } = true;

    // Fetch size (in bytes) to tune row prefetching for large result sets. 0 means provider default.
    public int FetchSize { get; set; } = 0;

    // Statement cache size (number of statements to cache). 0 means provider default.
    public int StatementCacheSize { get; set; } = 50;

        // Pooling options
        public bool Pooling { get; set; } = true;
        public int MinPoolSize { get; set; } = 0;
        public int ConnectionLifetime { get; set; } = 120;
        public int ConnectionTimeout { get; set; } = 60;
        public int MaxPoolSize { get; set; } = 3;
        public bool ValidateConnection { get; set; } = true;
        // Numeric inference options
        // Whether inference is enabled by default when calling CreateParameter overloads that accept infer flags
        public bool InferNumericPrecisionEnabled { get; set; } = true;

        // Fallback defaults used when conversion from float/double to decimal fails
        public byte InferNumericDefaultPrecision { get; set; } = 38;
        public byte InferNumericDefaultScale { get; set; } = 6;

        // Maximum precision to clamp to (Oracle NUMBER max precision)
        public byte InferNumericMaxPrecision { get; set; } = 38;
    }
}
