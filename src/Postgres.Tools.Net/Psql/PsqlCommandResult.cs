using JetBrains.Annotations;

namespace Postgres.Tools.Net.Psql;

/// <summary>
/// What to do after a backslash command was executed (<c>backslashResult</c> in PostgreSQL)
/// </summary>
[PublicAPI]
public enum PsqlCommandResult
{
    /// <summary>The command isn't valid. This is an error</summary>
    Unknown,

    /// <summary>The command was executed. Continue with the script</summary>
    Handled,

    /// <summary>Execute the SQL that precedes the command, as <c>\g</c> does</summary>
    SendQuery,

    /// <summary>Stop executing the script, without an error</summary>
    Quit
}
