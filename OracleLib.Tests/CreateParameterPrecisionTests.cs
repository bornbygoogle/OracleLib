using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using OracleLib;
using Oracle.ManagedDataAccess.Client;
using Xunit;

namespace OracleLib.Tests
{
    public class CreateParameterPrecisionTests
    {
        [Fact]
        public Task CreateParameter_SetsPrecisionAndScale_OnOracleParameter()
        {
            var options = new OracleOptions { User = "u", Password = "p", DataSource = "d", WalletFolder = System.IO.Path.GetTempPath() };
            var connector = new OracleConnector(Options.Create(options));

            var p = connector.CreateParameter("p", 123.45m, dbType: null, size: null, direction: null, precision: 10, scale: 2);
            Assert.IsType<OracleParameter>(p);
            var op = (OracleParameter)p;
            Assert.Equal((byte)10, op.Precision);
            Assert.Equal((byte)2, op.Scale);

            return Task.CompletedTask;
        }
    }
}
