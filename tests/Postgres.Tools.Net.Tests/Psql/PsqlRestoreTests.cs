using System.Text;
using Postgres.Tools.Net.Psql;

namespace Postgres.Tools.Net.Tests.Psql;

/// <summary>
/// An empty database on the latest server
/// </summary>
public sealed class DatabaseFixture : IAsyncLifetime
{
    public TestDatabase Database { get; private set; } = null!;

    public async Task InitializeAsync() => Database = await TestServer.Latest.CreateDatabaseAsync();

    public async Task DisposeAsync() => await Database.DisposeAsync();
}

public class PsqlRestoreTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>
{
    private readonly TestDatabase _database = fixture.Database;
    private readonly StringWriter _output = new() { NewLine = "\n" };

    private Task<PsqlRestoreResult> RestoreAsync(string script, Action<PsqlRestoreOptions>? configure = null)
    {
        var options = new PsqlRestoreOptions { Output = _output };
        configure?.Invoke(options);
        return PsqlRestore.RestoreAsync(_database.ConnString, new MemoryStream(Encoding.UTF8.GetBytes(script)), options);
    }

    private async Task<PsqlScriptException> ShouldFailAsync(string script, Action<PsqlRestoreOptions>? configure = null) =>
        (await FluentActions.Awaiting(() => RestoreAsync(script, configure)).Should().ThrowAsync<PsqlScriptException>()).Which;

    [Fact]
    public async Task Conditions()
    {
        await RestoreAsync(
            """
            \set enabled on
            \if :enabled
                \echo first
            \elif true
                \echo second
            \else
                SELECT this is not executed;
                \invalid
            \endif
            \if false
            \elif :{?missing}
            \else
            \echo last
            \endif
            """);
        _output.ToString().Should().Be("first\nlast\n");
    }

    /// <summary>
    /// Backslashes in string literals are escapes. Servers before version 19 support this, so their backups can have it
    /// </summary>
    [Fact]
    public async Task NonStandardStrings()
    {
        await using var database = await TestServer.Oldest.CreateDatabaseAsync();
        var script =
            """
            SET escape_string_warning = off;
            CREATE TABLE a (id integer, name text);
            INSERT INTO a VALUES (1, 'a\');
            SET standard_conforming_strings = off;
            INSERT INTO a VALUES (2, 'it\'s; \\'), (3, '\\');
            RESET standard_conforming_strings;
            INSERT INTO a VALUES (4, '\\');
            """;
        await PsqlRestore.RestoreAsync(database.ConnString, new MemoryStream(Encoding.UTF8.GetBytes(script)));
        (await TestServer.QueryAsync<string>(database.ConnString, "SELECT string_agg(name, '|' ORDER BY id) FROM a"))
            .Should().Be("""a\|it's; \|\|\\""");
    }

    [Fact]
    public async Task Variables()
    {
        await RestoreAsync(
            """
            SELECT 1 AS one, 'it''s' AS two, NULL AS three \gset p_
            \echo :p_one :'p_two' :{?p_three}
            SELECT :'p_two' AS x, 'a:b'::text AS y \gset
            \echo :x :"y"
            \echo :custom
            """, o => o.Variables["custom"] = "a value");
        _output.ToString().Should().Be("1 'it''s' FALSE\nit's \"a:b\"\na value\n");
    }

    /// <summary>
    /// The number of rows of the last statement
    /// </summary>
    [Fact]
    public async Task ResultVariables()
    {
        await RestoreAsync(
            """
            \echo :LASTOID :LAST_ERROR_SQLSTATE
            CREATE TABLE result_variables (id integer);
            \echo :ERROR :SQLSTATE :ROW_COUNT
            INSERT INTO result_variables VALUES (1), (2), (3);
            \echo :ROW_COUNT
            SELECT 1 \; SELECT generate_series(1, 5);
            \echo :ROW_COUNT
            SELECT 1/0;
            \echo :ERROR :SQLSTATE :ROW_COUNT
            SELECT 1;
            \echo :ERROR :LAST_ERROR_SQLSTATE :LAST_ERROR_MESSAGE
            """, o => o.OnErrorStop = false);
        _output.ToString().Should().Be("0 00000\nfalse 00000 0\n3\n5\ntrue 22012 0\nfalse 22012 division by zero\n");
    }

    [Fact]
    public async Task ExecuteResults()
    {
        await RestoreAsync("SELECT format('CREATE TABLE gexec_%s (id integer)', i), NULL, 'SELECT 1; ' FROM generate_series(1, 3) i \\gexec");
        (await _database.QueryAsync<long>("SELECT count(*) FROM pg_class WHERE relname LIKE 'gexec_%'")).Should().Be(3);
    }

    /// <summary>
    /// Npgsql must not parse this
    /// </summary>
    [Fact]
    public async Task StatementWithSemicolons()
    {
        await RestoreAsync(
            """
            CREATE FUNCTION atomic(a integer) RETURNS integer BEGIN ATOMIC SELECT 1; SELECT a + 1; END;
            CREATE PROCEDURE atomic_procedure() BEGIN ATOMIC SELECT 1; SELECT 2; END \; CALL atomic_procedure();
            CREATE TABLE rule_source (id integer);
            CREATE RULE r AS ON INSERT TO rule_source DO ALSO (SELECT 1; SELECT 'a;b');
            SELECT 'a;b' AS x /* ; */ \gset
            SELECT 'SELECT ''a;b''; ' \gexec
            \echo :x
            """);
        _output.ToString().Should().Be("a;b\n");
        (await _database.QueryAsync<int>("SELECT atomic(1)")).Should().Be(2);
    }

    /// <summary>
    /// How much of the line is ignored depends on the command
    /// </summary>
    [Theory]
    [InlineData("\\H \\endif")]
    [InlineData("\\dt x \\endif")]
    [InlineData("\\g x \\endif")]
    [InlineData("\\h \\if true\n\\endif")]
    [InlineData("\\COPY \\if true\n\\endif")]
    [InlineData("\\custom \\if true\n\\endif")]
    [InlineData("\\\\if true\n\\endif")] // Not a command
    public async Task CommandsInInactiveBranch(string script)
    {
        await RestoreAsync($"\\if false\n{script}\n\\echo active\n", o => o.OnErrorStop = false);
        _output.ToString().Should().Be("active\n");
    }

    /// <summary>
    /// If the encoding was different from that of psql, then text could be read as the end of a literal
    /// </summary>
    [Theory]
    [InlineData("SET client_encoding = 'SJIS';", "SJIS")]
    [InlineData("SET client_encoding = 'SJIS';\n\\connect -", "UTF8")]
    [InlineData("SET client_encoding = 'SJIS';\nRESET ALL;", "UTF8")]
    [InlineData("SET client_encoding = 'SJIS';\nRESET search_path;", "SJIS")]
    [InlineData("SET client_encoding = 'SJIS';\nDISCARD ALL;", "UTF8")]
    [InlineData("SET client_encoding = 'SJIS';\nSELECT 1 \\; SET client_encoding = 'UTF8';", "UTF8")]
    [InlineData("BEGIN;\nSET client_encoding = 'SJIS';\nCOMMIT;\nBEGIN;\nROLLBACK;", "SJIS")]
    [InlineData("SET client_encoding = 'SJIS';\nROLLBACK;", "SJIS")]
    public async Task EncodingOfScriptChanges(string script, string expected)
    {
        await RestoreAsync(script + "\n\\echo :ENCODING\n");
        _output.ToString().Should().Be(expected + "\n");
    }

    /// <summary>
    /// psql changes the encoding back
    /// </summary>
    [Theory]
    [InlineData("BEGIN;\nSET client_encoding = 'SJIS';\n/* a */ rollback;")]
    [InlineData("BEGIN;\nSAVEPOINT a;\nSET client_encoding = 'SJIS';\nROLLBACK TO a;")]
    [InlineData("BEGIN;\nCOMMIT AND CHAIN;\nSET client_encoding = 'SJIS';\nROLLBACK;")]
    [InlineData("BEGIN;\nSET client_encoding = 'SJIS';\nSELECT 1/0;\nCOMMIT;")]
    [InlineData("BEGIN;\nSET LOCAL client_encoding = 'SJIS';\nCOMMIT;")]
    public async Task EncodingOfScriptRolledBack(string script) =>
        (await ShouldFailAsync(script, o => o.OnErrorStop = false)).InnerException.Should().BeOfType<PsqlNotSupportedException>();

    /// <summary>
    /// None of the statements should be executed, even if errors don't stop the script
    /// </summary>
    [Theory]
    [InlineData("gset")]
    [InlineData("gexec")]
    public async Task ResultsOfMultipleStatements(string command)
    {
        await FluentActions.Awaiting(() => RestoreAsync(
                $"CREATE TABLE multiple_{command} (id integer) \\; SELECT 'SELECT 1' AS a \\{command}", o => o.OnErrorStop = false))
            .Should().ThrowAsync<PsqlScriptException>().WithMessage("*multiple commands*");
        (await _database.QueryAsync<bool>($"SELECT to_regclass('multiple_{command}') IS NULL")).Should().BeTrue();
    }

    [Fact]
    public async Task ParametersAreNotReplaced()
    {
        await RestoreAsync("CREATE TABLE no_parameters AS SELECT '@name' AS a, 1 @> 2 AS b;", o => o.OnErrorStop = false);
        await RestoreAsync("CREATE TABLE no_parameters AS SELECT '@name $1 :name' AS a, ARRAY[1] @> ARRAY[2] AS b;");
        (await _database.QueryAsync<string>("SELECT a FROM no_parameters")).Should().Be("@name $1 :name");
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public async Task CopyInlineData(string newLine)
    {
        var name = "copy_" + newLine.Length;
        var script =
            $"""
             CREATE TABLE {name} (id integer, name text);
             COPY {name} FROM stdin;
             1	a\tb
             2	\N
             \.
             \copy {name} FROM stdin CSV
             3,"x;y"
             \.
             -- copy the data /* of */ the table
             /* copy /* nested */ */ COPY {name} FROM stdin;
             4	last
             """;
        await RestoreAsync(script.ReplaceLineEndings(newLine));
        (await _database.QueryAsync<string>($"SELECT string_agg(id || coalesce(name, '?'), '|' ORDER BY id) FROM {name}"))
            .Should().Be("1a\tb|2?|3x;y|4last");
    }

    [Fact]
    public async Task CopyToOutput()
    {
        await RestoreAsync("-- copy to output\nCOPY (SELECT generate_series(1, 2)) TO STDOUT;\n\\copy (SELECT 3) TO STDOUT\n");
        _output.ToString().Should().Be("1\n2\n3\n");
    }

    /// <summary>
    /// After an error in COPY, the data must not be executed
    /// </summary>
    [Fact]
    public async Task FailedCopySkipsData()
    {
        var result = await RestoreAsync(
            """
            CREATE TABLE failed_copy (id integer);
            COPY failed_copy FROM stdin;
            1
            DROP TABLE failed_copy;
            \.
            COPY missing_table FROM stdin;
            DROP TABLE failed_copy;
            \.
            INSERT INTO failed_copy VALUES (5);
            """, o => o.OnErrorStop = false);
        result.Errors.Should().HaveCount(2);
        result.Errors.Select(e => ((PostgresException)e.Exception).SqlState)
            .Should().Equal(PostgresErrorCodes.InvalidTextRepresentation, PostgresErrorCodes.UndefinedTable);
        (await _database.QueryAsync<int>("SELECT sum(id)::integer FROM failed_copy")).Should().Be(5);
    }

    [Fact]
    public async Task StopAtFirstError()
    {
        var e = await ShouldFailAsync("CREATE TABLE stop_1 (id integer);\n\nSELECT missing;\nCREATE TABLE stop_2 (id integer);");
        e.Error.LineNumber.Should().Be(3);
        e.Error.Statement.Should().Be("SELECT missing;");
        e.Message.Should().Contain("script:3");
        e.InnerException.Should().BeOfType<PostgresException>();
        (await ExistsAsync("stop_1")).Should().BeTrue();
        (await ExistsAsync("stop_2")).Should().BeFalse();
    }

    [Fact]
    public async Task ScriptCanStopAtErrors()
    {
        await ShouldFailAsync("SELECT missing;\n\\set ON_ERROR_STOP on\nSELECT missing;", o => o.OnErrorStop = false);
        var result = await RestoreAsync("\\set ON_ERROR_STOP off\nSELECT missing;\nSELECT 1;");
        result.Errors.Should().ContainSingle();
        result.StatementCount.Should().Be(1);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SingleTransaction(bool fail)
    {
        var name = "transaction_" + fail.ToString().ToLowerInvariant();
        var script = $"CREATE TABLE {name} (id integer); CREATE INDEX ON {name} (id);";
        if (fail)
            await ShouldFailAsync(script + "SELECT missing;", o => o.SingleTransaction = true);
        else
            await RestoreAsync(script, o => o.SingleTransaction = true);
        (await ExistsAsync(name)).Should().Be(!fail);
    }

    /// <summary>
    /// The data of a malicious database can't execute commands
    /// </summary>
    [Fact]
    public async Task RestrictedMode()
    {
        (await ShouldFailAsync("\\restrict key\nSELECT 1;\n\\echo x\n")).Message.Should().Contain("restricted");
        (await ShouldFailAsync("\\restrict key\n\\unrestrict other\n")).Message.Should().Contain("wrong key");
        await RestoreAsync("\\restrict key\nSELECT 1;\n\\unrestrict key\n\\echo x\n");
        _output.ToString().Should().Be("x\n");
    }

    [Theory]
    [InlineData("\\i file.sql")]
    [InlineData("\\ir file.sql")]
    [InlineData("\\! echo 1")]
    [InlineData("\\set a `echo 1`")]
    [InlineData("\\copy pg_class to 'file'")]
    [InlineData("\\copy pg_class to program 'echo'")]
    [InlineData("\\lo_import file")]
    [InlineData("\\connect \"host=example.com dbname=postgres\"")]
    [InlineData("\\connect postgres other_user")]
    [InlineData("SELECT 1 \\g file")]
    public async Task CommandsNotSupportedByDefault(string script) =>
        (await ShouldFailAsync(script)).InnerException.Should().BeOfType<PsqlNotSupportedException>();

    [Fact]
    public async Task UnknownCommand() =>
        (await ShouldFailAsync("\\unknown")).Message.Should().Contain("\\unknown");

    [Theory]
    [InlineData("SELECT 'a;")]
    [InlineData("SELECT $a$;")]
    [InlineData("\\if true\nSELECT 1;")]
    public async Task IncompleteScript(string script) => await ShouldFailAsync(script);

    [Fact]
    public async Task CustomHandler()
    {
        var handler = new CustomCommandHandler();
        await RestoreAsync(
            """
            \set value `a command`
            \! shell command
            CREATE TABLE custom_handler (id integer);
            \copy custom_handler from 'data.txt'
            \copy custom_handler to 'result.txt'
            \lo_import 'a file' comment
            \ir other.sql
            \echo :value :included
            """, o => o.Handler = handler);
        _output.ToString().Should().Be("result of a command 1\n");
        handler.Calls.Should().Equal("shell command", "data.txt", "result.txt", "lo_import a file,comment", "other.sql True");
        Encoding.UTF8.GetString(handler.CopyResult.ToArray()).Should().Be("1\n2\n");
    }

    [Fact]
    public async Task ConnectToOtherDatabase()
    {
        await using var other = await TestServer.Latest.CreateDatabaseAsync();
        await RestoreAsync($"\\connect {other.Name}\nCREATE TABLE connected (id integer);\n\\echo :DBNAME");
        _output.ToString().Should().Be(other.Name + "\n");
        (await other.QueryAsync<long>("SELECT count(*) FROM pg_class WHERE relname = 'connected'")).Should().Be(1);
        (await ExistsAsync("connected")).Should().BeFalse();
    }

    /// <summary>
    /// The new connection must also use the password provider
    /// </summary>
    [Fact]
    public async Task ConnectWithDataSource()
    {
        var builder = new NpgsqlDataSourceBuilder(
            new NpgsqlConnectionStringBuilder(_database.ConnString) { Password = null }.ConnectionString);
        builder.UsePasswordProvider(_ => "postgres", (_, _) => new ValueTask<string>("postgres"));
        await using var dataSource = builder.Build();
        await using var connection = dataSource.CreateConnection();
        await PsqlRestore.RestoreAsync(
            connection,
            new MemoryStream("\\connect postgres\n\\echo :DBNAME\n\\connect template1\nSELECT 1;"u8.ToArray()),
            new PsqlRestoreOptions { Output = _output });
        _output.ToString().Should().Be("postgres\n");
    }

    /// <summary>
    /// A dump sets search_path to be empty, for example
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SessionSettings(bool restore)
    {
        await using var connection = new NpgsqlConnection(_database.ConnString);
        await connection.OpenAsync();
        await ExecuteAsync("SET search_path = 'before'; SET statement_timeout = 12345");
        await PsqlRestore.RestoreAsync(
            connection,
            new MemoryStream("SET search_path = ''; SET statement_timeout = 0; SET ROLE pg_monitor; SET client_encoding = 'LATIN1';"u8.ToArray()),
            new PsqlRestoreOptions { RestoreSessionSettings = restore });
        connection.State.Should().Be(System.Data.ConnectionState.Open);
        var expected = restore ? "before|12345ms|none|UTF8" : "\"\"|0|pg_monitor|UTF8";
        (await ExecuteAsync(
                "SELECT concat_ws('|', current_setting('search_path'), current_setting('statement_timeout'), current_setting('role'), current_setting('client_encoding'))"))
            .Should().Be(expected);

        async Task<object?> ExecuteAsync(string sql)
        {
            using var command = new NpgsqlCommand(sql, connection);
            return await command.ExecuteScalarAsync();
        }
    }

    /// <summary>
    /// The settings can't be restored, but that must not hide the error
    /// </summary>
    [Fact]
    public async Task FailInTransactionOfScript()
    {
        var e = await ShouldFailAsync("BEGIN; SET search_path = ''; SELECT 1/0;");
        ((PostgresException)e.InnerException!).SqlState.Should().Be(PostgresErrorCodes.DivisionByZero);
    }

#if NETCOREAPP3_0_OR_GREATER
    // On earlier frameworks, reading from a socket can't be cancelled, so async commands of Npgsql don't time out
    [Theory]
    [InlineData("SELECT pg_sleep(20);")]
    [InlineData("COPY (SELECT pg_sleep(20)) TO STDOUT;")]
    public async Task CommandTimeout(string script)
    {
        var e = await ShouldFailAsync(script, o => o.CommandTimeout = TimeSpan.FromSeconds(1));
        e.InnerException.Should().BeOfType<NpgsqlException>().Which.InnerException.Should().BeOfType<TimeoutException>();
    }
#endif

    [Fact]
    public async Task Cancel()
    {
        using var cts = new CancellationTokenSource(500);
        await FluentActions.Awaiting(() => PsqlRestore.RestoreAsync(
                _database.ConnString, new MemoryStream("SELECT pg_sleep(20);"u8.ToArray()), cancellationToken: cts.Token))
            .Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task DoesNotDisposeStream()
    {
        using var stream = new MemoryStream("SELECT 1;"u8.ToArray());
        await PsqlRestore.RestoreAsync(_database.ConnString, stream);
        stream.CanRead.Should().BeTrue();
    }

    private Task<bool> ExistsAsync(string table) => _database.QueryAsync<bool>($"SELECT to_regclass('{table}') IS NOT NULL");

    private sealed class CustomCommandHandler : PsqlCommandHandler
    {
        public List<string> Calls { get; } = [];

        public MemoryStream CopyResult { get; } = new();

        public override string EvaluateBacktick(PsqlSession session, string shellCommand) => "result of " + shellCommand;

        protected override Task ExecuteShellAsync(PsqlSession session, string? shellCommand, CancellationToken cancellationToken)
        {
            Calls.Add(shellCommand!);
            return Task.CompletedTask;
        }

        protected override Task<Stream> OpenCopySourceAsync(PsqlSession session, PsqlCopyCommand copy, CancellationToken cancellationToken)
        {
            Calls.Add(copy.File!);
            return Task.FromResult<Stream>(new MemoryStream("1\n2\n"u8.ToArray()));
        }

        protected override Task<Stream> OpenCopyDestinationAsync(PsqlSession session, PsqlCopyCommand copy, CancellationToken cancellationToken)
        {
            Calls.Add(copy.File!);
            return Task.FromResult<Stream>(CopyResult);
        }

        protected override Task<Stream> OpenIncludeAsync(PsqlSession session, string fileName, bool isRelative, CancellationToken cancellationToken)
        {
            Calls.Add($"{fileName} {isRelative}");
            return Task.FromResult<Stream>(new MemoryStream("\\set included 1\n"u8.ToArray()));
        }

        protected override Task<PsqlCommandResult> ExecuteOtherAsync(
            PsqlSession session, PsqlBackslashCommand command, CancellationToken cancellationToken)
        {
            Calls.Add($"{command.Name} {string.Join(',', command.ReadArguments())}");
            return Task.FromResult(PsqlCommandResult.Handled);
        }
    }
}
