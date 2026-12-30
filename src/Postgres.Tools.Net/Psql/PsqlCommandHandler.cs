using System.Globalization;

namespace Postgres.Tools.Net.Psql;

/// <summary>
/// Executes the commands of a script with its connection
/// </summary>
/// <remarks>
/// <para>
/// A script can come from an untrusted source, so by default, commands that access files or run programs throw a
/// <see cref="PsqlNotSupportedException"/>. To support them, override:
/// </para>
/// <list type="bullet">
/// <item><see cref="OpenIncludeAsync"/> for <c>\i</c> and <c>\ir</c></item>
/// <item><see cref="OpenCopySourceAsync"/> and <see cref="OpenCopyDestinationAsync"/> for <c>\copy</c> with a file or program</item>
/// <item><see cref="ExecuteShellAsync"/> for <c>\!</c></item>
/// <item><see cref="EvaluateBacktick"/> for shell commands in backticks</item>
/// <item><see cref="ExecuteOtherAsync"/> for all other commands</item>
/// </list>
/// <para>
/// Commands that only change the format of the output (such as <c>\pset</c>) are ignored.
/// </para>
/// </remarks>
public class PsqlCommandHandler : IPsqlCommandHandler
{
    /// <summary>
    /// Command timeout for Npgsql, in seconds
    /// </summary>
    internal static int GetTimeout(PsqlSession session) => (int)Math.Ceiling(session.Options.CommandTimeout.TotalSeconds);

    /// <inheritdoc />
    public virtual async Task ExecuteQueryAsync(PsqlSession session, IReadOnlyList<string> statements, CancellationToken cancellationToken)
    {
        if (statements.Any(PsqlCopyCommand.IsCopyToStdout))
        {
            if (statements.Count > 1)
                throw new PsqlNotSupportedException("COPY TO STDOUT is not supported in a query with multiple commands (\\;)");
            await CopyOutAsync(session, statements[0], cancellationToken).ConfigureAwait(false);
            return;
        }

        if (statements.Count == 1 && IsUnsupportedSetting(session, statements[0]))
            return;

        var batch = session.Connection.CreateBatch();
        await using var batchScope = batch.ConfigureAwait(false);
        batch.Timeout = GetTimeout(session);
        foreach (var statement in statements)
            batch.BatchCommands.Add(NpgsqlRawText.CreateBatchCommand(statement));
        await batch.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        if (batch.BatchCommands.Count > 0)
            session.Variables[PsqlVariables.RowCountName] =
                batch.BatchCommands[batch.BatchCommands.Count - 1].Rows.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Whether the statement is one that <c>pg_dump</c> always writes, even if the server is older and doesn't have the setting
    /// </summary>
    /// <remarks>
    /// Without this, a dump that a newer <c>pg_dump</c> created of an older server couldn't be restored to that server
    /// </remarks>
    private static bool IsUnsupportedSetting(PsqlSession session, string statement) =>
        statement == "SET transaction_timeout = 0;" && session.Connection.PostgreSqlVersion.Major < 17;

    /// <inheritdoc />
    public virtual async Task CopyInAsync(PsqlSession session, string statement, Stream data, CancellationToken cancellationToken)
    {
        using var writer = await NpgsqlCopy.BeginTextImportAsync(
            session.Connection, PsqlCopyCommand.RemoveLeadingComments(statement), GetTimeout(session), cancellationToken).ConfigureAwait(false);
        try
        {
            // Write the bytes directly to the underlying stream, since they are already encoded
            await data.CopyToAsync(writer.BaseStream, 64 * 1024, cancellationToken).ConfigureAwait(false);
            await FinishAsync(writer).ConfigureAwait(false);
        }
        catch (Exception e) when (e is not PostgresException)
        {
            // Otherwise the data that was already written would be committed
            await writer.CancelAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>
    /// Completes the copy. The server returns errors in the data here
    /// </summary>
    private static async Task FinishAsync(StreamWriter writer) =>
#if !NETSTANDARD2_0
        await writer.DisposeAsync().ConfigureAwait(false);
#else
        // There is no asynchronous alternative on this framework
        await Task.Run(writer.Dispose).ConfigureAwait(false);
#endif

    /// <summary>
    /// Executes <c>COPY TO STDOUT</c>. By default, writes to <see cref="PsqlRestoreOptions.Output"/>
    /// </summary>
    protected virtual async Task CopyOutAsync(PsqlSession session, string statement, CancellationToken cancellationToken)
    {
        using var reader = await NpgsqlCopy.BeginTextExportAsync(
            session.Connection, PsqlCopyCommand.RemoveLeadingComments(statement), GetTimeout(session), cancellationToken).ConfigureAwait(false);
        var buffer = new char[8192];
        int read;
        while ((read = await reader.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (session.Options.Output is { } output)
                await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public virtual async Task<PsqlCommandResult> ExecuteCommandAsync(
        PsqlSession session,
        PsqlBackslashCommand command,
        CancellationToken cancellationToken)
    {
        switch (command.Name)
        {
            case "c":
            case "connect":
                await ExecuteConnectAsync(session, command, cancellationToken).ConfigureAwait(false);
                return PsqlCommandResult.Handled;

            case "encoding":
                if (command.ReadArgument() is { } encoding)
                    session.SetEncoding(encoding);
                return PsqlCommandResult.Handled;

            case "echo":
            case "qecho":
            case "warn":
                await WriteAsync(session, ReadEcho(session, command), cancellationToken).ConfigureAwait(false);
                return PsqlCommandResult.Handled;

            case "p":
            case "print":
                await WriteAsync(session, command.QueryBuffer + GetNewLine(session), cancellationToken).ConfigureAwait(false);
                return PsqlCommandResult.Handled;

            case "i":
            case "include":
            case "ir":
            case "include_relative":
            {
                var name = command.ReadRequiredArgument(stripSemicolon: true);
                using var script = await OpenIncludeAsync(session, name, command.Name is "ir" or "include_relative", cancellationToken).ConfigureAwait(false);
                await session.ExecuteScriptAsync(script, name, cancellationToken).ConfigureAwait(false);
                return PsqlCommandResult.Handled;
            }

            case "!":
                await ExecuteShellAsync(session, command.ReadArgument(PsqlArgumentType.WholeLine), cancellationToken).ConfigureAwait(false);
                return PsqlCommandResult.Handled;

            // Only affect the format of the output
            case "a":
            case "C":
            case "f":
            case "H":
            case "html":
            case "pset":
            case "t":
            case "T":
            case "timing":
            case "x":
                return PsqlCommandResult.Handled;
        }

        // The case of \copy is ignored
        if (command.Name.Equals("copy", StringComparison.OrdinalIgnoreCase))
        {
            var arguments = command.ReadArgument(PsqlArgumentType.WholeLine);
            await ExecuteCopyAsync(session, PsqlCopyCommand.Parse(arguments, session.StandardStrings), cancellationToken).ConfigureAwait(false);
            return PsqlCommandResult.Handled;
        }

        return await ExecuteOtherAsync(session, command, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Executes a command that isn't implemented. By default, throws a <see cref="PsqlNotSupportedException"/>
    /// </summary>
    /// <returns>Return <see cref="PsqlCommandResult.Unknown"/> if the command isn't valid</returns>
    protected virtual Task<PsqlCommandResult> ExecuteOtherAsync(
        PsqlSession session,
        PsqlBackslashCommand command,
        CancellationToken cancellationToken) =>
        throw new PsqlNotSupportedException($"The psql command \\{command.Name} is not supported");

    /// <summary>
    /// Gets the text that <c>\echo</c> writes (<c>exec_command_echo</c>)
    /// </summary>
    private static string ReadEcho(PsqlSession session, PsqlBackslashCommand command)
    {
        var values = new List<string>();
        var newline = true;
        while (command.ReadArgument() is { } value)
        {
            if (values.Count == 0 && newline && !command.IsLastArgumentQuoted && value == "-n")
                newline = false;
            else
                values.Add(value);
        }
        return string.Join(' ', values) + (newline ? GetNewLine(session) : "");
    }

    private static string GetNewLine(PsqlSession session) => session.Options.Output?.NewLine ?? Environment.NewLine;

    /// <summary>
    /// Writes the output of a command. By default, writes to <see cref="PsqlRestoreOptions.Output"/>
    /// </summary>
    protected virtual async Task WriteAsync(PsqlSession session, string text, CancellationToken cancellationToken)
    {
        if (session.Options.Output is { } output)
            await output.WriteAsync(text.AsMemory(), cancellationToken).ConfigureAwait(false);
    }

    #region Connect

    /// <summary>
    /// <c>\c</c> or <c>\connect</c> -- connect to database using the specified parameters (<c>exec_command_connect</c>)
    /// </summary>
    private async Task ExecuteConnectAsync(PsqlSession session, PsqlBackslashCommand command, CancellationToken ct)
    {
        var database = ReadConnectArgument(command);
        // pg_dump specifies this if the name of the database could be confused with a connection string
        const string reusePrevious = "-reuse-previous=";
        if (database?.StartsWith(reusePrevious, StringComparison.Ordinal) == true)
        {
            if (!PsqlVariables.ParseBoolean(database[reusePrevious.Length..], "-reuse-previous"))
                throw new PsqlNotSupportedException("\\connect with -reuse-previous=off is not supported");
            database = ReadConnectArgument(command);
        }
        var user = ReadConnectArgument(command);
        var host = ReadConnectArgument(command);
        var port = ReadConnectArgument(command);

        if (database != null)
            database = GetDatabaseName(database);

        // The password is only known for the current user and server
        var connection = session.Connection;
        if ((user != null && user != connection.UserName)
            || (host != null && host != connection.Host)
            || (port != null && port != connection.Port.ToString(CultureInfo.InvariantCulture)))
            throw new PsqlNotSupportedException("\\connect to another server, or as another user, is not supported");

        await ConnectAsync(session, database ?? connection.Database, ct).ConfigureAwait(false);
        // The encoding is a setting of the previous session
        session.SetEncoding(session.Options.Encoding.ToPgName());
        session.TransactionEncoding = null;
        session.UpdateConnectionVariables();
    }

    /// <summary>
    /// Read and interpret an argument to the <c>\connect</c> slash command (<c>read_connect_arg</c>)
    /// </summary>
    private static string? ReadConnectArgument(PsqlBackslashCommand command)
    {
        var result = command.ReadArgument(PsqlArgumentType.SqlIdentifierKeepCase, true);
        return result is null || (!command.IsLastArgumentQuoted && result is "" or "-") ? null : result;
    }

    /// <summary>
    /// Gets the database name from a name, or from a connection string that only specifies the name
    /// </summary>
    private static string GetDatabaseName(string database)
    {
        if (!database.Contains('=') && !database.StartsWith("postgres://", StringComparison.Ordinal) && !database.StartsWith("postgresql://", StringComparison.Ordinal))
            return database;

        // pg_dump writes dbname='...'
        const string prefix = "dbname=";
        if (!database.StartsWith(prefix, StringComparison.Ordinal))
            throw new PsqlNotSupportedException("\\connect with a connection string is not supported");
        var value = database[prefix.Length..];
        if (value is not ['\'', .., '\''])
            return !value.Contains(' ')
                ? value
                : throw new PsqlNotSupportedException("\\connect with a connection string is not supported");

        var result = new System.Text.StringBuilder();
        for (var i = 1; i < value.Length - 1; i++)
        {
            if (value[i] == '\'')
                throw new PsqlNotSupportedException("\\connect with a connection string is not supported");
            if (value[i] == '\\' && i + 1 < value.Length - 1)
                i++;
            result.Append(value[i]);
        }
        return result.ToString();
    }

    /// <summary>
    /// Connects to another database (<c>\connect</c>). By default, changes the database of the connection
    /// </summary>
    /// <param name="session">State of the script</param>
    /// <param name="database">Database name</param>
    /// <param name="cancellationToken"></param>
    protected virtual async Task ConnectAsync(PsqlSession session, string database, CancellationToken cancellationToken)
    {
        var connection = session.Connection;
#pragma warning disable CS0618 // Obsolete, but a connection has no alternative
        // Npgsql replaces the data source of the connection, so its password provider would no longer be used
        if (connection.ProvidePasswordCallback == null && await GetPasswordAsync().ConfigureAwait(false) is { } password)
            connection.ProvidePasswordCallback = (_, _, _, _) => password;
#pragma warning restore CS0618

        // Reconnects even if the database is the same, which resets the settings
        await connection.ChangeDatabaseAsync(database, cancellationToken).ConfigureAwait(false);
        return;

        async Task<string?> GetPasswordAsync()
        {
            try
            {
                return (await NpgsqlPasswordResolver.GetCredentialsAsync(connection, cancellationToken).ConfigureAwait(false)).Password;
            }
            catch (NotSupportedException)
            {
                // This version of Npgsql is different. The password is only required if there is a provider, and then connecting fails
                return null;
            }
        }
    }

    #endregion

    #region Copy

    /// <summary>
    /// Execute a <c>\copy</c> command (<c>do_copy</c>)
    /// </summary>
    private async Task ExecuteCopyAsync(PsqlSession session, PsqlCopyCommand copy, CancellationToken ct)
    {
        if (copy.IsFrom)
        {
            if (copy is { File: null, IsStandardInputOutput: false })
            {
                await session.CopyInlineDataAsync(copy.Statement, ct).ConfigureAwait(false);
                return;
            }
            using var source = await OpenCopySourceAsync(session, copy, ct).ConfigureAwait(false);
            await CopyInAsync(session, copy.Statement, source, ct).ConfigureAwait(false);
            return;
        }

        if (copy.File == null)
        {
            await CopyOutAsync(session, copy.Statement, ct).ConfigureAwait(false);
            return;
        }
        using var destination = await OpenCopyDestinationAsync(session, copy, ct).ConfigureAwait(false);
        using var reader = await NpgsqlCopy.BeginTextExportAsync(session.Connection, copy.Statement, GetTimeout(session), ct).ConfigureAwait(false);
        await reader.BaseStream.CopyToAsync(destination, ct).ConfigureAwait(false);
        await destination.FlushAsync(ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Opens the file or program to read for <c>\copy FROM</c>. By default, throws a <see cref="PsqlNotSupportedException"/>
    /// </summary>
    /// <returns>The data, as UTF-8 unless the command specifies another encoding</returns>
    protected virtual Task<Stream> OpenCopySourceAsync(PsqlSession session, PsqlCopyCommand copy, CancellationToken cancellationToken) =>
        throw new PsqlNotSupportedException("The psql command \\copy from a file or program is not supported");

    /// <summary>
    /// Opens the file or program to write to for <c>\copy TO</c>. By default, throws a <see cref="PsqlNotSupportedException"/>
    /// </summary>
    protected virtual Task<Stream> OpenCopyDestinationAsync(PsqlSession session, PsqlCopyCommand copy, CancellationToken cancellationToken) =>
        throw new PsqlNotSupportedException("The psql command \\copy to a file or program is not supported");

    #endregion

    /// <summary>
    /// Opens the script for <c>\i</c> or <c>\ir</c>. By default, throws a <see cref="PsqlNotSupportedException"/>
    /// </summary>
    /// <param name="session">State of the script</param>
    /// <param name="fileName">File name</param>
    /// <param name="isRelative">Whether the file name is relative to the current script (<c>\ir</c>), rather than to the working directory</param>
    /// <param name="cancellationToken"></param>
    protected virtual Task<Stream> OpenIncludeAsync(
        PsqlSession session,
        string fileName,
        bool isRelative,
        CancellationToken cancellationToken) =>
        throw new PsqlNotSupportedException($"The psql command to include another script ({fileName}) is not supported");

    /// <summary>
    /// Executes a shell command (<c>\!</c>). By default, throws a <see cref="PsqlNotSupportedException"/>
    /// </summary>
    /// <param name="session">State of the script</param>
    /// <param name="shellCommand">Command, or <c>null</c> to start the shell</param>
    /// <param name="cancellationToken"></param>
    protected virtual Task ExecuteShellAsync(PsqlSession session, string? shellCommand, CancellationToken cancellationToken) =>
        throw new PsqlNotSupportedException("The psql command \\! is not supported");

    /// <inheritdoc />
    public virtual string EvaluateBacktick(PsqlSession session, string shellCommand) =>
        throw new PsqlNotSupportedException("Shell commands in backticks are not supported");
}
