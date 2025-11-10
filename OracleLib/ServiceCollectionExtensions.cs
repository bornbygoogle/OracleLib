using System;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace OracleLib
{
    public static class ServiceCollectionExtensions
    {
        public static IServiceCollection AddOracleConnector(this IServiceCollection services, IConfigurationSection section)
        {
            // Bind from IConfigurationSection if present
            var opts = section.Exists() ? section.Get<OracleOptions>() ?? new OracleOptions() : new OracleOptions();

            // Helper to try multiple environment variable names
            static string? GetEnv(params string[] names)
            {
                foreach (var n in names)
                {
                    var v = Environment.GetEnvironmentVariable(n);
                    if (!string.IsNullOrWhiteSpace(v)) return v;
                }
                return null;
            }

            // Fallbacks for core string values (allow Oracle__Key or legacy ADB_* env names)
            opts.User = !string.IsNullOrWhiteSpace(opts.User)
                ? opts.User
                : GetEnv("Oracle__User", "ADB_USER") ?? opts.User;

            opts.Password = !string.IsNullOrWhiteSpace(opts.Password)
                ? opts.Password
                : GetEnv("Oracle__Password", "ADB_PWD") ?? opts.Password;

            opts.DataSource = !string.IsNullOrWhiteSpace(opts.DataSource)
                ? opts.DataSource
                : GetEnv("Oracle__DataSource", "ADB_DATASOURCE") ?? opts.DataSource;

            opts.WalletFolder = !string.IsNullOrWhiteSpace(opts.WalletFolder)
                ? opts.WalletFolder
                : GetEnv("Oracle__WalletFolder") ?? opts.WalletFolder;

            // Numeric/boolean fallbacks: try env and parse
            string? s;
            s = GetEnv("Oracle__MinPoolSize", "ADB_MIN_POOL"); if (!string.IsNullOrWhiteSpace(s) && int.TryParse(s, out var mp)) opts.MinPoolSize = mp;
            s = GetEnv("Oracle__ConnectionLifetime"); if (!string.IsNullOrWhiteSpace(s) && int.TryParse(s, out var cl)) opts.ConnectionLifetime = cl;
            s = GetEnv("Oracle__ConnectionTimeout"); if (!string.IsNullOrWhiteSpace(s) && int.TryParse(s, out var ct)) opts.ConnectionTimeout = ct;
            s = GetEnv("Oracle__MaxPoolSize", "ADB_MAX_POOL"); if (!string.IsNullOrWhiteSpace(s) && int.TryParse(s, out var mx)) opts.MaxPoolSize = mx;
            s = GetEnv("Oracle__Pooling"); if (!string.IsNullOrWhiteSpace(s) && bool.TryParse(s, out var pb)) opts.Pooling = pb;
            s = GetEnv("Oracle__ValidateConnection"); if (!string.IsNullOrWhiteSpace(s) && bool.TryParse(s, out var vb)) opts.ValidateConnection = vb;

            // Register resolved options instance so OracleConnector receives the final values
            services.AddSingleton(Options.Create(opts));

            // Register connector implementation
            services.AddSingleton<IOracleConnector, OracleConnector>();

            return services;
        }

        // Overload to configure programmatically
        public static IServiceCollection AddOracleConnector(this IServiceCollection services, Action<OracleOptions> configure)
        {
            var opts = new OracleOptions();
            configure(opts);
            services.AddSingleton(Options.Create(opts));
            services.AddSingleton<IOracleConnector, OracleConnector>();
            return services;
        }
    }
}
