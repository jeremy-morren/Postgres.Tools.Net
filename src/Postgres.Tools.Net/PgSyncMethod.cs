using JetBrains.Annotations;

namespace Postgres.Tools.Net;

/// <summary>
/// How <c>pg_dump</c> writes files safely to disk
/// </summary>
[PublicAPI]
public enum PgSyncMethod
{
    /// <summary>
    /// Synchronize each file
    /// </summary>
    Fsync,

    /// <summary>
    /// Synchronize the whole file system. Only for Linux
    /// </summary>
    SyncFs
}
