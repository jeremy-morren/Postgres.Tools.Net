namespace Postgres.Tools.Net;

/// <summary>
/// Compression formats of <c>pg_dump</c>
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
