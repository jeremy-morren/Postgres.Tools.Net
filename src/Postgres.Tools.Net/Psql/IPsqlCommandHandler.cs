using JetBrains.Annotations;

namespace Postgres.Tools.Net.Psql;

/// <summary>
/// Executes the commands of a <c>psql</c> script
/// </summary>
/// <remarks>
/// <para>
/// To support a command that <see cref="PsqlCommandHandler"/> doesn't, or to change how a command is executed, override its methods.
/// Implement this interface to control everything.
/// </para>
/// <para>
/// Commands that only affect how the script is read don't use the handler:
/// <c>\if</c>, <c>\elif</c>, <c>\else</c>, <c>\endif</c>, <c>\set</c>, <c>\unset</c>, <c>\g</c>, <c>\gx</c>, <c>\gset</c>, <c>\gexec</c>,
/// <c>\r</c>, <c>\q</c>, <c>\restrict</c>, and <c>\unrestrict</c>.
/// Commands in the inactive branches of <c>\if</c>, or that <c>\restrict</c> forbids, aren't passed to the handler.
/// </para>
/// <para>
/// If a method throws a <see cref="PostgresException"/> or a <see cref="PsqlCommandException"/>, then the script continues
/// if <see cref="PsqlRestoreOptions.OnErrorStop"/> is <c>false</c>. All other exceptions stop the script.
/// </para>
/// </remarks>
[PublicAPI]
public interface IPsqlCommandHandler
{
    /// <summary>
    /// Executes SQL
    /// </summary>
    /// <param name="session">State of the script</param>
    /// <param name="statements">
    /// The statements to execute. There are only multiple if they are separated with <c>\;</c>, which means that they should be sent together
    /// </param>
    /// <param name="cancellationToken"></param>
    Task ExecuteQueryAsync(PsqlSession session, IReadOnlyList<string> statements, CancellationToken cancellationToken);

    /// <summary>
    /// Executes <c>COPY FROM STDIN</c>
    /// </summary>
    /// <param name="session">State of the script</param>
    /// <param name="statement">The <c>COPY</c> statement</param>
    /// <param name="data">
    /// The data that follows the statement in the script, without the end marker (<c>\.</c>).
    /// It is UTF-8, unless the statement specifies another encoding. Data that isn't read is skipped
    /// </param>
    /// <param name="cancellationToken"></param>
    Task CopyInAsync(PsqlSession session, string statement, Stream data, CancellationToken cancellationToken);

    /// <summary>
    /// Executes a backslash command
    /// </summary>
    /// <param name="session">State of the script</param>
    /// <param name="command">Command, which also reads the arguments</param>
    /// <param name="cancellationToken"></param>
    Task<PsqlCommandResult> ExecuteCommandAsync(PsqlSession session, PsqlBackslashCommand command, CancellationToken cancellationToken);

    /// <summary>
    /// Executes a shell command that is in backticks in the arguments of a backslash command
    /// </summary>
    /// <param name="session">State of the script</param>
    /// <param name="shellCommand">Shell command</param>
    /// <returns>Output of the command, which is used as the argument</returns>
    string EvaluateBacktick(PsqlSession session, string shellCommand);
}
