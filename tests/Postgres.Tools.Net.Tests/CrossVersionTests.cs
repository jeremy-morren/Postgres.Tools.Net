using Postgres.Tools.Net.Psql;

namespace Postgres.Tools.Net.Tests;

/// <summary>
/// Tests backups between versions, and with a version of the tools that isn't that of the server
/// </summary>
[Trait("Category", "CrossVersion")]
public class CrossVersionTests
{
    /// <summary>
    /// The database of the oldest server, which newer servers support too. TimescaleDB requires the same version of the extension,
    /// so this uses a database without it
    /// </summary>
    private const string Schema =
        """
        CREATE TYPE mood AS ENUM ('sad', 'happy');
        CREATE TABLE parent (id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY, mood mood, document tsvector);
        CREATE TABLE child (id integer PRIMARY KEY, parent_id integer REFERENCES parent, value jsonb) PARTITION BY RANGE (id);
        CREATE TABLE child_1 PARTITION OF child FOR VALUES FROM (0) TO (1000);
        INSERT INTO parent (mood, document) SELECT 'happy', to_tsvector('english', 'word ' || i) FROM generate_series(1, 100) i;
        INSERT INTO child SELECT i, i, jsonb_build_object('i', i) FROM generate_series(1, 100) i;
        CREATE FUNCTION f(i integer) RETURNS integer LANGUAGE sql RETURN i + 1;
        CREATE VIEW v AS SELECT p.id, f(p.id) FROM parent p JOIN child c ON c.parent_id = p.id;
        """;

    public static TheoryData<string> Servers => TestServer.All;

    /// <summary>
    /// The latest version of the tools should be able to backup all servers, and restore to the same server
    /// </summary>
    [Theory]
    [MemberData(nameof(Servers))]
    public async Task LatestToolsWithEachServer(string address)
    {
        var server = TestServer.Get(address);
        await using var source = await server.CreateDatabaseAsync();
        await source.ExecuteAsync(Schema);
        foreach (var format in new[] { PgBackupFormat.Custom, PgBackupFormat.Plain })
        {
            using var stream = new MemoryStream();
            await PgBackup.BackupAsync(source.ConnString, new PgBackupOptions { Format = format, ToolSelection = PgToolSelection.Newest }, stream);
            stream.Position = 0;

            await using var target = await server.CreateDatabaseAsync();
            if (format == PgBackupFormat.Plain)
                await PsqlRestore.RestoreAsync(target.ConnString, stream);
            else
                await PgRestore.RestoreAsync(target.ConnString, new PgRestoreOptions { ToolSelection = PgToolSelection.Newest }, stream);
            (await DumpHelpers.DumpAsync(server, target.Name)).ShouldBeSameScript(await DumpHelpers.DumpAsync(server, source.Name));
        }
    }

    /// <summary>
    /// Upgrade from each version to the latest
    /// </summary>
    [Theory]
    [MemberData(nameof(Servers))]
    public async Task RestoreToLatestServer(string address)
    {
        var server = TestServer.Get(address);
        await using var source = await server.CreateDatabaseAsync();
        await source.ExecuteAsync(Schema);
        foreach (var format in new[] { PgBackupFormat.Custom, PgBackupFormat.Plain })
        {
            using var stream = new MemoryStream();
            await PgBackup.BackupAsync(source.ConnString, new PgBackupOptions { Format = format, ToolSelection = PgToolSelection.PreferMatchingVersion }, stream);
            stream.Position = 0;

            await using var target = await TestServer.Latest.CreateDatabaseAsync();
            if (format == PgBackupFormat.Plain)
                await PsqlRestore.RestoreAsync(target.ConnString, stream);
            else
                await PgRestore.RestoreAsync(target.ConnString, new PgRestoreOptions { ExitOnError = true }, stream);
            (await target.QueryAsync<long>("SELECT sum(f) FROM v")).Should().Be(5150);
        }
    }

    [Fact]
    public async Task ExitOnErrorWithNewerTools()
    {
        var server = TestServer.Oldest;
        (await server.GetVersionAsync()).Major.Should().BeLessThan(17);
        await using var database = await server.CreateDatabaseAsync();
        foreach (var options in new[]
                 {
                     new PgRestoreOptions { ExitOnError = true, ToolSelection = PgToolSelection.Newest },
                     new PgRestoreOptions { SingleTransaction = true, ToolSelection = PgToolSelection.Newest },
                     new PgRestoreOptions { TransactionSize = 10, ToolSelection = PgToolSelection.Newest }
                 })
        {
            await FluentActions.Awaiting(() => PgRestore.RestoreAsync(
                    database.ConnString, options, Path.Combine(AppContext.BaseDirectory, "TestFiles", "Backup.bin")))
                .Should().ThrowAsync<NotSupportedException>().WithMessage("*Install the tools of version*");
        }
    }

    [Theory]
    [InlineData("pg_restore: error: could not execute query: ERROR:  unrecognized configuration parameter \"transaction_timeout\"\nCommand was: SET transaction_timeout = 0;\npg_restore: warning: errors ignored on restore: 1\n", true)]
    [InlineData("pg_restore: error: could not execute query: ERROR:  unrecognized configuration parameter \"transaction_timeout\"\r\nCommand was: SET transaction_timeout = 0;\r\npg_restore: warning: errors ignored on restore: 1\r\n", true)]
    [InlineData("pg_restore: error: could not execute query: ERROR:  unrecognized configuration parameter \"transaction_timeout\"\nCommand was: SET transaction_timeout = 0;\npg_restore: warning: errors ignored on restore: 2\n", false)]
    [InlineData("pg_restore: error: could not execute query: ERROR:  other\nCommand was: SELECT 1;\npg_restore: warning: errors ignored on restore: 1\n", false)]
    [InlineData("", false)]
    // Text of the backup that looks like the output of pg_restore
    [InlineData("pg_restore: error: could not execute query: ERROR:  other\nCommand was: SELECT '\npg_restore: warning: errors ignored on restore: 1\n: SET transaction_timeout = 0;\n';\npg_restore: warning: errors ignored on restore: 7\n", false)]
    public void UnsupportedSetting(string error, bool expected) => PgRestore.IsOnlyUnsupportedSetting(error).Should().Be(expected);
}
