using System.Text;
using Postgres.Tools.Net.Commands;
using Postgres.Tools.Net.Internal;
using Postgres.Tools.Net.Psql;

namespace Postgres.Tools.Net.Tests;

/// <summary>
/// Tests of options and overloads. <see cref="RoundTripTests"/> has the tests of the content
/// </summary>
public class BackupRestoreTests
{
    private static readonly TestServer Server = TestServer.Latest;

    private const string Schema = "CREATE TABLE a (id integer); INSERT INTO a VALUES (1); CREATE SCHEMA s; CREATE TABLE s.b (id integer);";

    /// <summary>
    /// The backup should be the same for a file and a stream, except for the line endings of a script on Windows, which are documented
    /// </summary>
    [Theory]
    [InlineData(PgBackupFormat.Plain, PgBackupCompression.None)]
    [InlineData(PgBackupFormat.Plain, PgBackupCompression.Gzip)]
    [InlineData(PgBackupFormat.Custom, PgBackupCompression.Zstd)]
    [InlineData(PgBackupFormat.Tar, PgBackupCompression.None)]
    public async Task FileAndStream(PgBackupFormat format, PgBackupCompression compression)
    {
        var compressionOptions = PgBackupCompressionOptions.Format(compression);
        await using var database = await Server.CreateDatabaseAsync();
        // The line endings in the function must be kept
        await database.ExecuteAsync(Schema + "CREATE FUNCTION f() RETURNS text LANGUAGE sql AS $$\nSELECT 'a\n\r\nb'\n$$;");

        using var tempFile = new TempFile();
        var file = tempFile.Path;
        await PgBackup.BackupAsync(database.ConnString, new PgBackupOptions { Format = format, Compression = compressionOptions, FileName = file });
        using var stream = new MemoryStream();
        await PgBackup.BackupAsync(database.ConnString, new PgBackupOptions { Format = format, Compression = compressionOptions }, stream);

        if (format == PgBackupFormat.Plain)
        {
            var script = DumpHelpers.ReadScript(await File.ReadAllBytesAsync(file));
            script.Should().Contain("\nSELECT 'a\n\r\nb'\n").And.NotContain(";\r\n");
            if (OperatingSystem.IsWindows() && compression == PgBackupCompression.None)
                script = script.Replace("\n", "\r\n");
            DumpHelpers.ReadScript(stream.ToArray()).Should().Be(script);
        }
        else
            stream.Length.Should().Be(new FileInfo(file).Length);

        foreach (var info in new[] { await PgBackupFile.GetInfoAsync(file), PgBackupFile.GetInfo(stream.ToArray()) })
        {
            info.Format.Should().Be(format);
            info.IsText.Should().Be(format == PgBackupFormat.Plain);
            info.Compression.Should().Be(format == PgBackupFormat.Plain ? compression : PgBackupCompression.None);
        }
    }

    /// <summary>
    /// <c>pg_dump</c> must support all kinds of values
    /// </summary>
    [Fact]
    public async Task CompressionOptions()
    {
        await using var database = await Server.CreateDatabaseAsync();
        await database.ExecuteAsync(Schema);
        var longMode = new Dictionary<string, string> { ["long"] = "" };
        foreach (var (options, expected) in new[]
                 {
                     (PgBackupCompressionOptions.Format(PgBackupCompression.None), PgBackupCompression.None),
                     (PgBackupCompressionOptions.Format(PgBackupCompression.Gzip), PgBackupCompression.Gzip),
                     (PgBackupCompressionOptions.Format(PgBackupCompression.Gzip, 9), PgBackupCompression.Gzip),
                     (PgBackupCompressionOptions.Format(PgBackupCompression.Lz4), PgBackupCompression.Lz4),
                     (PgBackupCompressionOptions.Format(PgBackupCompression.Lz4, 12), PgBackupCompression.Lz4),
                     (PgBackupCompressionOptions.Format(PgBackupCompression.Zstd, -5), PgBackupCompression.Zstd),
                     (PgBackupCompressionOptions.Format(PgBackupCompression.Zstd, options: longMode), PgBackupCompression.Zstd),
                     (PgBackupCompressionOptions.Format(PgBackupCompression.Zstd, 3, longMode), PgBackupCompression.Zstd),
                     (PgBackupCompressionOptions.Raw("zstd:level=3,long=on"), PgBackupCompression.Zstd)
                 })
        {
            using var stream = new MemoryStream();
            await PgBackup.BackupAsync(database.ConnString, new PgBackupOptions { Compression = options }, stream);
            PgBackupFile.GetInfo(stream.ToArray()).Compression.Should().Be(expected, "of {0}", options);
        }
    }

    [Theory]
    [InlineData(PgBackupCompression.Gzip, 5)]
    [InlineData(PgBackupCompression.Zstd, 3)]
    public async Task CompressedScript(PgBackupCompression compression, int level)
    {
        await using var source = await Server.CreateDatabaseAsync();
        await source.ExecuteAsync("CREATE TABLE compressed AS SELECT i FROM generate_series(1, 100000) i");
        using var stream = new MemoryStream();
        await PgBackup.BackupAsync(source.ConnString, new PgBackupOptions { Compression = PgBackupCompressionOptions.Format(compression, level) }, stream);
        stream.Position = 0;
        (await PgBackupFile.GetInfoAsync(stream)).Compression.Should().Be(compression);

        await using var target = await Server.CreateDatabaseAsync();
        var restore = () => PsqlRestore.RestoreAsync(target.ConnString, stream);
#if !NET11_0_OR_GREATER
        if (compression == PgBackupCompression.Zstd)
        {
            await restore.Should().ThrowAsync<NotSupportedException>();
            return;
        }
#endif
        await restore();
        (await target.QueryAsync<long>("SELECT count(*) FROM compressed")).Should().Be(100000);
    }

    [Theory]
    [InlineData("it's a \"weird\" name=\\; $PATH %PATH%")]
    [InlineData("postgresql://localhost")]
    [InlineData("日本 ünï")]
    public async Task DatabaseNameThatLooksLikeConnectionString(string name)
    {
        name += $"_{Guid.NewGuid().ToString("N")[..8]}"; // The target frameworks are tested at the same time
        await Server.CreateNamedDatabaseAsync(name);
        try
        {
            var connString = new NpgsqlConnectionStringBuilder(Server.MasterConnString) { Database = name, Pooling = false }.ConnectionString;
            await TestServer.ExecuteAsync(connString, Schema);
            using var stream = new MemoryStream();
            await PgBackup.BackupAsync(connString, new PgBackupOptions { Format = PgBackupFormat.Custom }, stream);
            stream.Position = 0;
            await PgRestore.RestoreAsync(connString, new PgRestoreOptions { Clean = true, ExitOnError = true }, stream);

            // The script connects to the database, which escapes the name in the same way
            stream.SetLength(0);
            await PgBackup.BackupAsync(connString, new PgBackupOptions { Create = true, Clean = true }, stream);
            stream.Position = 0;
            await PsqlRestore.RestoreAsync(Server.MasterConnString + ";Pooling=false", stream);
            (await TestServer.QueryAsync<int>(connString, "SELECT id FROM a")).Should().Be(1);
        }
        finally
        {
            await Server.DropDatabaseAsync(name);
        }
    }

    [Theory]
    [InlineData("Backup.bin", PgBackupFormat.Custom)]
    [InlineData("Backup.tar", PgBackupFormat.Tar)]
    public async Task RestoreExistingBackup(string name, PgBackupFormat format)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "TestFiles", name);
        (await PgBackupFile.GetInfoAsync(path)).Format.Should().Be(format);
        foreach (var specify in new[] { true, false })
        {
            await using var database = await Server.CreateDatabaseAsync();
            var options = new PgRestoreOptions { Database = database.Name, Format = specify ? format : null, ExitOnError = true };
            using var stream = File.OpenRead(path);
            if (specify)
                await PgRestore.RestoreAsync(Server.MasterConnString, options, path);
            else
                await PgRestore.RestoreAsync(Server.MasterConnString, options, stream);
            (await database.QueryAsync<long>("SELECT count(*) FROM public.\"Child\"")).Should().Be(3);
        }
    }

    [Fact]
    public async Task Filters()
    {
        await using var database = await Server.CreateDatabaseAsync();
        await database.ExecuteAsync(Schema);
        (await DumpAsync(new PgBackupOptions { Schemas = ["s"] })).Should().Contain("CREATE TABLE s.b").And.NotContain("public.a");
        (await DumpAsync(new PgBackupOptions { ExcludeSchemas = ["s"] })).Should().Contain("CREATE TABLE public.a").And.NotContain("s.b");
        (await DumpAsync(new PgBackupOptions { Tables = ["a"] })).Should().Contain("CREATE TABLE public.a").And.NotContain("s.b");
        (await DumpAsync(new PgBackupOptions { SchemaOnly = true })).Should().Contain("CREATE TABLE public.a").And.NotContain("COPY");
        (await DumpAsync(new PgBackupOptions { DataOnly = true })).Should().Contain("COPY public.a").And.NotContain("CREATE TABLE");
        (await DumpAsync(new PgBackupOptions { Clean = true, UseIfExists = true })).Should().Contain("DROP TABLE IF EXISTS public.a");
        return;

        Task<string> DumpAsync(PgBackupOptions options) => DumpHelpers.DumpAsync(Server, database.Name, options);
    }

    [Fact]
    public async Task InvalidArguments()
    {
        const string connString = "Host=localhost;Username=postgres";
        await FluentActions.Awaiting(() => PgBackup.BackupAsync(connString, new PgBackupOptions(), new MemoryStream()))
            .Should().ThrowAsync<ArgumentException>().WithMessage("*must specify a database*");
        await FluentActions.Awaiting(() => PgBackup.BackupAsync(connString, new PgBackupOptions(), "postgres"))
            .Should().ThrowAsync<ArgumentException>().WithMessage("*FileName must be set*");
        await FluentActions.Awaiting(() => PgBackup.BackupAsync(connString, new PgBackupOptions { FileName = "a" }, "postgres", new MemoryStream()))
            .Should().ThrowAsync<ArgumentException>().WithMessage("*FileName must be null*");
        await FluentActions.Awaiting(() => PgRestore.RestoreAsync(
                Server.MasterConnString, new PgRestoreOptions { Database = "postgres" }, new MemoryStream("SELECT 1;"u8.ToArray())))
            .Should().ThrowAsync<InvalidDataException>().WithMessage("*PsqlRestore*");
    }

    /// <summary>
    /// Restores data to a database that already has the schema, in the wrong order for the foreign key
    /// </summary>
    [Theory]
    [InlineData(PgBackupFormat.Custom)]
    [InlineData(PgBackupFormat.Plain)]
    public async Task DisableTriggers(PgBackupFormat format)
    {
        const string schema = "CREATE TABLE b (id integer PRIMARY KEY); CREATE TABLE a (id integer REFERENCES b);";
        await using var source = await Server.CreateDatabaseAsync();
        await source.ExecuteAsync(schema + "INSERT INTO b VALUES (1); INSERT INTO a VALUES (1);");
        await using var target = await Server.CreateDatabaseAsync();
        await target.ExecuteAsync(schema);

        var plain = format == PgBackupFormat.Plain;
        using var stream = new MemoryStream();
        await PgBackup.BackupAsync(
            source.ConnString, new PgBackupOptions { Format = format, DataOnly = plain, DisableTriggers = plain }, stream);
        stream.Position = 0;
        if (plain)
            await PsqlRestore.RestoreAsync(target.ConnString, stream);
        else
        {
            await FluentActions.Awaiting(() => PgRestore.RestoreAsync(target.ConnString, new PgRestoreOptions { DataOnly = true }, stream))
                .Should().ThrowAsync<PgToolCommandFailedException>();
            await target.ExecuteAsync("TRUNCATE a, b");
            stream.Position = 0;
            await PgRestore.RestoreAsync(target.ConnString, new PgRestoreOptions { DataOnly = true, DisableTriggers = true }, stream);
        }
        (await target.QueryAsync<long>("SELECT (SELECT count(*) FROM a) + (SELECT count(*) FROM b)")).Should().Be(2);
    }

    [Fact]
    [Trait("Category", "Seed")]
    public async Task FailedCommands()
    {
        var error = (await FluentActions.Awaiting(() => PgBackup.BackupAsync(Server.MasterConnString, new PgBackupOptions(), "missing", new MemoryStream()))
            .Should().ThrowAsync<PgToolCommandFailedException>()).Which;
        error.StdError.Should().Contain("\"missing\" does not exist");
        error.Message.Should().NotContain("Password");

        // Failures of the stream should be thrown, and not wait forever
        var seed = await Server.GetSeedDatabaseAsync();
        await FluentActions.Awaiting(() => PgBackup.BackupAsync(Server.MasterConnString, new PgBackupOptions(), seed, new FailingStream()))
            .Should().ThrowAsync<InvalidTimeZoneException>().WaitAsync(TimeSpan.FromSeconds(60));
        using var cancelled = new CancellationTokenSource();
        await FluentActions.Awaiting(() => PgBackup.BackupAsync(Server.MasterConnString, new PgBackupOptions(), seed, new CancellingStream(cancelled), cancelled.Token))
            .Should().ThrowAsync<OperationCanceledException>().WaitAsync(TimeSpan.FromSeconds(60));
    }

    [Fact]
    public async Task ErrorsShouldNotHaveColors()
    {
        const string variable = "PG_COLOR";
        var previous = Environment.GetEnvironmentVariable(variable);
        Environment.SetEnvironmentVariable(variable, "always");
        try
        {
            var error = (await FluentActions.Awaiting(() => PgBackup.BackupAsync(Server.MasterConnString, new PgBackupOptions(), "missing", new MemoryStream()))
                .Should().ThrowAsync<PgToolCommandFailedException>()).Which;
            error.StdError.Should().StartWith("pg_dump: error: ").And.NotContain("\e");
        }
        finally
        {
            Environment.SetEnvironmentVariable(variable, previous);
        }
    }

    private sealed class FailingStream : MemoryStream
    {
        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            throw new InvalidTimeZoneException();

#if NETCOREAPP
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
            throw new InvalidTimeZoneException();
#endif
    }

    /// <summary>
    /// Cancels when the first output is written, so that the command has started and isn't complete
    /// </summary>
    private sealed class CancellingStream(CancellationTokenSource source) : MemoryStream
    {
        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            source.Cancel();
            return Task.CompletedTask;
        }

#if NETCOREAPP
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            source.Cancel();
            return default;
        }
#endif
    }
}
