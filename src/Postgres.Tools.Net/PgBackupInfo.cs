using JetBrains.Annotations;

namespace Postgres.Tools.Net;

/// <summary>
/// Compression of a whole backup file. The custom and directory formats instead compress the data of each table
/// </summary>
[PublicAPI]
public enum PgBackupCompression
{
    /// <summary>Not compressed</summary>
    None,
    /// <summary>gzip</summary>
    Gzip,
    /// <summary>LZ4</summary>
    Lz4,
    /// <summary>Zstandard</summary>
    Zstd
}

/// <summary>
/// Information about a backup
/// </summary>
[PublicAPI]
public sealed class PgBackupInfo
{
    internal PgBackupInfo() {}

    /// <summary>
    /// Format, or <c>null</c> if it isn't a format of <c>pg_dump</c>
    /// </summary>
    public PgBackupFormat? Format { get; internal init; }

    /// <summary>
    /// Whether the backup is an SQL script. Use <see cref="Psql.PsqlRestore"/> to restore it, and <see cref="PgRestore"/> for others
    /// </summary>
    public bool IsText => Format == PgBackupFormat.Plain;

    /// <summary>
    /// Compression of the file. <c>pg_dump</c> only compresses scripts as a whole
    /// </summary>
    public PgBackupCompression Compression { get; internal init; }

    /// <summary>
    /// Version of <c>pg_dump</c> that created the backup, or <c>null</c> if it is unknown (such as for scripts)
    /// </summary>
    /// <remarks>
    /// Older versions of <c>pg_restore</c> might not be able to read the backup
    /// </remarks>
    public Version? ToolVersion { get; internal init; }

    /// <summary>
    /// Version of the server that the backup is of, or <c>null</c> if it is unknown (such as for scripts)
    /// </summary>
    public Version? ServerVersion { get; internal init; }
}
