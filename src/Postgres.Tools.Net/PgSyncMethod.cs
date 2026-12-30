using System.Runtime.Versioning;

namespace Postgres.Tools.Net;

/// <summary>
/// How <c>pg_dump</c> writes files safely to disk
/// </summary>
public enum PgSyncMethod
{
    /// <summary>
    /// Synchronize each file
    /// </summary>
    Fsync,

    /// <summary>
    /// Synchronize the whole file system
    /// </summary>
    /// <remarks>Only supported by <c>pg_dump</c> on Linux, not on macOS or Windows</remarks>
    [SupportedOSPlatform("linux")]
    SyncFs
}
