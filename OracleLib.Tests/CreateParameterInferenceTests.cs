using System.Data.Common;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using OracleLib;
using Oracle.ManagedDataAccess.Client;
using Xunit;

namespace OracleLib.Tests
{
    public class CreateParameterInferenceTests
    {
        [Fact]
        public Task CreateParameter_PreservesName_WhenGivenWithColon()
        {
            var opts = new OracleOptions { User = "u", Password = "p", DataSource = "d", WalletFolder = System.IO.Path.GetTempPath() };
            var c = new OracleConnector(Options.Create(opts));
            var p = c.CreateParameter(":p", 1);
            Assert.Equal(":p", p.ParameterName);
            return Task.CompletedTask;
        }

        [Fact]
        public Task CreateParameter_Order_MatchesCreationOrder_OnCommand()
        {
            var opts = new OracleOptions { User = "u", Password = "p", DataSource = "d", WalletFolder = System.IO.Path.GetTempPath() };
            var c = new OracleConnector(Options.Create(opts));
            var a = c.CreateParameter("a", 1);
            var b = c.CreateParameter("b", 2);
            var cmd = new OracleCommand();
            cmd.Parameters.Add(a);
            cmd.Parameters.Add(b);
            Assert.Equal("a", cmd.Parameters[0].ParameterName);
            Assert.Equal("b", cmd.Parameters[1].ParameterName);
            return Task.CompletedTask;
        }

        [Fact]
        public Task CreateParameter_InferPrecisionScale_ForDecimal()
        {
            var opts = new OracleOptions { User = "u", Password = "p", DataSource = "d", WalletFolder = System.IO.Path.GetTempPath() };
            var c = new OracleConnector(Options.Create(opts));
            decimal val = 12345.6789m; // integer digits 5, scale 4 -> precision 9
            var p = c.CreateParameter("amt", val, inferNumericPrecision: true);
            var op = Assert.IsType<OracleParameter>(p);
            Assert.Equal((byte)9, op.Precision);
            Assert.Equal((byte)4, op.Scale);
            return Task.CompletedTask;
        }

        [Fact]
        public Task CreateParameter_InferPrecisionScale_ForDouble()
        {
            var opts = new OracleOptions { User = "u", Password = "p", DataSource = "d", WalletFolder = System.IO.Path.GetTempPath() };
            var c = new OracleConnector(Options.Create(opts));
            double val = 12345.6789; // infer via decimal conversion
            var p = c.CreateParameter("amt", val, inferNumericPrecision: true);
            var op = Assert.IsType<OracleParameter>(p);
            Assert.Equal((byte)9, op.Precision);
            Assert.Equal((byte)4, op.Scale);
            return Task.CompletedTask;
        }

        [Fact]
        public Task CreateParameter_InferPrecisionScale_ForInt()
        {
            var opts = new OracleOptions { User = "u", Password = "p", DataSource = "d", WalletFolder = System.IO.Path.GetTempPath() };
            var c = new OracleConnector(Options.Create(opts));
            int val = 123456;
            var p = c.CreateParameter("n", val, inferNumericPrecision: true);
            var op = Assert.IsType<OracleParameter>(p);
            Assert.Equal((byte)6, op.Precision);
            Assert.Equal((byte)0, op.Scale);
            return Task.CompletedTask;
        }

        [Fact]
        public Task CreateParameter_InferPrecisionScale_ForLong()
        {
            var opts = new OracleOptions { User = "u", Password = "p", DataSource = "d", WalletFolder = System.IO.Path.GetTempPath() };
            var c = new OracleConnector(Options.Create(opts));
            long val = 1234567890123L; // 13 digits
            var p = c.CreateParameter("n", val, inferNumericPrecision: true);
            var op = Assert.IsType<OracleParameter>(p);
            Assert.Equal((byte)13, op.Precision);
            Assert.Equal((byte)0, op.Scale);
            return Task.CompletedTask;
        }
    }
}
