namespace Postgres.Tools.Net;

/// <summary>
/// Section of a backup
/// </summary>
public enum PgBackupSection
{
    /// <summary>
    /// Definitions of everything that isn't in <see cref="PostData"/>
    /// </summary>
    PreData,

    /// <summary>
    /// Data of tables, large objects, values of sequences, and statistics of tables
    /// </summary>
    Data,

    /// <summary>
    /// Definitions of indexes, triggers, rules, and constraints (except validated check and not-null constraints), and statistics of indexes
    /// </summary>
    PostData
}
