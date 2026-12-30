namespace Postgres.Tools.Net;

/// <summary>
/// Information about a backup
/// </summary>
public sealed class PgBackupInfo
{
    internal PgBackupInfo(
        PgBackupFormat? format,
        PgBackupCompression compression = PgBackupCompression.None,
        Version? toolVersion = null,
        Version? serverVersion = null)
    {
        Format = format;
        Compression = compression;
        ToolVersion = toolVersion;
        ServerVersion = serverVersion;
    }

    /// <summary>
    /// Format, or <c>null</c> if it isn't a format of <c>pg_dump</c>
    /// </summary>
    public PgBackupFormat? Format { get; }

    /// <summary>
    /// Whether the backup is an SQL script. Use <see cref="Psql.PsqlRestore"/> to restore it, and <see cref="PgRestore"/> for others
    /// </summary>
    public bool IsText => Format == PgBackupFormat.Plain;

    /// <summary>
    /// Compression of the whole file, which <c>pg_dump</c> only uses for scripts. The custom and directory formats instead compress the data of each table
    /// </summary>
    public PgBackupCompression Compression { get; }

    /// <summary>
    /// Version of <c>pg_dump</c> that created the backup, or <c>null</c> if it is unknown (such as for scripts)
    /// </summary>
    /// <remarks>
    /// Older versions of <c>pg_restore</c> might not be able to read the backup
    /// </remarks>
    public Version? ToolVersion { get; }

    /// <summary>
    /// Version of the server that the backup is of, or <c>null</c> if it is unknown (such as for scripts)
    /// </summary>
    public Version? ServerVersion { get; }
}
