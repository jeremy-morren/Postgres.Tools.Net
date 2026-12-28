using System.Data;

namespace Postgres.Tools.Net.Internal;

/// <summary>
/// What the PostgreSQL tools require to connect to the same server as a connection
/// </summary>
internal sealed class ConnectionInfo
{
    public ConnectionInfo(string connectionString, Version serverVersion, string host, int port, string userName, string? password)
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
    /// The host that is connected, if the connection string has multiple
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
    public static async Task<ConnectionInfo> GetAsync(NpgsqlConnection connection, CancellationToken ct)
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

    private static async Task<ConnectionInfo> GetFromOpenAsync(NpgsqlConnection connection, CancellationToken ct)
    {
        var (userName, password) = await NpgsqlPasswordResolver.GetCredentialsAsync(connection, ct).ConfigureAwait(false);
        return new ConnectionInfo(
            connection.ConnectionString,
            // Not from SHOW server_version, which can have a suffix e.g. "18.7 (Ubuntu 18.7-1.pgdg24.04+1)"
            connection.PostgreSqlVersion,
            connection.Host!,
            connection.Port,
            userName,
            password);
    }

    public override string ToString() => $"{UserName}@{Host}:{Port}";
}
