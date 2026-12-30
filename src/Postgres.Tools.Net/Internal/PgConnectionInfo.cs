// ReSharper disable StringLiteralTypo

using System.Data;

namespace Postgres.Tools.Net.Internal;

/// <summary>
/// What the PostgreSQL tools require to connect to the same server as a connection
/// </summary>
internal sealed class PgConnectionInfo
{
    public PgConnectionInfo(string connectionString, Version serverVersion, string host, int port, string userName, string? password)
    {
        ConnectionString = connectionString;
        ServerVersion = serverVersion;
        Host = host;
        Port = port;
        UserName = userName;
        Password = password;
    }

    /// <summary>
    /// Settings of the connection. Can be without the password
    /// </summary>
    public string ConnectionString { get; }

    /// <summary>
    /// Version of the server
    /// </summary>
    public Version ServerVersion { get; }

    /// <summary>
    /// The host that the connection is connected to. The connection string can have multiple hosts, and this is the one that is used
    /// </summary>
    public string Host { get; }

    /// <summary>
    /// Port of <see cref="Host"/>
    /// </summary>
    public int Port { get; }

    /// <summary>
    /// User that was authenticated
    /// </summary>
    public string UserName { get; }

    /// <summary>
    /// Password that was authenticated, or <c>null</c> if none is required
    /// </summary>
    public string? Password { get; }

    /// <remarks>
    /// If the connection isn't open, then it is only opened for this, so that it isn't held while a tool runs
    /// </remarks>
    public static async Task<PgConnectionInfo> GetAsync(NpgsqlConnection connection, CancellationToken ct)
    {
        if (connection.State == ConnectionState.Open)
            return await GetFromOpenAsync(connection, ct).ConfigureAwait(false);

        await connection.OpenAsync(ct).ConfigureAwait(false);
        try
        {
            return await GetFromOpenAsync(connection, ct).ConfigureAwait(false);
        }
        finally
        {
            await connection.CloseAsync().ConfigureAwait(false);
        }
    }

    private static async Task<PgConnectionInfo> GetFromOpenAsync(NpgsqlConnection connection, CancellationToken ct)
    {
        var (userName, password) = await NpgsqlPasswordResolver.GetCredentialsAsync(connection, ct).ConfigureAwait(false);
        return new PgConnectionInfo(
            connection.ConnectionString,
            // Not from SHOW server_version, which can have a suffix e.g. "18.7 (Ubuntu 18.7-1.pgdg24.04+1)"
            connection.PostgreSqlVersion,
            connection.Host!,
            connection.Port,
            userName,
            password);
    }

    /// <summary>
    /// Gets environment variables for the PostgreSQL tools
    /// </summary>
    /// <remarks>
    /// See <see href="https://www.postgresql.org/docs/current/libpq-envars.html#LIBPQ-ENVARS">libpq-envars.html#LIBPQ-ENVARS</see>
    /// </remarks>
    /// <param name="trustedRootCertificates">Root certificates to use if the connection string doesn't specify any</param>
    public Dictionary<string, string?> GetEnvVariables(string? trustedRootCertificates = null)
    {
        var builder = new NpgsqlConnectionStringBuilder(ConnectionString);
        var values = new (string Name, object? Value)[]
        {
            ("PGHOST", Host),
            ("PGPORT", Port),
            ("PGDATABASE", builder.Database),
            ("PGUSER", UserName),
            ("PGPASSWORD", Password),
            ("PGPASSFILE", builder.Passfile),
            ("PGCHANNELBINDING", builder.ChannelBinding.ToString().ToLowerInvariant()),
            ("PGOPTIONS", builder.Options),
            ("PGAPPNAME", builder.ApplicationName),
            ("PGSSLMODE", builder.SslMode switch
            {
                SslMode.VerifyFull => "verify-full",
                SslMode.VerifyCA => "verify-ca",
                _ => builder.SslMode.ToString().ToLowerInvariant()
            }),
            ("PGSSLCERT", builder.SslCertificate),
            ("PGSSLKEY", builder.SslKey),
            ("PGSSLROOTCERT", builder.RootCertificate ?? trustedRootCertificates),
            // Added in Npgsql 10
            ("PGGSSENCMODE", builder.TryGetValue("GSS Encryption Mode", out var gssEncryptionMode) ? gssEncryptionMode?.ToString()?.ToLowerInvariant() : null),
            ("PGKRBSRVNAME", builder.KerberosServiceName),
            ("PGCONNECT_TIMEOUT", builder.Timeout),
            ("PGCLIENTENCODING", builder.ClientEncoding),
            ("PGLOADBALANCEHOSTS", builder.LoadBalanceHosts ? "random" : "disable"),

            ("PGTZ", builder.Timezone),

            // The errors are read by this library and shown in exceptions. This process may set it to "always"
            ("PG_COLOR", "never"),
        };

        return (
                from x in values
                let value = x.Value?.ToString()
                where !string.IsNullOrEmpty(value)
                select new KeyValuePair<string, string?>(x.Name, value))
            .ToDictionary(p => p.Key, string? (p) => p.Value);
    }

    public override string ToString() => $"{UserName}@{Host}:{Port}";
}
