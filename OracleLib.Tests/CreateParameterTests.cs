using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using Oracle.ManagedDataAccess.Client;
using OracleLib;
using Xunit;

namespace OracleLib.Tests
{
    public class CreateParameterTests
    {
        [Fact]
        public Task CreateParameter_AddsParameter_ToOracleCommand()
        {
            var options = new OracleOptions
            {
                User = "u",
                Password = "p",
                DataSource = "d",
                WalletFolder = System.IO.Path.GetTempPath()
            };

            var connector = new OracleConnector(Options.Create(options));

            var p = connector.CreateParameter("p", 42);
            Assert.NotNull(p);
            Assert.Equal("p", p.ParameterName);

            var ocmd = new OracleCommand();
            ocmd.Parameters.Add(p);
            Assert.Single(ocmd.Parameters);
            Assert.Same(p, ocmd.Parameters[0]);

            return Task.CompletedTask;
        }
    }
}
