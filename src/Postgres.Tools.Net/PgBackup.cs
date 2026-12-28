using JetBrains.Annotations;
using Postgres.Tools.Net.Commands;

namespace Postgres.Tools.Net;

/// <summary>
/// Methods to backup a PostgreSQL database (using <c>pg_dump</c>)
/// </summary>
/// <remarks>
/// <see cref="PgBackupOptions.ToolSelection"/> specifies which version of <c>pg_dump</c> is used
/// </remarks>
[PublicAPI]
public static class PgBackup
{
    #region File

    /// <summary>
    /// Runs a pg_dump command to backup a PostgreSQL database to a file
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
    /// Runs a pg_dump command to backup a PostgreSQL database to a file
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
    /// Runs a pg_dump command to backup a PostgreSQL database to a file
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
    /// Runs a pg_dump command to backup a PostgreSQL database to a file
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
    /// Runs a pg_dump command to backup a PostgreSQL database to a stream
    /// </summary>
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
    /// Runs a pg_dump command to backup a PostgreSQL database to a stream
    /// </summary>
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
    /// Runs a pg_dump command to backup a PostgreSQL database to a stream
    /// </summary>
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
    /// Runs a pg_dump command to backup a PostgreSQL database to a stream
    /// </summary>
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

        // On Windows, pg_dump writes scripts to stdout with CRLF, which changes the content of functions and other strings
        if (OperatingSystem.IsWindows() && (options.Format is null or PgBackupFormat.Plain))
        {
            var file = Path.GetTempFileName();
            try
            {
                await RunAsync(connection, options, file, database, null, cancellationToken).ConfigureAwait(false);
                using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.Asynchronous);
                await stream.CopyToAsync(destination, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                File.Delete(file);
            }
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
        var server = await ConnectionInfo.GetAsync(connection, ct).ConfigureAwait(false);
        var pgDump = PgToolFinder.FindPgTool(ToolName, server.ServerVersion, options.InstallLocation, options.ToolSelection);

        using var toolConnection = new ToolConnection(server, database);
        var args = CommandHelpers.GetArgs(options, OptionNames);
        if (file != null)
            args = args.Append($"{OptionNames[nameof(options.FileName)]}={file}");
        args = args.Append($"--dbname={toolConnection.DatabaseArg}")
            .Append("--no-password"); // Never prompt for it

        await LongCmdRunner.RunAsync(pgDump, args, toolConnection.Environment, null, destination, ct).ConfigureAwait(false);
    }

    internal const string ToolName = "pg_dump";

    internal static readonly Dictionary<string, string> OptionNames = new()
    {
        { nameof(PgBackupOptions.FileName), "--file" },
        { nameof(PgBackupOptions.Format), "--format" },
        { nameof(PgBackupOptions.Jobs), "--jobs" },
        { nameof(PgBackupOptions.Compression), "--compress" },
        { nameof(PgBackupOptions.DataOnly), "--data-only" },
        { nameof(PgBackupOptions.DisableTriggers), "--disable-triggers" },
        { nameof(PgBackupOptions.IncludeBlobs), "--blobs" },
        { nameof(PgBackupOptions.ExcludeBlobs), "--no-blobs" },
        { nameof(PgBackupOptions.Clean), "--clean" },
        { nameof(PgBackupOptions.Create), "--create" },
        { nameof(PgBackupOptions.Encoding), "--encoding" },
        { nameof(PgBackupOptions.Schemas), "--schema" },
        { nameof(PgBackupOptions.ExcludeSchemas), "--exclude-schema" },
        { nameof(PgBackupOptions.NoOwner), "--no-owner" },
        { nameof(PgBackupOptions.SchemaOnly), "--schema-only" },
        { nameof(PgBackupOptions.Tables), "--table" },
        { nameof(PgBackupOptions.ExcludeTables), "--exclude-table" },
        { nameof(PgBackupOptions.NoPrivileges), "--no-privileges" },
        { nameof(PgBackupOptions.Inserts), "--inserts"},
        { nameof(PgBackupOptions.ColumnInserts), "--column-inserts"},
        { nameof(PgBackupOptions.UseIfExists), "--if-exists"},
        { nameof(PgBackupOptions.Verbose), "--verbose" },
        { nameof(PgBackupOptions.BinaryUpgrade), "--binary-upgrade" },
        { nameof(PgBackupOptions.DisableDollarQuoting), "--disable-dollar-quoting" },
        { nameof(PgBackupOptions.ExcludeExtensions), "--exclude-extension" },
        { nameof(PgBackupOptions.ExcludeTablesAndChildren), "--exclude-table-and-children" },
        { nameof(PgBackupOptions.ExcludeTableData), "--exclude-table-data" },
        { nameof(PgBackupOptions.ExcludeTableDataAndChildren), "--exclude-table-data-and-children" },
        { nameof(PgBackupOptions.Extensions), "--extension" },
        { nameof(PgBackupOptions.ExtraFloatDigits), "--extra-float-digits" },
        { nameof(PgBackupOptions.IncludeForeignData), "--include-foreign-data" },
        { nameof(PgBackupOptions.LoadViaPartitionRoot), "--load-via-partition-root" },
        { nameof(PgBackupOptions.LockWaitTimeout), "--lock-wait-timeout" },
        { nameof(PgBackupOptions.NoSync), "--no-sync" },
        { nameof(PgBackupOptions.NoToastCompression), "--no-toast-compression" },
        { nameof(PgBackupOptions.NoUnloggedTableData), "--no-unlogged-table-data" },
        { nameof(PgBackupOptions.OnConflictDoNothing), "--on-conflict-do-nothing" },
        { nameof(PgBackupOptions.QuoteAllIdentifiers), "--quote-all-identifiers" },
        { nameof(PgBackupOptions.RowsPerInsert), "--rows-per-insert" },
        { nameof(PgBackupOptions.SequenceData), "--sequence-data" },
        { nameof(PgBackupOptions.SerializableDeferrable), "--serializable-deferrable" },
        { nameof(PgBackupOptions.Snapshot), "--snapshot" },
        { nameof(PgBackupOptions.Superuser), "--superuser" },
        { nameof(PgBackupOptions.SyncMethod), "--sync-method" },
        { nameof(PgBackupOptions.TablesAndChildren), "--table-and-children" },
        { nameof(PgBackupOptions.EnableRowSecurity), "--enable-row-security" },
        { nameof(PgBackupOptions.Filter), "--filter" },
        { nameof(PgBackupOptions.NoComments), "--no-comments" },
        { nameof(PgBackupOptions.NoData), "--no-data" },
        { nameof(PgBackupOptions.NoPolicies), "--no-policies" },
        { nameof(PgBackupOptions.NoPublications), "--no-publications" },
        { nameof(PgBackupOptions.NoSchema), "--no-schema" },
        { nameof(PgBackupOptions.NoSecurityLabels), "--no-security-labels" },
        { nameof(PgBackupOptions.NoStatistics), "--no-statistics" },
        { nameof(PgBackupOptions.NoSubscriptions), "--no-subscriptions" },
        { nameof(PgBackupOptions.NoTableAccessMethod), "--no-table-access-method" },
        { nameof(PgBackupOptions.NoTablespaces), "--no-tablespaces" },
        { nameof(PgBackupOptions.RestrictKey), "--restrict-key" },
        { nameof(PgBackupOptions.Role), "--role" },
        { nameof(PgBackupOptions.Sections), "--section" },
        { nameof(PgBackupOptions.Statistics), "--statistics" },
        { nameof(PgBackupOptions.StatisticsOnly), "--statistics-only" },
        { nameof(PgBackupOptions.StrictNames), "--strict-names" },
        { nameof(PgBackupOptions.UseSetSessionAuthorization), "--use-set-session-authorization" },
    };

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
