using Postgres.Tools.Net.Commands;

namespace Postgres.Tools.Net;

/// <summary>
/// Methods to backup a PostgreSQL database (using <c>pg_dump</c>)
/// </summary>
/// <remarks>
/// <see cref="PgBackupOptions.ToolSelection"/> specifies which version of <c>pg_dump</c> is used
/// </remarks>
public static class PgBackup
{
    #region File

    /// <summary>
    /// Runs a <c>pg_dump</c> command to backup a PostgreSQL database to a file
    /// </summary>
    /// <param name="connectionString">Connection string</param>
    /// <param name="options">Options, which must have a <see cref="PgBackupOptions.FileName"/></param>
    /// <param name="database">Database to backup</param>
    /// <param name="cancellationToken"></param>
    public static async Task BackupAsync(
        string connectionString,
        PgBackupOptions options,
        string database,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(connectionString);

        var connection = new NpgsqlConnection(connectionString);
        await using var connectionScope = connection.ConfigureAwait(false);
        await BackupAsync(connection, options, database, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Runs a <c>pg_dump</c> command to backup a PostgreSQL database to a file
    /// </summary>
    /// <param name="connectionString">Connection string, which includes the database to backup</param>
    /// <param name="options">Options, which must have a <see cref="PgBackupOptions.FileName"/></param>
    /// <param name="cancellationToken"></param>
    public static async Task BackupAsync(
        string connectionString,
        PgBackupOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(connectionString);

        var connection = new NpgsqlConnection(connectionString);
        await using var connectionScope = connection.ConfigureAwait(false);
        await BackupAsync(connection, options, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Runs a <c>pg_dump</c> command to backup a PostgreSQL database to a file
    /// </summary>
    /// <param name="connection">Connection to the database to backup. The tool uses its own connection</param>
    /// <param name="options">Options, which must have a <see cref="PgBackupOptions.FileName"/></param>
    /// <param name="cancellationToken"></param>
    public static Task BackupAsync(
        NpgsqlConnection connection,
        PgBackupOptions options,
        CancellationToken cancellationToken = default) =>
        BackupAsync(connection, options, GetDatabase(connection), cancellationToken);

    /// <summary>
    /// Runs a <c>pg_dump</c> command to backup a PostgreSQL database to a file
    /// </summary>
    /// <param name="connection">Connection to the server. The tool uses its own connection</param>
    /// <param name="options">Options, which must have a <see cref="PgBackupOptions.FileName"/></param>
    /// <param name="database">Database to backup</param>
    /// <param name="cancellationToken"></param>
    public static async Task BackupAsync(
        NpgsqlConnection connection,
        PgBackupOptions options,
        string database,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrEmpty(database);

        if (options.FileName == null)
            throw new ArgumentException("FileName must be set", nameof(options));

        await RunAsync(connection, options, null, database, null, cancellationToken).ConfigureAwait(false);
    }

    #endregion

    #region Stream

    /// <summary>
    /// Runs a <c>pg_dump</c> command to backup a PostgreSQL database to a stream
    /// </summary>
    /// <remarks>
    /// On Windows, <c>pg_dump</c> writes scripts to <c>stdout</c> with CRLF, which changes the content of functions and other strings.
    /// So <see cref="PgBackupFormat.Plain"/> backups are written to a temporary file there first, and then copied to the stream
    /// </remarks>
    /// <param name="connectionString">Connection string</param>
    /// <param name="options">Options</param>
    /// <param name="database">Database to backup</param>
    /// <param name="destination">Destination stream</param>
    /// <param name="cancellationToken"></param>
    public static async Task BackupAsync(
        string connectionString,
        PgBackupOptions options,
        string database,
        Stream destination,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(connectionString);

        var connection = new NpgsqlConnection(connectionString);
        await using var connectionScope = connection.ConfigureAwait(false);
        await BackupAsync(connection, options, database, destination, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Runs a <c>pg_dump</c> command to backup a PostgreSQL database to a stream
    /// </summary>
    /// <remarks>
    /// On Windows, <c>pg_dump</c> writes scripts to <c>stdout</c> with CRLF, which changes the content of functions and other strings.
    /// So <see cref="PgBackupFormat.Plain"/> backups are written to a temporary file there first, and then copied to the stream
    /// </remarks>
    /// <param name="connectionString">Connection string, which includes the database to backup</param>
    /// <param name="options">Options</param>
    /// <param name="destination">Destination stream</param>
    /// <param name="cancellationToken"></param>
    public static async Task BackupAsync(
        string connectionString,
        PgBackupOptions options,
        Stream destination,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(connectionString);

        var connection = new NpgsqlConnection(connectionString);
        await using var connectionScope = connection.ConfigureAwait(false);
        await BackupAsync(connection, options, destination, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Runs a <c>pg_dump</c> command to backup a PostgreSQL database to a stream
    /// </summary>
    /// <remarks>
    /// On Windows, <c>pg_dump</c> writes scripts to <c>stdout</c> with CRLF, which changes the content of functions and other strings.
    /// So <see cref="PgBackupFormat.Plain"/> backups are written to a temporary file there first, and then copied to the stream
    /// </remarks>
    /// <param name="connection">Connection to the database to backup. The tool uses its own connection</param>
    /// <param name="options">Options</param>
    /// <param name="destination">Destination stream</param>
    /// <param name="cancellationToken"></param>
    public static Task BackupAsync(
        NpgsqlConnection connection,
        PgBackupOptions options,
        Stream destination,
        CancellationToken cancellationToken = default) =>
        BackupAsync(connection, options, GetDatabase(connection), destination, cancellationToken);

    /// <summary>
    /// Runs a <c>pg_dump</c> command to backup a PostgreSQL database to a stream
    /// </summary>
    /// <remarks>
    /// On Windows, <c>pg_dump</c> writes scripts to <c>stdout</c> with CRLF, which changes the content of functions and other strings.
    /// So <see cref="PgBackupFormat.Plain"/> backups are written to a temporary file there first, and then copied to the stream
    /// </remarks>
    /// <param name="connection">Connection to the server. The tool uses its own connection</param>
    /// <param name="options">Options</param>
    /// <param name="database">Database to backup</param>
    /// <param name="destination">Destination stream</param>
    /// <param name="cancellationToken"></param>
    public static async Task BackupAsync(
        NpgsqlConnection connection,
        PgBackupOptions options,
        string database,
        Stream destination,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentException.ThrowIfNullOrEmpty(database);

        if (options.FileName != null)
            throw new ArgumentException("FileName must be null", nameof(options));

        // Avoids CRLF (see remarks). --file=- has the same problem
        if (OperatingSystem.IsWindows() && (options.Format is null or PgBackupFormat.Plain))
        {
            using var file = new TempFile();
            await RunAsync(connection, options, file.Path, database, null, cancellationToken).ConfigureAwait(false);
            using var stream = new FileStream(file.Path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.Asynchronous);
            await stream.CopyToAsync(destination, cancellationToken).ConfigureAwait(false);
            return;
        }

        await RunAsync(connection, options, null, database, destination, cancellationToken).ConfigureAwait(false);
    }

    #endregion

    private static async Task RunAsync(
        NpgsqlConnection connection,
        PgBackupOptions options,
        string? file,
        string database,
        Stream? destination,
        CancellationToken ct)
    {
        var server = await PgConnectionInfo.GetAsync(connection, ct).ConfigureAwait(false);
        var pgDump = PgToolFinder.FindPgTool(ToolName, server.ServerVersion, options.InstallLocation, options.ToolSelection);

        using var toolConnection = new ToolConnection(server, database);
        var args = options.GetArgs();
        if (file != null)
            args = args.Append($"--file={file}");
        args = args.Append($"--dbname={toolConnection.DatabaseArg}")
            .Append("--no-password"); // Never prompt for it

        await LongCmdRunner.RunAsync(pgDump, args, toolConnection.Environment, null, destination, ct).ConfigureAwait(false);
    }

    internal const string ToolName = "pg_dump";

    /// <summary>
    /// Gets the database of a connection
    /// </summary>
    internal static string GetDatabase(NpgsqlConnection connection)
    {
        ArgumentNullException.ThrowIfNull(connection);
        // Npgsql uses the name of the user if it isn't specified, which is easy to do by mistake
        var database = new NpgsqlConnectionStringBuilder(connection.ConnectionString).Database;
        return database is { Length: > 0 }
            ? database
            : throw new ArgumentException("The connection must specify a database", nameof(connection));
    }
}
