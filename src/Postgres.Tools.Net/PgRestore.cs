using System.Text.RegularExpressions;
using JetBrains.Annotations;
using Postgres.Tools.Net.Commands;

namespace Postgres.Tools.Net;

/// <summary>
/// Wrapper around the <c>pg_restore</c> tool
/// </summary>
/// <remarks>
/// <para>
/// <see cref="PgRestoreOptions.ToolSelection"/> specifies which version of <c>pg_restore</c> is used
/// </para>
/// <para>
/// To restore plain-text dumps, use <see cref="Psql.PsqlRestore"/>. Use <see cref="PgBackupFile"/> to detect the format.
/// </para>
/// </remarks>
[PublicAPI]
public static class PgRestore
{
    /// <summary>
    /// Restores a PostgreSQL database from a file (using <c>pg_restore</c>)
    /// </summary>
    /// <param name="connectionString">Connection string</param>
    /// <param name="options">Restore options. If they don't have a <see cref="PgRestoreOptions.Database"/>, then that of the connection is used</param>
    /// <param name="filename">Source filename</param>
    /// <param name="cancellationToken"></param>
    /// <returns>The standard output of the pg_restore command</returns>
    public static async Task<string> RestoreAsync(
        string connectionString,
        PgRestoreOptions options,
        string filename,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(connectionString);

        var connection = new NpgsqlConnection(connectionString);
        await using var connectionScope = connection.ConfigureAwait(false);
        return await RestoreAsync(connection, options, filename, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Restores a PostgreSQL database from a file (using <c>pg_restore</c>)
    /// </summary>
    /// <param name="connection">Connection. The tool uses its own connection</param>
    /// <param name="options">Restore options. If they don't have a <see cref="PgRestoreOptions.Database"/>, then that of the connection is used</param>
    /// <param name="filename">Source filename</param>
    /// <param name="cancellationToken"></param>
    /// <returns>The standard output of the pg_restore command</returns>
    public static async Task<string> RestoreAsync(
        NpgsqlConnection connection,
        PgRestoreOptions options,
        string filename,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrEmpty(filename);

        var info = await PgBackupFile.GetInfoAsync(filename, cancellationToken).ConfigureAwait(false);
        return await RestoreAsync(connection, options, info, filename, null, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Restores a PostgreSQL database from a stream (using <c>pg_restore</c>)
    /// </summary>
    /// <param name="connectionString">Connection string</param>
    /// <param name="options">Restore options. If they don't have a <see cref="PgRestoreOptions.Database"/>, then that of the connection is used</param>
    /// <param name="source">Source stream</param>
    /// <param name="cancellationToken"></param>
    /// <returns>The standard output of the pg_restore command</returns>
    public static async Task<string> RestoreAsync(
        string connectionString,
        PgRestoreOptions options,
        Stream source,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(connectionString);

        var connection = new NpgsqlConnection(connectionString);
        await using var connectionScope = connection.ConfigureAwait(false);
        return await RestoreAsync(connection, options, source, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Restores a PostgreSQL database from a stream (using <c>pg_restore</c>)
    /// </summary>
    /// <param name="connection">Connection. The tool uses its own connection</param>
    /// <param name="options">Restore options. If they don't have a <see cref="PgRestoreOptions.Database"/>, then that of the connection is used</param>
    /// <param name="source">Source stream</param>
    /// <param name="cancellationToken"></param>
    /// <returns>The standard output of the pg_restore command</returns>
    public static async Task<string> RestoreAsync(
        NpgsqlConnection connection,
        PgRestoreOptions options,
        Stream source,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(source);

        // The caller disposes the source, so the stream isn't disposed here
        var (info, stream) = await PgBackupFile.PeekAsync(source, cancellationToken).ConfigureAwait(false);
        return await RestoreAsync(connection, options, info, null, stream, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<string> RestoreAsync(
        NpgsqlConnection connection,
        PgRestoreOptions options,
        PgBackupInfo info,
        string? filename,
        Stream? source,
        CancellationToken ct)
    {
        if (info.IsText)
            throw new InvalidDataException($"The backup is not an archive. If it is a plain-text dump, use {nameof(Psql.PsqlRestore)} to restore it");

        // With these options, pg_restore doesn't connect to a database
        var restore = options.FileName == null && !options.List;
        var database = restore ? options.Database ?? PgBackup.GetDatabase(connection) : "";
        var server = await ConnectionInfo.GetAsync(connection, ct).ConfigureAwait(false);
        var tool = FindTool(server.ServerVersion, info.ToolVersion, options);
        if (restore && server.ServerVersion.Major < TransactionTimeoutVersion
            && (options.ExitOnError || options.SingleTransaction || options.TransactionSize != null))
            ValidateExitOnError(tool, server.ServerVersion);

        using var toolConnection = new ToolConnection(server, database);
        var args = CommandHelpers.GetArgs(options, OptionNames)
            .Where(a => !a.StartsWith("--dbname=", StringComparison.Ordinal))
            .Prepend("--no-password"); // Never prompt for it
        if (restore)
            args = args.Prepend($"--dbname={toolConnection.DatabaseArg}");
        if (filename != null)
            args = args.Append(filename);

        try
        {
            return await LongCmdRunner.RunAsync(tool, args, toolConnection.Environment, source, ct).ConfigureAwait(false);
        }
        catch (PgToolCommandFailedException e) when (
            server.ServerVersion.Major < TransactionTimeoutVersion
            && IsOnlyUnsupportedSetting(e.StdError)
            && PgToolFinder.GetToolVersion(tool).Major >= TransactionTimeoutVersion)
        {
            return "";
        }
    }

    /// <summary>
    /// Finds the version to use. It must support the server, and if there is a choice, be able to read the backup
    /// </summary>
    private static string FindTool(Version server, Version? backup, PgRestoreOptions options)
    {
        if (options.ToolSelection != PgToolSelection.PreferMatchingVersion || backup == null || backup.Major <= server.Major)
            return PgToolFinder.FindPgTool(ToolName, server, options.InstallLocation, options.ToolSelection);
        try
        {
            return PgToolFinder.FindPgTool(ToolName, backup, options.InstallLocation, options.ToolSelection);
        }
        catch (PgToolNotFoundException)
        {
            // The format rarely changes, so an older version can usually read it. If not, then pg_restore has a clear error
            return PgToolFinder.FindPgTool(ToolName, server, options.InstallLocation, options.ToolSelection);
        }
    }

    /// <summary>
    /// The version that added the <c>transaction_timeout</c> setting
    /// </summary>
    private const int TransactionTimeoutVersion = 17;

    /// <summary>
    /// Newer versions of pg_restore always set <c>transaction_timeout</c> first. If the server doesn't have the setting,
    /// then they can't restore anything with these options
    /// </summary>
    private static void ValidateExitOnError(string tool, Version server)
    {
        var version = PgToolFinder.GetToolVersion(tool);
        if (version.Major >= TransactionTimeoutVersion)
            throw new NotSupportedException(
                $"{nameof(PgRestoreOptions.ExitOnError)}, {nameof(PgRestoreOptions.SingleTransaction)} and {nameof(PgRestoreOptions.TransactionSize)} are not supported " +
                $"by pg_restore {version} for a server with version {server}. Install the tools of version {server.Major}, " +
                $"don't use these options, or use a plain-text backup with {nameof(Psql.PsqlRestore)}");
    }

    /// <summary>
    /// Whether the only error is a setting that the server doesn't have
    /// </summary>
    /// <remarks>
    /// Since version 17, pg_restore always sets <c>transaction_timeout</c>, even if the server is older.
    /// Everything was restored, but it returns an error.
    /// The output also has the text of statements that failed, which is from the backup. So only the last line is
    /// reliable, and only if both versions are ones that always have this error
    /// </remarks>
    internal static bool IsOnlyUnsupportedSetting(string? stdError) =>
        stdError != null
        && IgnoredErrorsRegex.Match(stdError) is { Success: true } count
        && count.Groups[1].Value == "1"
        && UnsupportedSettingRegex.IsMatch(stdError);

    private static readonly Regex IgnoredErrorsRegex = new(@"^pg_restore: .*: (\d+)\s*\z", RegexOptions.Multiline | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly Regex UnsupportedSettingRegex = new(@": SET transaction_timeout = 0;\s*$", RegexOptions.Multiline | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    internal const string ToolName = "pg_restore";

    internal static readonly Dictionary<string, string> OptionNames = new()
    {
        { nameof(PgRestoreOptions.Database), "--dbname" },
        { nameof(PgRestoreOptions.Format), "--format" },
        { nameof(PgRestoreOptions.DataOnly), "--data-only" },
        { nameof(PgRestoreOptions.DisableTriggers), "--disable-triggers" },
        { nameof(PgRestoreOptions.Clean), "--clean" },
        { nameof(PgRestoreOptions.Create), "--create" },
        { nameof(PgRestoreOptions.IfExists), "--if-exists"},
        { nameof(PgRestoreOptions.ExitOnError), "--exit-on-error" },
        { nameof(PgRestoreOptions.Indexes), "--index" },
        { nameof(PgRestoreOptions.Schemas), "--schema" },
        { nameof(PgRestoreOptions.ExcludeSchemas), "--exclude-schema" },
        { nameof(PgRestoreOptions.Tables), "--table" },
        { nameof(PgRestoreOptions.Triggers), "--trigger" },
        { nameof(PgRestoreOptions.Functions), "--function" },
        { nameof(PgRestoreOptions.NoOwner), "--no-owner" },
        { nameof(PgRestoreOptions.NoPrivileges), "--no-privileges" },
        { nameof(PgRestoreOptions.SingleTransaction), "--single-transaction" },
        { nameof(PgRestoreOptions.Jobs), "--jobs" },
        { nameof(PgRestoreOptions.Verbose), "--verbose" },
        { nameof(PgRestoreOptions.FileName), "--file" },
        { nameof(PgRestoreOptions.List), "--list" },
        { nameof(PgRestoreOptions.NoDataForFailedTables), "--no-data-for-failed-tables" },
        { nameof(PgRestoreOptions.SchemaOnly), "--schema-only" },
        { nameof(PgRestoreOptions.Superuser), "--superuser" },
        { nameof(PgRestoreOptions.TransactionSize), "--transaction-size" },
        { nameof(PgRestoreOptions.UseList), "--use-list" },
        { nameof(PgRestoreOptions.EnableRowSecurity), "--enable-row-security" },
        { nameof(PgRestoreOptions.Filter), "--filter" },
        { nameof(PgRestoreOptions.NoComments), "--no-comments" },
        { nameof(PgRestoreOptions.NoData), "--no-data" },
        { nameof(PgRestoreOptions.NoPolicies), "--no-policies" },
        { nameof(PgRestoreOptions.NoPublications), "--no-publications" },
        { nameof(PgRestoreOptions.NoSchema), "--no-schema" },
        { nameof(PgRestoreOptions.NoSecurityLabels), "--no-security-labels" },
        { nameof(PgRestoreOptions.NoStatistics), "--no-statistics" },
        { nameof(PgRestoreOptions.NoSubscriptions), "--no-subscriptions" },
        { nameof(PgRestoreOptions.NoTableAccessMethod), "--no-table-access-method" },
        { nameof(PgRestoreOptions.NoTablespaces), "--no-tablespaces" },
        { nameof(PgRestoreOptions.RestrictKey), "--restrict-key" },
        { nameof(PgRestoreOptions.Role), "--role" },
        { nameof(PgRestoreOptions.Sections), "--section" },
        { nameof(PgRestoreOptions.Statistics), "--statistics" },
        { nameof(PgRestoreOptions.StatisticsOnly), "--statistics-only" },
        { nameof(PgRestoreOptions.StrictNames), "--strict-names" },
        { nameof(PgRestoreOptions.UseSetSessionAuthorization), "--use-set-session-authorization" },
    };
}
