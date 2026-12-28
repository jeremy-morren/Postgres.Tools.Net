using JetBrains.Annotations;

namespace Postgres.Tools.Net;

/// <summary>
/// Which version of a PostgreSQL tool to use, if multiple are installed
/// </summary>
/// <remarks>
/// Only the major version is compared. If there are multiple minor versions of it, then the latest is used.
/// The tools don't support servers that are newer than themselves, so an older version is never used
/// </remarks>
[PublicAPI]
public enum PgToolSelection
{
    /// <summary>
    /// The same version as the server. Throws a <see cref="PgToolNotFoundException"/> if it isn't installed
    /// </summary>
    MatchVersion,

    /// <summary>
    /// The same version as the server. If it isn't installed, then the earliest version that is newer
    /// </summary>
    /// <remarks>
    /// <see cref="PgRestore"/> also uses a newer version if the backup was created by one, because older versions may not be able to read it
    /// </remarks>
    PreferMatchingVersion,

    /// <summary>
    /// The newest version that is installed
    /// </summary>
    Newest
}
