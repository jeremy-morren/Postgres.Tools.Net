// Port of src/bin/psql/mainloop.c, and the parts of src/bin/psql/command.c and src/bin/psql/common.c
// that affect how a script is read, of PostgreSQL 19
//
// Portions Copyright (c) 1996-2026, PostgreSQL Global Development Group
// Portions Copyright (c) 1994, Regents of the University of California
//
// See THIRD-PARTY-NOTICES.txt

// ReSharper disable CommentTypo

using System.Globalization;
using System.Runtime.ExceptionServices;
using System.Text;
using System.Text.RegularExpressions;
using Postgres.Tools.Net.Psql.Scanner;

namespace Postgres.Tools.Net.Psql;

/// <summary>
/// Reads a script, and executes its commands
/// </summary>
internal sealed class PsqlInterpreter
{
    private readonly PsqlSession _session;
    private readonly string _source;
    private readonly PsqlScriptReader _reader;

    /// <summary><c>\if</c> status stack</summary>
    private readonly ConditionalStack _condStack = new();

    /// <summary>lexer working state</summary>
    private readonly PsqlScanner _scanState;

    /// <summary>buffer for query being accumulated</summary>
    private ByteBuffer _queryBuf = new();

    /// <summary>if there isn't anything in the new buffer yet, use this one for <c>\g</c>, etc.</summary>
    private ByteBuffer _previousBuf = new();

    /// <summary>prefix for <c>\gset</c>, or <c>null</c> if not used</summary>
    private string? _gsetPrefix;

    /// <summary>one-shot request to execute query results</summary>
    private bool _gexec;

    public PsqlInterpreter(PsqlSession session, Stream script, string source)
    {
        _session = session;
        _source = source;
        _reader = new PsqlScriptReader(script);
        _scanState = new PsqlScanner(
            new PsqlScanCallbacks
            {
                GetVariable = GetVariable,
                EvaluateBacktick = command => session.Options.Handler.EvaluateBacktick(session, command),
                Warn = message => session.Options.Output?.WriteLine(message)
            },
            _condStack);
    }

    private IPsqlCommandHandler Handler => _session.Options.Handler;

    /// <summary>
    /// Main processing loop for reading lines of input and sending them to the backend (<c>MainLoop</c>)
    /// </summary>
    public async Task RunAsync(CancellationToken ct)
    {
        var line = new ByteBuffer();
        var terminated = false;

        /* main loop to get queries and execute them */
        while (!terminated && await _reader.ReadLineAsync(line, _session.Encoding, ct).ConfigureAwait(false))
        {
            var text = line.Memory;

            if (_reader.LineNumber == 1)
            {
                /* ignore UTF-8 Unicode byte-order mark */
                if (_session.Encoding == null && text.Span.StartsWith(Encoding.UTF8.Preamble))
                    text = text[3..];

                /* Detect attempts to run custom-format dumps as SQL scripts */
                if (text.Span.StartsWith(PgBackupFile.CustomFormatMagic))
                    throw new InvalidDataException(
                        $"The input is a PostgreSQL custom-format dump. Use {nameof(PgRestore)} to restore this dump to a database.");
            }

            /* no further processing of empty lines, unless within a literal */
            if (text.IsEmpty && !_scanState.InQuote)
                continue;

            /* insert newlines into query buffer between source lines */
            int addedNlPos;
            if (_queryBuf.Length > 0)
            {
                _queryBuf.Append('\n');
                addedNlPos = _queryBuf.Length;
            }
            else
                addedNlPos = -1; /* flag we didn't add one */

            /*
             * Parse line, looking for command separators.
             */
            _scanState.Setup(text, _session.StandardStrings);

            while (true)
            {
                var scanResult = _scanState.Scan(_queryBuf);

                /*
                 * Send command if semicolon found, or if end of line and we're in
                 * single-line mode.
                 */
                if (scanResult == PsqlScanResult.Semicolon ||
                    (scanResult == PsqlScanResult.EndOfLine && _session.Variables.SingleLine))
                {
                    /* execute query unless we're in an inactive \if branch */
                    if (_condStack.IsActive)
                    {
                        await SendQueryBufferAsync(ct).ConfigureAwait(false);
                        addedNlPos = -1;
                    }
                    /* else note that query_buf doesn't change state */
                }
                else if (scanResult == PsqlScanResult.Backslash)
                {
                    /* handle backslash command */

                    /*
                     * If we added a newline to query_buf, and nothing else has
                     * been inserted in query_buf by the lexer, then strip off the
                     * newline again.  This avoids any change to query_buf when a
                     * line contains only a backslash command.
                     */
                    if (_queryBuf.Length == addedNlPos)
                        _queryBuf.Length--;
                    addedNlPos = -1;

                    /* execute backslash command */
                    var status = await HandleSlashCommandAsync(ct).ConfigureAwait(false);
                    if (status == PsqlCommandResult.SendQuery)
                        await SendQueryBufferAsync(ct).ConfigureAwait(false);
                    else if (status == PsqlCommandResult.Quit)
                    {
                        terminated = true;
                        break;
                    }
                }

                /* fall out of loop if lexer reached EOL */
                if (scanResult is PsqlScanResult.Incomplete or PsqlScanResult.EndOfLine)
                    break;
            }

            _scanState.Finish();
        }

        if (terminated)
            return;

        /*
         * If we have a non-semicolon-terminated query at the end of file, we
         * process it.
         */
        if (_queryBuf.Length > 0 && _condStack.IsActive)
            await SendQueryBufferAsync(ct).ConfigureAwait(false);

        /*
         * Check for unbalanced \if-\endifs unless user explicitly quit, or the
         * script is erroring out
         */
        if (!_condStack.IsEmpty)
            HandleError("\\if", new PsqlCommandException("reached EOF without finding closing \\endif(s)"));
    }

    /// <summary>
    /// Records an error, or throws it if the script should stop
    /// </summary>
    private void HandleError(string statement, Exception exception)
    {
        // Already handled by an included script
        if (exception is PsqlScriptException)
            ExceptionDispatchInfo.Capture(exception).Throw();

        var error = new PsqlScriptError(_source, _reader.LineNumber, statement, exception);
        if (_session.Variables.OnErrorStop || !IsScriptError(exception))
            throw new PsqlScriptException(error);
        _session.Errors.Add(error);
    }

    /// <summary>
    /// Whether an exception is an error that <c>psql</c> would continue after, if <c>ON_ERROR_STOP</c> isn't set
    /// </summary>
    private bool IsScriptError(Exception exception) =>
        exception is PsqlCommandException
        || (exception is PostgresException && _session.Connection.FullState.HasFlag(System.Data.ConnectionState.Open));

    #region Queries

    /// <summary>
    /// Sends the query buffer, and then clears it
    /// </summary>
    private async Task SendQueryBufferAsync(CancellationToken ct)
    {
        try
        {
            await SendQueryAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            _gexec = false;
            _gsetPrefix = null;
        }

        /* transfer query to previous_buf by pointer-swapping */
        (_previousBuf, _queryBuf) = (_queryBuf, _previousBuf);
        _queryBuf.Clear();

        /* reset parsing state, too */
        _scanState.Reset();
    }

    /// <summary>
    /// Sends the query buffer (<c>SendQuery</c>)
    /// </summary>
    private async Task SendQueryAsync(CancellationToken ct)
    {
        var copyCount = _scanState.CountCopyFromStdin();
        string query;
        try
        {
            query = _queryBuf.ToString();
        }
        catch (DecoderFallbackException e)
        {
            throw new PsqlScriptException(new PsqlScriptError(_source, _reader.LineNumber, "", new InvalidDataException(
                $"The script contains text that is not valid {_session.EncodingName}. " +
                $"Specify its encoding with {nameof(PsqlRestoreOptions)}.{nameof(PsqlRestoreOptions.Encoding)}", e)));
        }
        // It would end the message early
        if (query.Contains('\0'))
            throw new PsqlScriptException(new PsqlScriptError(_source, _reader.LineNumber, query,
                new InvalidDataException("The script contains a null character")));

        var remainingCopyCount = copyCount;
        _session.Variables[PsqlVariables.RowCountName] = "0"; // Unless the handler sets it
        try
        {
            if (copyCount > 0)
            {
                if (copyCount > 1 || _scanState.CommandSeparators.Count > 0)
                    throw new PsqlNotSupportedException("COPY FROM STDIN is not supported in a query with multiple commands (\\;)");
                remainingCopyCount--;
                await CopyInAsync(query, ct).ConfigureAwait(false);
            }
            else if (_gexec)
                await ExecuteResultsAsync(query, ct).ConfigureAwait(false);
            else if (_gsetPrefix != null)
                await StoreResultsAsync(query, _gsetPrefix, ct).ConfigureAwait(false);
            else
                await ExecuteAsync(SplitCommands(), ct).ConfigureAwait(false);

            _session.StatementCount++;
            SetResultVariables(null);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // Read the data, to stay in sync with the script
            for (; remainingCopyCount > 0; remainingCopyCount--)
                await SkipAsync(_reader.ReadCopyData(), ct).ConfigureAwait(false);
            SetResultVariables(e as PostgresException);
            HandleError(query, e);
        }
    }

    /// <summary>
    /// Splits the query buffer at <c>\;</c>
    /// </summary>
    private List<string> SplitCommands()
    {
        var result = new List<string>();
        var start = 0;
        // Separators could be in the text of a branch that was discarded
        foreach (var end in _scanState.CommandSeparators.Where(p => p <= _queryBuf.Length).Append(_queryBuf.Length))
        {
            var command = ByteBuffer.Utf8.GetString(_queryBuf.Span[start..end]);
            if (!command.All(PsqlCopyCommand.IsSpace))
                result.Add(command);
            start = end;
        }
        return result;
    }

    private async Task ExecuteAsync(IReadOnlyList<string> statements, CancellationToken ct)
    {
        foreach (var statement in statements)
            TrackTransactionEncoding(statement);

        // The encoding of the connection is always UTF-8. If the encoding of the script is different, and the statement could set it,
        // then set it before the statement, so that we can detect whether it changed. All of the statement is ASCII, so this is safe
        var setsEncoding = _session.Encoding != null && statements.Any(CouldSetEncoding);
        if (setsEncoding && !statements.All(s => Ascii.IsValid(s)))
            throw new PsqlNotSupportedException("Setting client_encoding is not supported in a query with multiple commands (\\;) that aren't ASCII");
        if (setsEncoding)
            await SetClientEncodingAsync(_session.EncodingName, ct).ConfigureAwait(false);
        try
        {
            await Handler.ExecuteQueryAsync(_session, statements, ct).ConfigureAwait(false);
        }
        finally
        {
            if (_session.Connection.FullState.HasFlag(System.Data.ConnectionState.Open))
                await SyncEncodingAsync(setsEncoding, ct).ConfigureAwait(false);
        }
    }

    private static bool CouldSetEncoding(string statement) =>
        Ascii.IsValid(statement)
        && (statement.Contains("client_encoding", StringComparison.OrdinalIgnoreCase)
            || statement.Contains("names", StringComparison.OrdinalIgnoreCase)
            || statement.Contains("reset", StringComparison.OrdinalIgnoreCase)
            || statement.Contains("discard", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Throws if the end of a transaction would change the encoding back
    /// </summary>
    /// <remarks>
    /// The server doesn't report this, since the encoding of the connection stays UTF-8.
    /// If the rest of the script was read with the wrong encoding, then text in it could be executed as commands
    /// </remarks>
    private void TrackTransactionEncoding(string statement)
    {
        var text = PsqlCopyCommand.RemoveLeadingComments(statement);
        var keyword = string.Concat(text.TakeWhile(char.IsAsciiLetter)).ToLowerInvariant();
        switch (keyword)
        {
            case "begin" or "start":
                _session.TransactionEncoding ??= _session.EncodingName;
                break;
            case "rollback" or "abort" or "commit" or "end":
                if (_session.TransactionEncoding == null)
                    break; // Has no effect
                // The commit of a transaction that failed is a rollback
                if (_session.TransactionEncoding != _session.EncodingName && (keyword is "rollback" or "abort" || _session.Errors.Count > 0))
                    throw new PsqlNotSupportedException("Rolling back a transaction that set client_encoding is not supported");
                if (!IsPartOfTransaction(text))
                    _session.TransactionEncoding = null;
                break;
            case "set" when CouldSetEncoding(text) && LocalRegex.IsMatch(text):
                throw new PsqlNotSupportedException("SET LOCAL client_encoding is not supported");
        }

        // ROLLBACK TO SAVEPOINT, and AND CHAIN starts another transaction
        static bool IsPartOfTransaction(string text) => TransactionContinuesRegex.IsMatch(text);
    }

    private static readonly Regex LocalRegex = new(@"^set\s+local\s+(client_encoding|names)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex TransactionContinuesRegex = new(@"\bto\b|\band\s+chain\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// Tracks effects of <c>SET client_encoding</c>
    /// </summary>
    /// <remarks>
    /// The server reports changes to the parameter, so this works for all statements that change it.
    /// Npgsql always sends UTF-8, so the parameter must be changed back
    /// </remarks>
    private async Task SyncEncodingAsync(bool force, CancellationToken ct)
    {
        var name = _session.GetServerParameter("client_encoding");
        if (name == null || (name == PsqlEncodings.Utf8Name && !force))
            return;
        if (name != PsqlEncodings.Utf8Name)
            await SetClientEncodingAsync(PsqlEncodings.Utf8Name, ct).ConfigureAwait(false);
        _session.SetEncoding(name);
    }

    private async Task SetClientEncodingAsync(string name, CancellationToken ct)
    {
        using var command = _session.Connection.CreateCommand();
        command.CommandText = $"SET client_encoding TO '{name}'";
        await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Copies the data at the current position of the script
    /// </summary>
    public async Task CopyInAsync(string statement, CancellationToken ct)
    {
        using var data = _reader.ReadCopyData();
        try
        {
            await CopyInAsync(statement, data, ct).ConfigureAwait(false);
        }
        finally
        {
            // Read the rest of the data, to stay in sync with the script
            if (!ct.IsCancellationRequested)
                await SkipAsync(data, ct).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Copies data to the server, as UTF-8
    /// </summary>
    private async Task CopyInAsync(string statement, Stream data, CancellationToken ct)
    {
        if (_session.Encoding is not { } encoding || PsqlCopyCommand.HasEncoding(statement))
        {
            await Handler.CopyInAsync(_session, statement, data, ct).ConfigureAwait(false);
            return;
        }
        using var utf8 = new Utf8TranscodingStream(data, encoding);
        await Handler.CopyInAsync(_session, statement, utf8, ct).ConfigureAwait(false);
    }

    private static Task SkipAsync(Stream data, CancellationToken ct) => data.CopyToAsync(Stream.Null, ct);

    /// <summary>
    /// Executes a query, and stores the result in variables (<c>StoreQueryTuple</c>)
    /// </summary>
    private async Task StoreResultsAsync(string query, string prefix, CancellationToken ct)
    {
        var (names, rows) = await ReadResultsAsync(query, ct).ConfigureAwait(false);
        if (rows.Count != 1)
            throw new PsqlCommandException(rows.Count == 0 ? "no rows returned for \\gset" : "more than one row returned for \\gset");
        for (var i = 0; i < names.Count; i++)
            /* for NULL value, unset rather than set the variable */
            _session.Variables[prefix + names[i]] = rows[0][i];
    }

    /// <summary>
    /// Executes a query, and then executes each value of the result (<c>ExecQueryTuples</c>)
    /// </summary>
    private async Task ExecuteResultsAsync(string query, CancellationToken ct)
    {
        var (_, rows) = await ReadResultsAsync(query, ct).ConfigureAwait(false);
        foreach (var statement in rows.SelectMany(r => r).OfType<string>())
        {
            try
            {
                await ExecuteAsync([statement], ct).ConfigureAwait(false);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                HandleError(statement, e);
            }
        }
    }

    private async Task<(List<string> Names, List<string?[]> Rows)> ReadResultsAsync(string query, CancellationToken ct)
    {
        // psql uses the result of the last command. Npgsql can't get the results of a batch as text,
        // and if the commands were executed separately, then the others wouldn't be rolled back if the last one fails
        if (SplitCommands().Count > 1)
            throw new PsqlNotSupportedException("\\gset and \\gexec are not supported in a query with multiple commands (\\;)");

        using var command = NpgsqlRawText.CreateCommand(_session.Connection, query);
        command.CommandTimeout = PsqlCommandHandler.GetTimeout(_session);
        command.AllResultTypesAreUnknown = true; // Get values as text
        var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);
        await using var readerScope = reader.ConfigureAwait(false);
        var names = Enumerable.Range(0, reader.FieldCount).Select(reader.GetName).ToList();
        var rows = new List<string?[]>();
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
            rows.Add(Enumerable.Range(0, reader.FieldCount).Select(i => reader.IsDBNull(i) ? null : reader.GetString(i)).ToArray());
        _session.Variables[PsqlVariables.RowCountName] = rows.Count.ToString(CultureInfo.InvariantCulture);
        return (names, rows);
    }

    /// <summary>
    /// Set special variables for the result of a query (<c>SetResultVariables</c>). The number of rows is set when it is executed
    /// </summary>
    private void SetResultVariables(PostgresException? error)
    {
        _session.Variables["ERROR"] = error != null ? "true" : "false";
        _session.Variables["SQLSTATE"] = error?.SqlState ?? "00000";
        if (error == null) return;
        _session.Variables[PsqlVariables.RowCountName] = "0";
        _session.Variables["LAST_ERROR_SQLSTATE"] = error.SqlState;
        _session.Variables["LAST_ERROR_MESSAGE"] = error.MessageText;
    }

    #endregion

    #region Backslash commands

    /// <summary>
    /// Handles a backslash command (<c>HandleSlashCmds</c>)
    /// </summary>
    private async Task<PsqlCommandResult> HandleSlashCommandAsync(CancellationToken ct)
    {
        /* Parse off the command name */
        var cmd = _scanState.ScanSlashCommand();

        PsqlCommandResult status;
        try
        {
            /*
             * And try to execute it.
             *
             * If we are in "restricted" mode, the only allowable backslash command is
             * \unrestrict (to exit restricted mode).
             */
            if (_session.RestrictKey != null && cmd != "unrestrict")
                throw new PsqlCommandException("backslash commands are restricted; only \\unrestrict is allowed");

            status = await ExecuteCommandAsync(cmd, ct).ConfigureAwait(false);
            if (status == PsqlCommandResult.Unknown)
                throw new PsqlCommandException($"invalid command \\{cmd}");
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            /* silently throw away rest of line after an erroneous command */
            while (_scanState.ScanSlashOption(PsqlArgumentType.WholeLine, out _, false) != null) {}
            _scanState.ScanSlashCommandEnd();
            HandleError($"\\{cmd}", e);
            return PsqlCommandResult.Handled;
        }

        /*
         * Eat any remaining arguments after a valid command.  We want to
         * suppress evaluation of backticks in this situation, so transiently
         * push an inactive conditional-stack entry.
         */
        _condStack.Push(IfState.Ignored);
        IgnoreOptions();
        _condStack.Pop();

        /* if there is a trailing \\, swallow it */
        _scanState.ScanSlashCommandEnd();

        return status;
    }

    /// <summary>
    /// Read and discard "normal" slash command options (<c>ignore_slash_options</c>)
    /// </summary>
    private void IgnoreOptions(PsqlArgumentType type = PsqlArgumentType.Normal)
    {
        try
        {
            while (_scanState.ScanSlashOption(type, out _, false) != null) {}
        }
        catch (FormatException)
        {
            // Unterminated quote. All of the line was read
        }
    }

    /// <summary>
    /// Subroutine to actually try to execute a backslash command (<c>exec_command</c>)
    /// </summary>
    private async Task<PsqlCommandResult> ExecuteCommandAsync(string cmd, CancellationToken ct)
    {
        var command = new PsqlBackslashCommand(_scanState, cmd, _reader.LineNumber,
            (_queryBuf.Length > 0 ? _queryBuf : _previousBuf).ToString());

        switch (cmd)
        {
            case "if":
                ExecuteIf(command);
                return PsqlCommandResult.Handled;
            case "elif":
                ExecuteElif(command);
                return PsqlCommandResult.Handled;
            case "else":
                ExecuteElse();
                return PsqlCommandResult.Handled;
            case "endif":
                ExecuteEndif();
                return PsqlCommandResult.Handled;
        }

        if (!_condStack.IsActive)
        {
            // A backslash that isn't followed by a command
            if (cmd.Length == 0)
                return PsqlCommandResult.Unknown;
            IgnoreOptions(GetInactiveArgumentType(cmd));
            return PsqlCommandResult.Handled;
        }

        switch (cmd)
        {
            case "g":
            case "gx":
                // The format only affects the output, which is ignored
                var argument = command.ReadArgument(PsqlArgumentType.FilePipe);
                if (argument?.StartsWith('(') == true)
                {
                    while (argument != null && !argument.EndsWith(')'))
                        argument = command.ReadArgument();
                    argument = command.ReadArgument(PsqlArgumentType.FilePipe);
                }
                if (argument != null)
                    throw new PsqlNotSupportedException($"Writing the result to a file with \\{cmd} is not supported");
                return SendQuery();
            case "gexec":
                _gexec = true;
                return SendQuery();
            case "gset":
                _gsetPrefix = command.ReadArgument() ?? "";
                return SendQuery();
            case "q":
            case "quit":
                return PsqlCommandResult.Quit;
            case "r":
            case "reset":
                _queryBuf.Clear();
                _scanState.Reset();
                return PsqlCommandResult.Handled;
            case "restrict":
                _session.RestrictKey = command.ReadRequiredArgument(stripSemicolon: true);
                return PsqlCommandResult.Handled;
            case "unrestrict":
                ExecuteUnrestrict(command);
                return PsqlCommandResult.Handled;
            case "set":
            {
                /*
                 * Set variable to the concatenation of the arguments.
                 * Without a name, psql lists all variables
                 */
                if (command.ReadArgument() is { } name)
                    _session.Variables[name] = string.Concat(command.ReadArguments());
                return PsqlCommandResult.Handled;
            }
            case "unset":
                _session.Variables[command.ReadRequiredArgument()] = null;
                return PsqlCommandResult.Handled;
            default:
            {
                var status = await Handler.ExecuteCommandAsync(_session, command, ct).ConfigureAwait(false);
                return status == PsqlCommandResult.SendQuery ? SendQuery() : status;
            }
        }

        // All the commands that return SendQuery want to execute previous_buf if query_buf is empty (copy_previous_query)
        PsqlCommandResult SendQuery()
        {
            if (_queryBuf.Length == 0)
            {
                // The state of the scanner is used to detect COPY FROM STDIN, so scan it again
                _scanState.Rescan(_previousBuf, _queryBuf);
            }
            return PsqlCommandResult.SendQuery;
        }
    }

    /// <summary>
    /// Gets how much text to discard for a command in an inactive branch. After it, there can be another command on the same line
    /// </summary>
    /// <remarks>
    /// If this isn't the same as in <c>psql</c>, then an <c>\if</c> or <c>\endif</c> could be missed, and text that isn't active executed.
    /// <c>psql</c> returns an error for commands that it doesn't have, and discards the line. The handler could support them, so there is no error here
    /// </remarks>
    private static PsqlArgumentType GetInactiveArgumentType(string cmd)
    {
        switch (cmd)
        {
            case "ef" or "ev" or "h" or "help" or "sf" or "sf+" or "sv" or "sv+" or "!" or "unrestrict":
            case not null when cmd.Equals("copy", StringComparison.OrdinalIgnoreCase):
                return PsqlArgumentType.WholeLine;
            case "g" or "gx" or "o" or "out" or "w" or "write":
                return PsqlArgumentType.FilePipe;
            case "a" or "bind" or "bind_named" or "c" or "C" or "cd" or "close_prepared" or "connect" or "conninfo" or "copyright" or "crosstabview":
            case "e" or "echo" or "edit" or "encoding" or "endpipeline" or "errverbose" or "f" or "flush" or "flushrequest":
            case "gdesc" or "getenv" or "getresults" or "gexec" or "gset" or "H" or "html" or "i" or "include" or "include_relative" or "ir":
            case "l" or "list" or "lx" or "listx" or "l+" or "list+" or "lx+" or "listx+" or "l+x" or "list+x":
            case "p" or "parse" or "password" or "print" or "prompt" or "pset" or "q" or "qecho" or "quit" or "r" or "reset" or "restrict":
            case "s" or "sendpipeline" or "set" or "setenv" or "startpipeline" or "syncpipeline" or "t" or "T" or "timing" or "unset":
            case "warn" or "watch" or "x" or "z" or "zS" or "zx" or "zSx" or "zxS" or "?":
            case ['d', ..] or ['l', 'o', '_', ..]:
                return PsqlArgumentType.Normal;
            default:
                return PsqlArgumentType.WholeLine;
        }
    }

    /// <summary>
    /// <c>\unrestrict</c> -- exit "restricted" mode if provided key matches (<c>exec_command_unrestrict</c>)
    /// </summary>
    private void ExecuteUnrestrict(PsqlBackslashCommand command)
    {
        // Doesn't evaluate variables or backticks
        var key = command.ReadRequiredArgument(PsqlArgumentType.WholeLine, true);
        if (_session.RestrictKey == null)
            throw new PsqlCommandException("\\unrestrict: not currently in restricted mode");
        if (key != _session.RestrictKey)
            throw new PsqlCommandException("\\unrestrict: wrong key");
        _session.RestrictKey = null;
    }

    /// <summary>
    /// <c>\if expr</c> -- beginning of an <c>\if..\endif</c> block (<c>exec_command_if</c>)
    /// </summary>
    private void ExecuteIf(PsqlBackslashCommand command)
    {
        if (_condStack.IsActive)
        {
            /*
             * First, push a new active stack entry; this ensures that the lexer
             * will perform variable substitution and backtick evaluation while
             * scanning the expression.  (That should happen anyway, since we know
             * we're in an active outer branch, but let's be sure.)
             */
            _condStack.Push(IfState.True);

            /* Remember current query state in case we need to restore later */
            SaveQueryTextState();

            /*
             * Evaluate the expression; if it's false, change to inactive state.
             */
            EvaluateCondition(command);
        }
        else
        {
            /*
             * We're within an inactive outer branch, so this entire \if block
             * will be ignored.  We don't want to evaluate the expression, so push
             * the "ignored" stack state before scanning it.
             */
            _condStack.Push(IfState.Ignored);

            /* Remember current query state in case we need to restore later */
            SaveQueryTextState();

            IgnoreOptions();
        }
    }

    /// <summary>
    /// <c>\elif expr</c> -- alternative branch in an <c>\if..\endif</c> block (<c>exec_command_elif</c>)
    /// </summary>
    private void ExecuteElif(PsqlBackslashCommand command)
    {
        switch (_condStack.Peek())
        {
            case IfState.True:
                /*
                 * Just finished active branch of this \if block.  Update saved
                 * state so we will keep whatever data was put in query_buf by the
                 * active branch.
                 */
                SaveQueryTextState();

                /*
                 * Discard \elif expression and ignore the rest until \endif.
                 * Switch state before reading expression to ensure proper lexer
                 * behavior.
                 */
                _condStack.Poke(IfState.Ignored);
                IgnoreOptions();
                break;
            case IfState.False:
                /*
                 * Discard any query text added by the just-skipped branch.
                 */
                DiscardQueryText();

                /*
                 * Have not yet found a true expression in this \if block, so this
                 * might be the first.  We have to change state before examining
                 * the expression, or the lexer won't do the right thing.
                 */
                _condStack.Poke(IfState.True);
                EvaluateCondition(command);
                break;
            case IfState.Ignored:
                /*
                 * Discard any query text added by the just-skipped branch.
                 */
                DiscardQueryText();

                /*
                 * Skip expression and move on.  Either the \if block already had
                 * an active section, or whole block is being skipped.
                 */
                IgnoreOptions();
                break;
            case IfState.ElseTrue:
            case IfState.ElseFalse:
                throw new PsqlCommandException("\\elif: cannot occur after \\else");
            default:
                /* no \if to elif from */
                throw new PsqlCommandException("\\elif: no matching \\if");
        }
    }

    /// <summary>
    /// <c>\else</c> -- final alternative in an <c>\if..\endif</c> block (<c>exec_command_else</c>)
    /// </summary>
    private void ExecuteElse()
    {
        switch (_condStack.Peek())
        {
            case IfState.True:
                /*
                 * Just finished active branch of this \if block.  Update saved
                 * state so we will keep whatever data was put in query_buf by the
                 * active branch.
                 */
                SaveQueryTextState();

                /* Now skip the \else branch */
                _condStack.Poke(IfState.ElseFalse);
                break;
            case IfState.False:
                /*
                 * Discard any query text added by the just-skipped branch.
                 */
                DiscardQueryText();

                /*
                 * We've not found any true \if or \elif expression, so execute
                 * the \else branch.
                 */
                _condStack.Poke(IfState.ElseTrue);
                break;
            case IfState.Ignored:
                /*
                 * Discard any query text added by the just-skipped branch.
                 */
                DiscardQueryText();

                /*
                 * Either we previously processed the active branch of this \if,
                 * or the whole \if block is being skipped.  Either way, skip the
                 * \else branch.
                 */
                _condStack.Poke(IfState.ElseFalse);
                break;
            case IfState.ElseTrue:
            case IfState.ElseFalse:
                throw new PsqlCommandException("\\else: cannot occur after \\else");
            default:
                /* no \if to else from */
                throw new PsqlCommandException("\\else: no matching \\if");
        }
    }

    /// <summary>
    /// <c>\endif</c> -- ends an <c>\if...\endif</c> block (<c>exec_command_endif</c>)
    /// </summary>
    private void ExecuteEndif()
    {
        switch (_condStack.Peek())
        {
            case IfState.True:
            case IfState.ElseTrue:
                /* Close the \if block, keeping the query text */
                _condStack.Pop();
                break;
            case IfState.False:
            case IfState.Ignored:
            case IfState.ElseFalse:
                /*
                 * Discard any query text added by the just-skipped branch.
                 */
                DiscardQueryText();

                /* Close the \if block */
                _condStack.Pop();
                break;
            default:
                /* no \if to end */
                throw new PsqlCommandException("\\endif: no matching \\if");
        }
    }

    /// <summary>
    /// Read a boolean expression, and change to inactive state if it's <c>false</c> (<c>is_true_boolean_expression</c>)
    /// </summary>
    /// <remarks>
    /// Note: conditional state must be active before calling, so that variables are substituted
    /// </remarks>
    private void EvaluateCondition(PsqlBackslashCommand command)
    {
        var value = false;
        try
        {
            value = PsqlVariables.ParseBoolean(string.Join(' ', command.ReadArguments()), $"\\{command.Name} expression");
        }
        finally
        {
            // An invalid expression is false
            if (!value)
                _condStack.Poke(IfState.False);
        }
    }

    /// <summary>
    /// Save current state of the query text (<c>save_query_text_state</c>)
    /// </summary>
    private void SaveQueryTextState() => _condStack.SaveQueryState(_queryBuf.Length, _scanState.GetLexState());

    /// <summary>
    /// Discard any query text absorbed during an inactive conditional branch (<c>discard_query_text</c>)
    /// </summary>
    private void DiscardQueryText()
    {
        var (length, lexState) = _condStack.GetQueryState();
        _queryBuf.Length = length;
        _scanState.SetLexState(lexState);
        _scanState.CommandSeparators.RemoveAll(p => p > length);
    }

    #endregion

    /// <summary>
    /// Gets the value of a variable, quoted as requested (<c>psql_get_variable</c>)
    /// </summary>
    private string? GetVariable(string name, PsqlScanQuoteType quote)
    {
        /* In an inactive \if branch, suppress all variable substitutions */
        if (!_condStack.IsActive || !_session.Variables.TryGetValue(name, out var value))
            return null;

        switch (quote)
        {
            case PsqlScanQuoteType.Plain:
                return value;
            case PsqlScanQuoteType.SqlLiteral:
            {
                // Same as PQescapeLiteral
                var literal = $"'{value.Replace("'", "''")}'";
                return literal.Contains('\\') ? $" E{literal.Replace("\\", "\\\\")}" : literal;
            }
            case PsqlScanQuoteType.SqlIdentifier:
                return $"\"{value.Replace("\"", "\"\"")}\"";
            case PsqlScanQuoteType.ShellArgument:
                // How to quote depends on the shell that the handler uses
                throw new PsqlNotSupportedException("Variables that are quoted for the shell are not supported");
            default:
                throw new ArgumentOutOfRangeException(nameof(quote));
        }
    }
}
