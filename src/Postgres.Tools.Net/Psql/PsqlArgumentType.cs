using JetBrains.Annotations;

namespace Postgres.Tools.Net.Psql;

/// <summary>
/// Different ways to parse an argument of a backslash command (<c>slash_option_type</c> in PostgreSQL)
/// </summary>
[PublicAPI]
public enum PsqlArgumentType
{
    /// <summary>Normal case</summary>
    Normal,

    /// <summary>Treat as SQL identifier: unquoted letters are converted to lower case</summary>
    SqlIdentifier,

    /// <summary>SQL identifier, but don't convert to lower case</summary>
    SqlIdentifierKeepCase,

    /// <summary>It's a filename or pipe. A pipe starts with <c>|</c>, and includes the rest of the line</summary>
    FilePipe,

    /// <summary>The rest of the line</summary>
    WholeLine
}
