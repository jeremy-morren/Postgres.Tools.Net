using System.Text.RegularExpressions;
using Postgres.Tools.Net.Psql;

namespace Postgres.Tools.Net.Tests;

/// <summary>
/// Restores a backup of the database that has all features, and compares the databases.
/// There is a class for each format so that they are executed in parallel
/// </summary>
[Trait("Category", "Seed")]
public abstract class RoundTripTests
{
    public static TheoryData<string> Servers => TestServer.All;

    protected abstract PgBackupOptions Options { get; }

    protected virtual Task<PgBackupOptions> GetOptionsAsync(TestServer server) => Task.FromResult(Options);

    [Theory]
    [MemberData(nameof(Servers))]
    public async Task RoundTrip(string address)
    {
        var server = TestServer.Get(address);
        var seed = await server.GetSeedDatabaseAsync();
        var path = Path.Combine(Path.GetTempPath(), $"br_{Guid.NewGuid():N}");
        await using var database = await server.CreateDatabaseAsync();
        try
        {
            var options = await GetOptionsAsync(server);
            options.FileName = path;
            options.ToolSelection = PgToolSelection.PreferMatchingVersion;
            await PgBackup.BackupAsync(server.MasterConnString, options, seed);

            var info = await PgBackupFile.GetInfoAsync(path);
            info.Format.Should().Be(options.Format);
            if (options.Format != PgBackupFormat.Plain)
            {
                info.ServerVersion.Should().Be(await server.GetVersionAsync());
                info.ToolVersion!.Major.Should().BeGreaterThanOrEqualTo(info.ServerVersion!.Major);
            }

            await RestoreTimescaleAsync(database, () => RestoreAsync(server, database, path));

            var expected = await DumpHelpers.DumpAsync(server, seed);
            (await DumpHelpers.DumpAsync(server, database.Name)).ShouldBeSameScript(expected);
        }
        finally
        {
            if (Directory.Exists(path))
                Directory.Delete(path, true);
            File.Delete(path);
        }
    }

    protected virtual async Task RestoreAsync(TestServer server, TestDatabase database, string path) =>
        await PgRestore.RestoreAsync(database.ConnString, await GetRestoreOptionsAsync(server), path);

    /// <summary>
    /// If only newer tools are installed, then they can't exit on errors. Without the option, errors are still thrown at the end
    /// </summary>
    protected static async Task<PgRestoreOptions> GetRestoreOptionsAsync(TestServer server)
    {
        var version = await server.GetVersionAsync();
        var tool = PgToolFinder.GetToolVersion(PgToolFinder.FindPgTool("pg_restore", version, selection: PgToolSelection.PreferMatchingVersion));
        return new PgRestoreOptions { ExitOnError = version.Major >= 17 || tool.Major < 17, ToolSelection = PgToolSelection.PreferMatchingVersion };
    }

    /// <summary>
    /// Restores a database that uses TimescaleDB if it is installed, which requires calling these functions
    /// </summary>
    public static async Task RestoreTimescaleAsync(TestDatabase database, Func<Task> restore)
    {
        // The same condition as in seed.sql
        if (!await database.QueryAsync<bool>("SELECT EXISTS (SELECT FROM pg_available_extensions WHERE name = 'timescaledb')"))
        {
            await restore();
            return;
        }

        await database.ExecuteAsync("CREATE EXTENSION timescaledb");
        await database.ExecuteAsync("SELECT timescaledb_pre_restore()");
        await restore();
        await database.ExecuteAsync("SELECT timescaledb_post_restore()");
    }
}

public class CustomRoundTripTests : RoundTripTests
{
    protected override PgBackupOptions Options => new() { Format = PgBackupFormat.Custom };
}

public class TarRoundTripTests : RoundTripTests
{
    protected override PgBackupOptions Options => new() { Format = PgBackupFormat.Tar };

    protected override async Task RestoreAsync(TestServer server, TestDatabase database, string path)
    {
        // Also tests a stream that doesn't support seeking
        using var stream = new NonSeekableStream(File.OpenRead(path));
        await PgRestore.RestoreAsync(database.ConnString, await GetRestoreOptionsAsync(server), stream);
    }
}

public class DirectoryRoundTripTests : RoundTripTests
{
    protected override PgBackupOptions Options => new() { Format = PgBackupFormat.Directory, Jobs = 2 };
}

/// <summary>
/// The reference for the tests of the parser: a restore with psql itself
/// </summary>
public class PsqlToolRoundTripTests : RoundTripTests
{
    protected override PgBackupOptions Options => new() { Format = PgBackupFormat.Plain };

    protected override async Task RestoreAsync(TestServer server, TestDatabase database, string path)
    {
        // A newer pg_dump always writes this. PsqlRestore ignores it if the server doesn't have the setting, but psql doesn't
        if ((await server.GetVersionAsync()).Major < 17)
            await File.WriteAllTextAsync(path, (await File.ReadAllTextAsync(path)).Replace("SET transaction_timeout = 0;\n", ""));
        await server.ExecutePsqlAsync(database.Name, $"--file={path}");
    }
}

public class PlainRoundTripTests : RoundTripTests
{
    protected override PgBackupOptions Options => new() { Format = PgBackupFormat.Plain };

    protected override async Task RestoreAsync(TestServer server, TestDatabase database, string path)
    {
        using var stream = new NonSeekableStream(File.OpenRead(path));
        var result = await PsqlRestore.RestoreAsync(database.ConnString, stream);
        result.StatementCount.Should().BeGreaterThan(100);
        result.Errors.Should().BeEmpty();
    }
}

public class GzipInsertsRoundTripTests : RoundTripTests
{
    protected override PgBackupOptions Options => new() { Format = PgBackupFormat.Plain, Compression = PgBackupCompressionOptions.Format(PgBackupCompression.Gzip, 5), ColumnInserts = true };

    protected override async Task<PgBackupOptions> GetOptionsAsync(TestServer server)
    {
        // TimescaleDB 2.28, the last version for PostgreSQL 15, fails when pg_dump uses INSERT with compressed chunks
        var options = Options;
        options.ColumnInserts = (await server.GetVersionAsync()).Major != 15;
        return options;
    }

    protected override async Task RestoreAsync(TestServer server, TestDatabase database, string path) =>
        await PsqlRestore.RestoreAsync(database.ConnString, path);
}

/// <summary>
/// The seed is a script for psql, so psql itself should create the same database
/// </summary>
[Trait("Category", "Seed")]
public class SeedTests
{
    public static TheoryData<string> Servers => TestServer.All;

    [Theory]
    [MemberData(nameof(Servers))]
    public async Task PsqlShouldCreateSameDatabase(string address)
    {
        var server = TestServer.Get(address);
        var seed = await server.GetSeedDatabaseAsync();
        await using var database = await server.CreateDatabaseAsync();
        await server.ExecutePsqlAsync(database.Name, $"--file={Path.Combine(TestServer.SeedDirectory, "seed.sql")}");

        Normalize(await DumpHelpers.DumpAsync(server, database.Name)).ShouldBeSameScript(Normalize(await DumpHelpers.DumpAsync(server, seed)));
        return;

        // The metadata of TimescaleDB has the time that objects were created, and a random ID
        static string Normalize(string script) => MetadataRegex.Replace(script, "metadata");
    }

    private static readonly Regex MetadataRegex = new(@"20(2[5-9]|[3-9]\d)-\d\d-\d\d \d\d:\d\d:\d\d(\.\d+)?[+-]\d\d(:\d\d)?|(?<=^(exported_)?uuid\t)[\w-]+", RegexOptions.Multiline);
}

/// <summary>
/// A stream like that of an HTTP request, which can't seek and returns less than was requested
/// </summary>
public sealed class NonSeekableStream(Stream stream, int maxRead = 1000) : Stream
{
    public override int Read(byte[] buffer, int offset, int count) => stream.Read(buffer, offset, Math.Min(count, maxRead));

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        stream.ReadAsync(buffer, offset, Math.Min(count, maxRead), cancellationToken);

#if NETCOREAPP
    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
        stream.ReadAsync(buffer[..Math.Min(buffer.Length, maxRead)], cancellationToken);
#endif

    protected override void Dispose(bool disposing)
    {
        if (disposing) stream.Dispose();
        base.Dispose(disposing);
    }

    public bool IsDisposed => !stream.CanRead;

    public override bool CanRead => stream.CanRead;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override void Flush() {}
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
