using JetBrains.Annotations;

namespace Postgres.Tools.Net.Psql;

/// <summary>
/// An error in a script
/// </summary>
/// <param name="Source">Name of the script</param>
/// <param name="LineNumber">Line of the script that was being executed. For SQL, the line where the statement ends</param>
/// <param name="Statement">The SQL or the backslash command that failed</param>
/// <param name="Exception">The error. For SQL, this is a <see cref="PostgresException"/></param>
[PublicAPI]
public sealed record PsqlScriptError(string Source, int LineNumber, string Statement, Exception Exception);
