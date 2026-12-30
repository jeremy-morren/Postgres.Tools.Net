using System.Text;
using System.Text.RegularExpressions;
using Postgres.Tools.Net.Commands;
using Postgres.Tools.Net.Internal;
using Postgres.Tools.Net.Psql;

namespace Postgres.Tools.Net.Tests.Psql;

/// <summary>
/// Executes scripts with the real <c>psql</c> and with our port, and compares what they send to the server
/// </summary>
public class PsqlComparisonTests
{
    private static string ScriptsDirectory { get; } =
        Environment.GetEnvironmentVariable("PG_REGRESS_DIR") is { Length: > 0 } regress
            ? regress
            : Path.Combine(AppContext.BaseDirectory, "TestFiles", "Scripts");

    /// <summary>
    /// Scripts of PostgreSQL's own tests, or all scripts of a directory in <c>PG_REGRESS_DIR</c>
    /// </summary>
    public static TheoryData<string> Scripts =>
        new TheoryData<string>(Directory.EnumerateFiles(ScriptsDirectory, "*.sql").Select(f => Path.GetFileName(f)).OrderBy(f => f));

    [Theory]
    [MemberData(nameof(Scripts))]
    public async Task ShouldSendSameAsPsql(string file)
    {
        var script = (await File.ReadAllTextAsync(Path.Combine(ScriptsDirectory, file), Encoding.UTF8)).ReplaceLineEndings("\n");
        // Commands that query the catalog, to describe or list objects, and those that aren't supported
        script = CatalogCommandRegex.Replace(script, "");
        script = NotSupportedVariableRegex.Replace(script, "");
        script = NotSupportedCommandRegex.Replace(script, "\\g");
        script = CombinedCopyRegex.Replace(script, "");
        script = OutputFileRegex.Replace(script, "\\g");
        await CompareAsync(script);
        await CompareAsync(script.ReplaceLineEndings("\r\n"));
    }

    /// <summary>
    /// Compares what is sent for a script
    /// </summary>
    /// <param name="script">Script</param>
    /// <param name="otherCommands">What the handler returns for commands that aren't supported</param>
    internal static async Task<IReadOnlyList<string>> CompareAsync(string script, PsqlCommandResult otherCommands = PsqlCommandResult.Handled)
    {
        await using var server = new RecordingServer();
        using (var file = TempFile.Create(script))
        {
            // The port is of version 19. Its parser is the same as in the latest minor versions of 18
            var psql = PgToolFinder.FindPgTool("psql", new Version(18, 0), selection: PgToolSelection.Newest);
            var env = new PgConnectionInfo(
                "SSL Mode=Disable", new Version(18, 0), "127.0.0.1", server.Port, "postgres", "postgres").GetEnvVariables();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            await LongCmdRunner.RunAsync(psql, ["--no-psqlrc", "--quiet", $"--file={file.Path}", "--dbname=postgres"], env, null, timeout.Token);
        }

        var handler = new RecordingHandler(otherCommands);
        // Version 19 can no longer turn off standard_conforming_strings
        await using var connection = new NpgsqlConnection(TestServer.Oldest.MasterConnString);
        await PsqlRestore.RestoreAsync(
            connection,
            new NonSeekableStream(new MemoryStream(Encoding.UTF8.GetBytes(script)), 777),
            new PsqlRestoreOptions { Handler = handler, OnErrorStop = false });

        for (var i = 0; i < Math.Min(server.Received.Count, handler.Received.Count); i++)
            handler.Received[i].Should().Be(server.Received[i], "that is what psql sent for query {0}", i);
        handler.Received.Should().HaveCount(server.Received.Count, "the last queries are {0} and {1}",
            handler.Received.LastOrDefault(), server.Received.LastOrDefault());
        return handler.Received;
    }

    /// <summary>
    /// Records, instead of executing. Only sets <c>standard_conforming_strings</c>, since it affects parsing
    /// </summary>
    private sealed class RecordingHandler(PsqlCommandResult otherCommands) : PsqlCommandHandler
    {
        public List<string> Received { get; } = [];

        public override Task ExecuteQueryAsync(PsqlSession session, IReadOnlyList<string> statements, CancellationToken cancellationToken)
        {
            var query = string.Concat(statements);
            Received.Add(query);
            return RecordingServer.StandardStringsRegex.IsMatch(query)
                ? base.ExecuteQueryAsync(session, statements, cancellationToken)
                : Task.CompletedTask;
        }

        public override async Task CopyInAsync(PsqlSession session, string statement, Stream data, CancellationToken cancellationToken)
        {
            Received.Add(statement);
            // Neither sends the data if the statement isn't valid
            if (!RecordingServer.IsCopyFromStdin(statement))
                return;
            using var reader = new StreamReader(data, Encoding.UTF8);
            Received.Add($"c:{await reader.ReadToEndAsync(cancellationToken)}");
        }

        protected override Task CopyOutAsync(PsqlSession session, string statement, CancellationToken cancellationToken)
        {
            Received.Add(statement);
            return Task.CompletedTask;
        }

        protected override Task<PsqlCommandResult> ExecuteOtherAsync(PsqlSession session, PsqlBackslashCommand command, CancellationToken cancellationToken) =>
            Task.FromResult(otherCommands);

        public override Task<PsqlCommandResult> ExecuteCommandAsync(PsqlSession session, PsqlBackslashCommand command, CancellationToken cancellationToken) =>
            command.Name is "c" or "connect"
                ? Task.FromResult(PsqlCommandResult.Handled)
                : base.ExecuteCommandAsync(session, command, cancellationToken);

        public override string EvaluateBacktick(PsqlSession session, string shellCommand) => "";
    }

    private static readonly Regex CatalogCommandRegex = new(@"^\s*\\(d|s[fv]|z|l|h).*$", RegexOptions.Multiline);

    private static readonly Regex NotSupportedVariableRegex = new(@"^\\set (ON_ERROR_ROLLBACK|AUTOCOMMIT)\b.*$", RegexOptions.Multiline);

    /// <summary>
    /// Writes the result to a file, which isn't supported
    /// </summary>
    private static readonly Regex OutputFileRegex = new(@"\\g :g_out_file\b");

    /// <summary>
    /// COPY in a query with multiple commands, which Npgsql can't execute
    /// </summary>
    private static readonly Regex CombinedCopyRegex = new(@"\bCOPY [^;]*?(FROM STDIN|TO STDOUT)\s*\\;\s*", RegexOptions.IgnoreCase);

    /// <summary>
    /// Our interpreter executes the first two itself, so the handler can't record them. The rest uses the extended query protocol
    /// </summary>
    private static readonly Regex NotSupportedCommandRegex = new(@"\\(gset|gexec|gdesc|crosstabview|watch|bind(_named)?|parse|close_prepared|startpipeline|endpipeline|sendpipeline|syncpipeline|flush(request)?|getresults)\b.*$", RegexOptions.Multiline);
}
