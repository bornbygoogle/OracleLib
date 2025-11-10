using System;
using System.IO;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using OracleLib;

namespace ODP.NET_Core_Autonomous
{
    class Program
    {
        static async Task Main(string[] args)
        {
            // Build a simple host to use DI
            using var host = Host.CreateDefaultBuilder()
                .ConfigureServices((context, services) =>
                {
                    // Use library extension to register connector and bind options (includes legacy env fallback)
                    services.AddOracleConnector(context.Configuration.GetSection("Oracle"));
                })
                .Build();

            // Use a scope so we can resolve scoped services and get a logger
            using var scope = host.Services.CreateScope();
            var services = scope.ServiceProvider;

            var logger = services.GetRequiredService<ILogger<Program>>();
            var connector = services.GetRequiredService<IOracleConnector>();

            try
            {
                logger.LogInformation("Starting sample query using IOracleConnector");

                // Read parameters from command-line args first, then config fallbacks
                // args usage: dotnet run -- city=<CityName> minCredit=<amount>
                string cityArg = args != null ? Array.Find(args, a => a.StartsWith("city=", StringComparison.OrdinalIgnoreCase)) ?? string.Empty : string.Empty;
                string minCreditArg = args != null ? Array.Find(args, a => a.StartsWith("minCredit=", StringComparison.OrdinalIgnoreCase)) ?? string.Empty : string.Empty;

                var config = host.Services.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>();

                var city = !string.IsNullOrWhiteSpace(cityArg) ? cityArg.Split('=', 2)[1] : config["Sample:City"] ?? "Seattle";
                var minCreditStr = !string.IsNullOrWhiteSpace(minCreditArg) ? minCreditArg.Split('=', 2)[1] : config["Sample:MinCredit"] ?? "1000";
                if (!decimal.TryParse(minCreditStr, out var minCredit)) minCredit = 1000m;

                // Streaming query: returns IAsyncEnumerable to avoid buffering large result sets
                var sql = "select CUST_FIRST_NAME, CUST_LAST_NAME, CUST_CITY, CUST_CREDIT_LIMIT from SH.CUSTOMERS where CUST_CITY = :city and CUST_CREDIT_LIMIT > :minCredit order by CUST_ID";

                var parameters = new List<System.Data.Common.DbParameter>
                {
                    connector.CreateParameter("city", city),
                    connector.CreateParameter("minCredit", minCredit)
                };

                int rowCount = 0;
                await foreach (var row in connector.ExecuteQueryStreamAsync(sql, parameters))
                {
                    rowCount++;
                    var first = row.TryGetValue("CUST_FIRST_NAME", out var fn) ? fn : "";
                    var last = row.TryGetValue("CUST_LAST_NAME", out var ln) ? ln : "";
                    var cityName = row.TryGetValue("CUST_CITY", out var c) ? c : "";
                    var credit = row.TryGetValue("CUST_CREDIT_LIMIT", out var cr) ? cr : "";
                    Console.WriteLine($"{first} {last} in {cityName} has {credit} in credit.");
                }

                logger.LogInformation("Streaming query finished. Rows processed: {Count}", rowCount);

                // Demonstrate ExecuteInTransactionAsync with an example non-query followed by a read inside the same transaction
                await connector.ExecuteInTransactionAsync(async (System.Data.Common.DbTransaction tx) =>
                {
                    // Example: show where you'd run a DML statement inside the provided transaction.
                    logger.LogInformation("Inside transaction: you can run ExecuteNonQueryAsync(dmlSql, params, tx) here");

                    // You can also run reads inside the same transaction using tx.Connection
                    var readSql = "select count(*) from SH.CUSTOMERS where CUST_CITY = :city";
                    var readParams = new List<System.Data.Common.DbParameter> { connector.CreateParameter("city", city) };
                    var scalar = await connector.ExecuteScalarAsync(readSql, readParams);
                    logger.LogInformation("Count inside transaction for city {City}: {Count}", city, scalar ?? "(null)");

                    return Task.CompletedTask;
                });
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Sample run failed");
                Console.WriteLine("Error: " + ex.Message);
            }
        }
    }
}