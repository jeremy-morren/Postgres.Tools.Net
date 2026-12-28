using JetBrains.Annotations;

namespace Postgres.Tools.Net;

/// <summary>
/// Section of a backup
/// </summary>
[PublicAPI]
public enum PgBackupSection
{
    /// <summary>
    /// Definitions of everything that isn't in <see cref="PostData"/>
    /// </summary>
    PreData,

    /// <summary>
    /// Data of tables, large objects, and values of sequences
    /// </summary>
    Data,

    /// <summary>
    /// Definitions of indexes, triggers, rules, and constraints (except validated check and not-null constraints)
    /// </summary>
    PostData
}
