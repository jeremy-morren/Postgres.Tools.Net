using System.Data;
using System.Text;

namespace Postgres.Tools.Net.Psql;

/// <summary>
/// Restores plain-text dumps with Npgsql, without requiring <c>psql</c>
/// </summary>
/// <remarks>
/// <para>
/// Executes all scripts that <c>psql</c> can, with a port of its parser. See <see cref="IPsqlCommandHandler"/> for backslash commands.
/// </para>
/// <para>
/// To restore the other formats of <c>pg_dump</c>, use <see cref="PgRestore"/>. Use <see cref="PgBackupFile"/> to detect the format.
/// </para>
/// </remarks>
public static class PsqlRestore
{
    /// <summary>
    /// Executes a script from a file
    /// </summary>
    /// <param name="connectionString">Connection string, which includes the database to restore to</param>
    /// <param name="fileName">Script, which can be compressed with <c>gzip</c>, or on .NET 11 and later, <c>zstd</c></param>
    /// <param name="options">Options</param>
    /// <param name="cancellationToken"></param>
    /// <exception cref="PsqlScriptException">The script failed</exception>
    public static async Task<PsqlRestoreResult> RestoreAsync(
        string connectionString,
        string fileName,
        PsqlRestoreOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(connectionString);

        var connection = new NpgsqlConnection(connectionString);
        await using var connectionScope = connection.ConfigureAwait(false);
        return await RestoreAsync(connection, fileName, options, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Executes a script from a stream
    /// </summary>
    /// <param name="connectionString">Connection string, which includes the database to restore to</param>
    /// <param name="script">Script, which can be compressed with <c>gzip</c>, or on .NET 11 and later, <c>zstd</c></param>
    /// <param name="options">Options</param>
    /// <param name="cancellationToken"></param>
    /// <exception cref="PsqlScriptException">The script failed</exception>
    public static async Task<PsqlRestoreResult> RestoreAsync(
        string connectionString,
        Stream script,
        PsqlRestoreOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(connectionString);

        var connection = new NpgsqlConnection(connectionString);
        await using var connectionScope = connection.ConfigureAwait(false);
        return await RestoreAsync(connection, script, options, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Executes a script from a file
    /// </summary>
    /// <param name="connection">Connection to the database to restore to. If it isn't open, then it is closed afterwards</param>
    /// <param name="fileName">Script, which can be compressed with <c>gzip</c>, or on .NET 11 and later, <c>zstd</c></param>
    /// <param name="options">Options</param>
    /// <param name="cancellationToken"></param>
    /// <exception cref="PsqlScriptException">The script failed</exception>
    public static async Task<PsqlRestoreResult> RestoreAsync(
        NpgsqlConnection connection,
        string fileName,
        PsqlRestoreOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentException.ThrowIfNullOrEmpty(fileName);

        using var script = new FileStream(fileName, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.Asynchronous);
        return await RestoreAsync(connection, script, Path.GetFileName(fileName), options, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Executes a script from a stream
    /// </summary>
    /// <param name="connection">Connection to the database to restore to. If it isn't open, then it is closed afterwards</param>
    /// <param name="script">Script, which can be compressed with <c>gzip</c>, or on .NET 11 and later, <c>zstd</c></param>
    /// <param name="options">Options</param>
    /// <param name="cancellationToken"></param>
    /// <exception cref="PsqlScriptException">The script failed</exception>
    public static Task<PsqlRestoreResult> RestoreAsync(
        NpgsqlConnection connection,
        Stream script,
        PsqlRestoreOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(script);

        return RestoreAsync(connection, script, "script", options, cancellationToken);
    }

    private static async Task<PsqlRestoreResult> RestoreAsync(
        NpgsqlConnection connection,
        Stream script,
        string name,
        PsqlRestoreOptions? options,
        CancellationToken ct)
    {
        options ??= new PsqlRestoreOptions();

        // The text of commands is sent in this encoding, and the server must use the same
        if (new NpgsqlConnectionStringBuilder(connection.ConnectionString).Encoding is { } encoding
            && !encoding.Equals(Encoding.UTF8.WebName, StringComparison.OrdinalIgnoreCase)
            && !encoding.Equals(PsqlEncodings.Utf8Name, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("The Encoding of the connection must be UTF8", nameof(connection));

        using var plain = await PgBackupFile.OpenPlainAsync(script, ct).ConfigureAwait(false);

        if (connection.State == ConnectionState.Open)
            return await RestoreToOpenAsync(connection, plain, name, options, ct).ConfigureAwait(false);

        await connection.OpenAsync(ct).ConfigureAwait(false);
        try
        {
            return await RestoreToOpenAsync(connection, plain, name, options, ct).ConfigureAwait(false);
        }
        finally
        {
            await connection.CloseAsync().ConfigureAwait(false);
        }
    }

    private static async Task<PsqlRestoreResult> RestoreToOpenAsync(
        NpgsqlConnection connection,
        Stream script,
        string name,
        PsqlRestoreOptions options,
        CancellationToken ct)
    {
        var settings = options.RestoreSessionSettings ? await PsqlSessionSettings.ReadAsync(connection, ct).ConfigureAwait(false) : null;
        try
        {
            return await ExecuteScriptAsync(connection, script, name, options, ct).ConfigureAwait(false);
        }
        finally
        {
            if (settings != null)
                await settings.RestoreAsync(connection, CancellationToken.None).ConfigureAwait(false);
        }
    }

    private static async Task<PsqlRestoreResult> ExecuteScriptAsync(
        NpgsqlConnection connection,
        Stream script,
        string name,
        PsqlRestoreOptions options,
        CancellationToken ct)
    {
        await ExecuteAsync(connection, "SET client_encoding TO 'UTF8'", ct).ConfigureAwait(false);
        var session = new PsqlSession(connection, options);

        if (options.SingleTransaction)
            await ExecuteAsync(connection, "BEGIN", ct).ConfigureAwait(false);
        try
        {
            await session.ExecuteScriptAsync(script, name, ct).ConfigureAwait(false);
        }
        catch when (options.SingleTransaction)
        {
            if (connection.FullState.HasFlag(ConnectionState.Open))
                await ExecuteAsync(connection, "ROLLBACK", CancellationToken.None).ConfigureAwait(false);
            throw;
        }
        if (options.SingleTransaction)
            // If there were errors that didn't stop the script, then the server does a rollback instead
            await ExecuteAsync(connection, "COMMIT", ct).ConfigureAwait(false);

        return new PsqlRestoreResult(session.StatementCount, session.Errors);
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, CancellationToken ct)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.CommandTimeout = 0;
        await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }
}
