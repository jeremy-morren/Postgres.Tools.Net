namespace Postgres.Tools.Net.Psql;

/// <summary>
/// Options for <see cref="PsqlRestore"/>
/// </summary>
public class PsqlRestoreOptions
{
    /// <summary>
    /// Executes the commands of the script. Defaults to <see cref="PsqlCommandHandler"/>, which doesn't access files or run programs
    /// </summary>
    public IPsqlCommandHandler Handler { get; set; } = new PsqlCommandHandler();

    /// <summary>
    /// Stop at the first error, by throwing a <see cref="PsqlScriptException"/>. Defaults to <c>true</c>, unlike <c>psql</c>
    /// </summary>
    /// <remarks>
    /// The script can change this, with <c>\set ON_ERROR_STOP</c>.
    /// If <c>false</c>, then the errors are in <see cref="PsqlRestoreResult.Errors"/>.
    /// </remarks>
    public bool OnErrorStop { get; set; } = true;

    /// <summary>
    /// Execute the script in a single transaction (<c>--single-transaction</c> switch)
    /// </summary>
    /// <remarks>
    /// The script must not contain commands that can't be executed in a transaction, e.g. <c>CREATE DATABASE</c>
    /// </remarks>
    public bool SingleTransaction { get; set; }

    /// <summary>
    /// Encoding of the script. Defaults to <see cref="PgEncoding.Utf8"/>
    /// </summary>
    /// <remarks>
    /// The scripts of <c>pg_dump</c> set their encoding with <c>SET client_encoding</c>, so this isn't required for them.
    /// <see cref="PgEncoding.EucTw"/>, <see cref="PgEncoding.EucJis2004"/>, <see cref="PgEncoding.ShiftJis2004"/>, <see cref="PgEncoding.MuleInternal"/>,
    /// <see cref="PgEncoding.Latin6"/>, <see cref="PgEncoding.Latin8"/>, and <see cref="PgEncoding.Latin10"/> are not supported, because .NET doesn't have them
    /// </remarks>
    public PgEncoding Encoding { get; set; } = PgEncoding.Utf8;

    /// <summary>
    /// Variables to set before executing the script (<c>--set</c> option)
    /// </summary>
    public IDictionary<string, string> Variables { get; } = new Dictionary<string, string>();

    /// <summary>
    /// Where to write the output of commands such as <c>\echo</c>. By default, output is ignored
    /// </summary>
    public TextWriter? Output { get; set; }

    /// <summary>
    /// Restore the settings of the connection after executing the script. Defaults to <c>true</c>
    /// </summary>
    /// <remarks>
    /// The scripts of <c>pg_dump</c> change settings of the session. For example, they set <c>search_path</c> to be empty
    /// </remarks>
    public bool RestoreSessionSettings { get; set; } = true;

    /// <summary>
    /// Timeout for each SQL statement. Defaults to <see cref="TimeSpan.Zero"/>, which is no timeout
    /// </summary>
    /// <remarks>
    /// Has no effect on .NET Framework and .NET Core 2, because async commands of Npgsql don't time out there. Use a cancellation token instead
    /// </remarks>
    public TimeSpan CommandTimeout { get; set; } = TimeSpan.Zero;
}

/// <summary>
/// Result of executing a script
/// </summary>
/// <param name="StatementCount">Number of SQL statements that succeeded</param>
/// <param name="Errors">Errors in the script. Always empty if <see cref="PsqlRestoreOptions.OnErrorStop"/> is <c>true</c></param>
public sealed record PsqlRestoreResult(int StatementCount, IReadOnlyList<PsqlScriptError> Errors);
