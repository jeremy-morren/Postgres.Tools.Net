using System.Text;
using Postgres.Tools.Net.Commands;

namespace Postgres.Tools.Net.Tests;

/// <summary>
/// Tests with the tools that are installed on this computer
/// </summary>
public class ToolTests
{
    public static TheoryData<string> Servers => TestServer.All;

    [Theory]
    [InlineData("psql")]
    [InlineData("pg_restore")]
    [InlineData("pg_dump")]
    public void FindInstalled(string tool)
    {
        var tools = PgToolFinder.FindPgTool(tool);
        tools.Should().NotBeEmpty();
        Assert.All(tools, path =>
        {
            File.Exists(path).Should().BeTrue();
            var version = PgToolFinder.GetToolVersion(path);
            PgToolFinder.GetToolVersion(PgToolFinder.FindPgTool(tool, version)).Major.Should().Be(version.Major);

            var directory = Path.GetDirectoryName(path)!;
            PgToolFinder.FindPgTool(tool, directory).Should().Equal(path);
        });
    }

    [Theory]
    [MemberData(nameof(Servers))]
    public async Task SelectedVersion(string address)
    {
        var server = TestServer.Get(address);
        var version = await server.GetVersionAsync();
        var installed = PgToolFinder.FindPgTool(PgBackup.ToolName).Select(f => PgToolFinder.GetToolVersion(f).Major).ToList();
        await using var database = await server.CreateDatabaseAsync();

        if (installed.Contains(version.Major))
            (await BackupAsync(new PgBackupOptions())).Should().Be(version.Major);
        else
            await FluentActions.Awaiting(() => BackupAsync(new PgBackupOptions())).Should().ThrowAsync<PgToolNotFoundException>();
        (await BackupAsync(new PgBackupOptions { ToolSelection = PgToolSelection.PreferMatchingVersion }))
            .Should().Be(installed.Where(v => v >= version.Major).Min());
        (await BackupAsync(new PgBackupOptions { ToolSelection = PgToolSelection.Newest })).Should().Be(installed.Max());
        return;

        async Task<int> BackupAsync(PgBackupOptions options)
        {
            options.Format = PgBackupFormat.Custom;
            using var stream = new MemoryStream();
            await PgBackup.BackupAsync(database.ConnString, options, stream);
            return PgBackupFile.GetInfo(stream.ToArray()).ToolVersion!.Major;
        }
    }

    /// <summary>
    /// A backup from the newest tools can be restored to an older server. A matching pg_restore may not be able to read it
    /// </summary>
    [Theory]
    [MemberData(nameof(Servers))]
    public async Task RestoreBackupOfNewerTool(string address)
    {
        var server = TestServer.Get(address);
        await using var source = await server.CreateDatabaseAsync();
        await source.ExecuteAsync("CREATE TABLE a (id integer); INSERT INTO a VALUES (1)");
        var path = Path.Combine(Path.GetTempPath(), $"br_{Guid.NewGuid():N}");
        try
        {
            await PgBackup.BackupAsync(
                source.ConnString,
                new PgBackupOptions { Format = PgBackupFormat.Custom, ToolSelection = PgToolSelection.Newest, FileName = path });
            foreach (var selection in new[] { PgToolSelection.PreferMatchingVersion, PgToolSelection.Newest })
            {
                await using var target = await server.CreateDatabaseAsync();
                await PgRestore.RestoreAsync(target.ConnString, new PgRestoreOptions { ToolSelection = selection }, path);
                (await target.QueryAsync<long>("SELECT count(*) FROM a")).Should().Be(1);
            }
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task InstallLocationWithoutTools()
    {
        var directory = Directory.CreateTempSubdirectory().FullName;
        var file = Path.Combine(directory, "file");
        await File.WriteAllTextAsync(file, "PGDMP");
        try
        {
            await FluentActions.Awaiting(() => PgBackup.BackupAsync(
                    TestServer.Latest.MasterConnString, new PgBackupOptions { InstallLocation = directory }, "postgres", new MemoryStream()))
                .Should().ThrowAsync<PgToolNotFoundException>().WithMessage($"*Searched: {directory}*");
            await FluentActions.Awaiting(() => PgRestore.RestoreAsync(
                    TestServer.Latest.MasterConnString, new PgRestoreOptions { InstallLocation = directory, Database = "postgres" }, file))
                .Should().ThrowAsync<PgToolNotFoundException>().WithMessage($"*Searched: {directory}*");
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [Theory]
    [InlineData("pg_restore (PostgreSQL) 16.6 (Debian 16.6-1.pgdg120+1)", "16.6")]
    [InlineData("psql (PostgreSQL) 15.2.6", "15.2.6")]
    [InlineData("pg_dump (PostgreSQL) 19beta1", "19.0")]
    [InlineData("pg_dump (PostgreSQL) 19devel", "19.0")]
    public void ParseVersion(string output, string expected) =>
        PgToolFinder.ParseVersion(PgToolFinder.PgToolVersionRegex.Match(output).Value).Should().Be(Version.Parse(expected));

    [Theory]
    [InlineData("simple", "simple")]
    [InlineData("a b", "a b")]
    [InlineData("a=b", "dbname='a=b'")]
    [InlineData(@"it's=\", @"dbname='it\'s=\\'")]
    [InlineData("postgres://host", "dbname='postgres://host'")]
    public void DatabaseArgument(string name, string expected) => CommandHelpers.GetDatabaseArg(name).Should().Be(expected);
}
