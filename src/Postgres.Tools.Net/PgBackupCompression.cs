namespace Postgres.Tools.Net;

/// <summary>
/// Compression of a whole backup file. The custom and directory formats instead compress the data of each table
/// </summary>
public enum PgBackupCompression
{
    /// <summary>Not compressed</summary>
    None,
    /// <summary><c>gzip</c></summary>
    Gzip,
    /// <summary><c>lz4</c></summary>
    Lz4,
    /// <summary><c>zstd</c></summary>
    Zstd
}
