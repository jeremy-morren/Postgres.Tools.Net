namespace Postgres.Tools.Net.Psql.Scanner;

/// <summary>
/// Termination states for <see cref="PsqlScanner.Scan"/> (<c>PsqlScanResult</c>)
/// </summary>
internal enum PsqlScanResult
{
    /// <summary>found command-ending semicolon</summary>
    Semicolon,
    /// <summary>found backslash command</summary>
    Backslash,
    /// <summary>end of line, SQL statement incomplete</summary>
    Incomplete,
    /// <summary>end of line, SQL possibly complete</summary>
    EndOfLine
}

/// <summary>
/// Quoting request types for <see cref="PsqlScanCallbacks.GetVariable"/> (<c>PsqlScanQuoteType</c>)
/// </summary>
internal enum PsqlScanQuoteType
{
    /// <summary>just return the actual value</summary>
    Plain,
    /// <summary>add quotes to make a valid SQL literal</summary>
    SqlLiteral,
    /// <summary>quote if needed to make a SQL identifier</summary>
    SqlIdentifier,
    /// <summary>quote if needed to be safe in a shell cmd</summary>
    ShellArgument
}

/// <summary>
/// Callback functions to be used by the lexer (<c>PsqlScanCallbacks</c>)
/// </summary>
internal sealed class PsqlScanCallbacks
{
    /// <summary>
    /// Fetches the value of a variable, or <c>null</c> if unknown
    /// </summary>
    public required Func<string, PsqlScanQuoteType, string?> GetVariable { get; init; }

    /// <summary>
    /// Runs a shell command that is in backticks, and returns its output
    /// </summary>
    public required Func<string, string> EvaluateBacktick { get; init; }

    /// <summary>
    /// Reports a warning
    /// </summary>
    public required Action<string> Warn { get; init; }
}

/// <summary>
/// Parts of the lexer state to restore after skipping a branch of <c>\if</c> (<c>PsqlScanStateSave</c>)
/// </summary>
internal sealed record PsqlScanStateSave(int ParenDepth, int BeginDepth, int CopyStdinCount, int InitIdentsCount, byte[] InitIdents);
