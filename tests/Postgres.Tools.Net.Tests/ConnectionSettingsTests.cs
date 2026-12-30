using System.Security.Cryptography.X509Certificates;
using Postgres.Tools.Net.Commands;
using Postgres.Tools.Net.Internal;

namespace Postgres.Tools.Net.Tests;

public class ConnectionSettingsTests
{
    private const string ConnString = "Host=localhost;Username=postgres;Password=postgres";

    [Theory]
    [InlineData("SSL Mode=Require")]
    [InlineData("SSL Mode=VerifyFull;Root Certificate=root.crt")]
    public void TrustedRootCertificatesShouldNotBeWritten(string settings)
    {
        TrustedRootCertificatesFile.Create($"{ConnString};{settings}").Should().BeNull();
    }

    [Theory]
    [InlineData("VerifyCA", "verify-ca")]
    [InlineData("VerifyFull", "verify-full")]
    public void TrustedRootCertificatesShouldBeWritten(string sslMode, string expected)
    {
        var connString = $"{ConnString};SSL Mode={sslMode}";
        string path;
        using (var file = TrustedRootCertificatesFile.Create(connString)!)
        {
            path = file.Path;

            File.ReadAllText(path).Should().Contain("-----BEGIN CERTIFICATE-----");
#if NET
            var certificates = new X509Certificate2Collection();
            certificates.ImportFromPemFile(path);
            certificates.Count.Should().BePositive();
#endif

            var env = GetEnvVariables(connString, path);
            env["PGSSLMODE"].Should().Be(expected);
            env["PGSSLROOTCERT"].Should().Be(path);
        }
        File.Exists(path).Should().BeFalse();
    }

    [Fact]
    public void RootCertificateOfConnectionStringShouldBeUsed()
    {
        GetEnvVariables($"{ConnString};SSL Mode=VerifyFull;Root Certificate=root.crt", "trusted.crt")["PGSSLROOTCERT"]
            .Should().Be("root.crt");
    }

#if NET10_0_OR_GREATER
    [Theory]
    [InlineData("Disable")]
    [InlineData("Prefer")]
    [InlineData("Require")]
    public void GssEncryptionModeShouldBeUsed(string mode)
    {
        GetEnvVariables($"{ConnString};GSS Encryption Mode={mode}")["PGGSSENCMODE"].Should().Be(mode.ToLowerInvariant());
    }
#endif

    [Fact]
    public async Task VariablesOfThisProcessShouldBeReplaced()
    {
        const string name = "NPGSQL_BACKUP_RESTORE_TEST";
        Environment.SetEnvironmentVariable(name, "process");
        try
        {
            var env = new Dictionary<string, string?> { [name] = "replaced" };
            string[] args = OperatingSystem.IsWindows() ? ["/c", $"echo %{name}%"] : ["-c", $"echo ${name}"];
            var shell = OperatingSystem.IsWindows() ? "cmd.exe" : "/bin/sh";

            (await LongCmdRunner.RunAsync(shell, args, env, null, TestToken)).Trim().Should().Be("replaced");
            ShortCmdRunner.Run(shell, args, env, TimeSpan.FromSeconds(30)).Trim().Should().Be("replaced");
        }
        finally
        {
            Environment.SetEnvironmentVariable(name, null);
        }
    }

    /// <summary>
    /// On Windows, names that aren't ASCII are written to a file, which can't escape them
    /// </summary>
    [Theory]
    [InlineData("é\nhostaddr=192.0.2.1")]
    [InlineData("é\rhostaddr=192.0.2.1")]
    [InlineData("é ")]
    public void DatabaseNameShouldNotAddSettings(string database)
    {
        var create = () =>
        {
            using var connection = new ToolConnection(
                new PgConnectionInfo("Host=localhost", new Version(18, 0), "localhost", 5432, "postgres", "postgres"), database);
            return connection.DatabaseArg;
        };
        if (OperatingSystem.IsWindows())
            create.Should().Throw<NotSupportedException>();
        else
            create().Should().Contain(database);
    }

    [Fact]
    public async Task OnlyConnectionThatWasOpenedShouldBeClosed()
    {
        await using var connection = new NpgsqlConnection(TestServer.Latest.MasterConnString);
        await PgConnectionInfo.GetAsync(connection, TestToken);
        connection.State.Should().Be(System.Data.ConnectionState.Closed);

        await connection.OpenAsync(TestToken);
        await PgConnectionInfo.GetAsync(connection, TestToken);
        connection.State.Should().Be(System.Data.ConnectionState.Open);
    }

    private static Dictionary<string, string?> GetEnvVariables(string connString, string? trustedRootCertificates = null) =>
        new PgConnectionInfo(connString, new Version(18, 0), "localhost", 5432, "postgres", "postgres").GetEnvVariables(trustedRootCertificates);

    private static CancellationToken TestToken => new CancellationTokenSource(TimeSpan.FromSeconds(60)).Token;
}
