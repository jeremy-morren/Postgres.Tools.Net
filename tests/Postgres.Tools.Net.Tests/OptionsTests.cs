using System.Text.RegularExpressions;
using Postgres.Tools.Net.Commands;
using Postgres.Tools.Net.Psql;

namespace Postgres.Tools.Net.Tests;

/// <summary>
/// The options must have everything that the tools support
/// </summary>
public partial class OptionsTests(OptionsTests.Fixture fixture) : IClassFixture<OptionsTests.Fixture>
{
    /// <summary>
    /// Options that the properties don't have
    /// </summary>
    private static readonly string[] Excluded =
    [
        // From the connection
        "--host", "--port", "--username", "--password", "--no-password", "--dbname",
        "--help", "--version",
        // Other names of the same options
        "--large-objects", "--no-large-objects",
        // Only for servers before version 9.2. Removed in version 15
        "--no-synchronized-snapshots"
    ];

    /// <summary>
    /// If this fails after installing a new version of PostgreSQL, then add the options
    /// </summary>
    [Theory]
    [InlineData(PgBackup.ToolName)]
    [InlineData(PgRestore.ToolName)]
    public void AllOptionsOfToolsShouldExist(string tool)
    {
        var names = tool == PgBackup.ToolName ? PgBackup.OptionNames : PgRestore.OptionNames;
        var supported = new HashSet<string>();
        foreach (var path in PgToolFinder.FindPgTool(tool))
        {
            var options = OptionRegex().Matches(ShortCmdRunner.Run(path, "--help")).Select(m => m.Groups[1].Value).ToList();
            options.Should().HaveCountGreaterThan(40);
            options.Except(names.Values).Except(Excluded).Should().BeEmpty("the options should have everything that {0} supports", path);
            supported.UnionWith(options);
        }
        names.Values.Except(supported).Should().BeEmpty("{0} should support these", tool);
        names.Values.Should().OnlyHaveUniqueItems();
    }

    [GeneratedRegex(@"^ +(?:-., )?(--[a-z-]+)", RegexOptions.Multiline)]
    private static partial Regex OptionRegex();

    /// <summary>
    /// Other options that are required
    /// </summary>
    private static readonly Dictionary<string, Action<PgBackupOptions>> BackupRequirements = new()
    {
        [nameof(PgBackupOptions.Jobs)] = o => o.Format = PgBackupFormat.Directory,
        [nameof(PgBackupOptions.DisableTriggers)] = o => o.DataOnly = true,
        [nameof(PgBackupOptions.UseIfExists)] = o => o.Clean = true,
        [nameof(PgBackupOptions.RestrictKey)] = o => o.Format = PgBackupFormat.Plain,
        [nameof(PgBackupOptions.OnConflictDoNothing)] = o => o.Inserts = true
    };

    private static readonly Dictionary<string, Action<PgRestoreOptions>> RestoreRequirements = new()
    {
        [nameof(PgRestoreOptions.DisableTriggers)] = o => o.DataOnly = true,
        [nameof(PgRestoreOptions.IfExists)] = o => o.Clean = true,
        // This connects to the database that the backup is from, so don't add data to it
        [nameof(PgRestoreOptions.Create)] = o => o.SchemaOnly = true
    };

    public static TheoryData<string> BackupOptions => new(PgBackup.OptionNames.Keys.Except([nameof(PgBackupOptions.FileName)]));

    public static TheoryData<string> RestoreOptions => new(PgRestore.OptionNames.Keys);

    /// <summary>
    /// Executes the latest version of the tool with each option
    /// </summary>
    [Theory]
    [MemberData(nameof(BackupOptions))]
    public async Task BackupOption(string name)
    {
        var options = new PgBackupOptions { Format = PgBackupFormat.Custom, InstallLocation = fixture.InstallLocation };
        BackupRequirements.GetValueOrDefault(name)?.Invoke(options);
        object? value = name switch
        {
            nameof(PgBackupOptions.Format) => PgBackupFormat.Plain,
            nameof(PgBackupOptions.Encoding) => "LATIN1",
            nameof(PgBackupOptions.Compression) => "gzip:1",
            nameof(PgBackupOptions.Snapshot) => fixture.Snapshot,
            nameof(PgBackupOptions.SyncMethod) => PgSyncMethod.Fsync,
            nameof(PgBackupOptions.ExtraFloatDigits) => -15,
            _ => null
        };
        SetValue(options, name, value);

        var path = fixture.GetPath();
        if (options.Format == PgBackupFormat.Directory || name == nameof(PgBackupOptions.SyncMethod))
        {
            options.FileName = path;
            await PgBackup.BackupAsync(fixture.Source.ConnString, options);
        }
        else
        {
            using var stream = new MemoryStream();
            await PgBackup.BackupAsync(fixture.Source.ConnString, options, stream);
            stream.Length.Should().BePositive();
        }
    }

    [Theory]
    [MemberData(nameof(RestoreOptions))]
    public async Task RestoreOption(string name)
    {
        await using var target = await TestServer.Latest.CreateDatabaseAsync();
        var options = new PgRestoreOptions { InstallLocation = fixture.InstallLocation };
        RestoreRequirements.GetValueOrDefault(name)?.Invoke(options);
        if (name == nameof(PgRestoreOptions.RestrictKey))
            options.FileName = fixture.GetPath();
        if (options.DataOnly || name == nameof(PgRestoreOptions.DataOnly))
            await target.ExecuteAsync(Fixture.Schema);
        object? value = name switch
        {
            nameof(PgRestoreOptions.Database) => target.Name,
            nameof(PgRestoreOptions.Format) => PgBackupFormat.Custom,
            nameof(PgRestoreOptions.Indexes) => new[] { "a_name_idx" },
            nameof(PgRestoreOptions.Functions) => new[] { "f(integer)" },
            nameof(PgRestoreOptions.Triggers) => new[] { "t" },
            nameof(PgRestoreOptions.Sections) => new[] { PgBackupSection.PreData },
            nameof(PgRestoreOptions.UseList) => fixture.ListPath,
            nameof(PgRestoreOptions.FileName) => fixture.GetPath(),
            _ => null
        };
        SetValue(options, name, value);
        // Objects that aren't restored can be required by others, and the database of the backup already exists
        options.ExitOnError = false;
        try
        {
            await PgRestore.RestoreAsync(target.ConnString, options, fixture.BackupPath);
        }
        catch (PgToolCommandFailedException e) when (e.StdError?.Contains("errors ignored on restore") == true)
        {
            // The option was accepted
        }
    }

    private void SetValue(object options, string name, object? value)
    {
        var property = options.GetType().GetProperty(name)!;
        var type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
        value ??= name switch
        {
            "Role" or "Superuser" => "postgres",
            "Filter" => fixture.FilterPath,
            "RestrictKey" => "key",
            "IncludeForeignData" => new[] { "server" },
            "Extensions" or "ExcludeExtensions" => new[] { "plpgsql" },
            "Schemas" => new[] { "public" },
            "ExcludeSchemas" => new[] { "s" },
            _ when type == typeof(bool) => true,
            _ when type == typeof(int) => 2,
            _ when type == typeof(TimeSpan) => TimeSpan.FromSeconds(10),
            _ when type == typeof(IReadOnlyList<string>) => new[] { "a", "c" },
            _ when type == typeof(IReadOnlyList<PgBackupSection>) => new[] { PgBackupSection.PreData, PgBackupSection.Data, PgBackupSection.PostData },
            _ => throw new InvalidOperationException($"The test has no value for {name}")
        };
        property.SetValue(options, value);
    }

    [Fact]
    public void Arguments()
    {
        CommandHelpers.GetArgs(
                new PgBackupOptions
                {
                    Tables = ["a", "b c"],
                    Sections = [PgBackupSection.PreData, PgBackupSection.PostData],
                    SyncMethod = PgSyncMethod.SyncFs,
                    LockWaitTimeout = TimeSpan.FromSeconds(1.5),
                    ExtraFloatDigits = -1,
                    NoComments = true
                },
                PgBackup.OptionNames)
            .Should().BeEquivalentTo(
                "--table=a", "--table=b c", "--section=pre-data", "--section=post-data", "--sync-method=syncfs",
                "--lock-wait-timeout=1500", "--extra-float-digits=-1", "--no-comments");
        CommandHelpers.GetArgs(new PgBackupOptions(), PgBackup.OptionNames).Should().BeEmpty();
        CommandHelpers.GetArgs(new PgRestoreOptions(), PgRestore.OptionNames).Should().BeEmpty();
    }

    [Fact]
    public async Task MultipleTables()
    {
        await using var target = await TestServer.Latest.CreateDatabaseAsync();
        await PgRestore.RestoreAsync(target.ConnString, new PgRestoreOptions { Tables = ["a", "c"] }, fixture.BackupPath);
        (await target.QueryAsync<string>("SELECT string_agg(relname, ',' ORDER BY relname) FROM pg_class WHERE relkind = 'r' AND relnamespace = 'public'::regnamespace"))
            .Should().Be("a,c");
    }

    /// <summary>
    /// The sections can be restored separately, e.g. to load data before creating indexes
    /// </summary>
    [Fact]
    public async Task Sections()
    {
        await using var target = await TestServer.Latest.CreateDatabaseAsync();
        const string indexes = "SELECT count(*) FROM pg_indexes WHERE schemaname = 'public'";
        await RestoreAsync(PgBackupSection.PreData, PgBackupSection.Data);
        (await target.QueryAsync<long>(indexes)).Should().Be(0);
        (await target.QueryAsync<long>("SELECT count(*) FROM a")).Should().Be(2);
        await RestoreAsync(PgBackupSection.PostData);
        (await target.QueryAsync<long>(indexes)).Should().Be(await fixture.Source.QueryAsync<long>(indexes));

        Task RestoreAsync(params PgBackupSection[] sections) =>
            PgRestore.RestoreAsync(target.ConnString, new PgRestoreOptions { Sections = sections, ExitOnError = true }, fixture.BackupPath);
    }

    [Fact]
    public async Task EditList()
    {
        var list = await PgRestore.RestoreAsync(TestServer.Latest.MasterConnString, new PgRestoreOptions { List = true }, fixture.BackupPath);
        list.Should().Contain("TABLE public c ").And.Contain("TABLE DATA public c ");
        var path = fixture.GetPath();
        await File.WriteAllLinesAsync(path, list.Split('\n').Where(l => !l.Contains(" public c")));

        await using var target = await TestServer.Latest.CreateDatabaseAsync();
        await PgRestore.RestoreAsync(target.ConnString, new PgRestoreOptions { UseList = path, ExitOnError = true }, fixture.BackupPath);
        (await target.QueryAsync<bool>("SELECT to_regclass('a') IS NOT NULL AND to_regclass('c') IS NULL")).Should().BeTrue();
    }

    /// <summary>
    /// Converts an archive to a script
    /// </summary>
    [Fact]
    public async Task WriteScript()
    {
        var path = fixture.GetPath();
        await PgRestore.RestoreAsync(TestServer.Latest.MasterConnString, new PgRestoreOptions { FileName = path }, fixture.BackupPath);
        (await PgBackupFile.GetInfoAsync(path)).IsText.Should().BeTrue();

        await using var target = await TestServer.Latest.CreateDatabaseAsync();
        await PsqlRestore.RestoreAsync(target.ConnString, path);
        (await DumpHelpers.DumpAsync(TestServer.Latest, target.Name))
            .ShouldBeSameScript(await DumpHelpers.DumpAsync(TestServer.Latest, fixture.Source.Name));
    }

    public sealed class Fixture : IAsyncLifetime
    {
        public const string Schema =
            """
            CREATE TABLE a (id integer PRIMARY KEY, name text);
            CREATE INDEX ON a (name);
            CREATE TABLE b (id integer REFERENCES a);
            CREATE TABLE c (id serial PRIMARY KEY);
            CREATE FUNCTION f(integer) RETURNS integer LANGUAGE sql AS 'SELECT $1';
            CREATE TRIGGER t BEFORE UPDATE ON a FOR EACH ROW EXECUTE FUNCTION suppress_redundant_updates_trigger();
            CREATE SCHEMA s;
            CREATE TABLE s.d (id integer);
            """;

        private readonly string _directory = Directory.CreateTempSubdirectory("br_").FullName;
        private NpgsqlConnection _connection = null!;

        public TestDatabase Source { get; private set; } = null!;

        public string InstallLocation { get; private set; } = null!;

        public string Snapshot { get; private set; } = null!;

        public string BackupPath { get; private set; } = null!;

        public string ListPath { get; private set; } = null!;

        public string FilterPath { get; private set; } = null!;

        public string GetPath() => Path.Combine(_directory, Guid.NewGuid().ToString("N"));

        public async Task InitializeAsync()
        {
            InstallLocation = Path.GetDirectoryName(
                PgToolFinder.FindPgTool(PgBackup.ToolName, await TestServer.Latest.GetVersionAsync()))!;
            Source = await TestServer.Latest.CreateDatabaseAsync();
            await Source.ExecuteAsync(
                Schema + "INSERT INTO a VALUES (1, 'x'), (2, 'y'); INSERT INTO b VALUES (1); INSERT INTO c DEFAULT VALUES; " +
                "CREATE FOREIGN DATA WRAPPER wrapper; CREATE SERVER server FOREIGN DATA WRAPPER wrapper;");

            BackupPath = GetPath();
            await PgBackup.BackupAsync(Source.ConnString, new PgBackupOptions { Format = PgBackupFormat.Custom, FileName = BackupPath });
            ListPath = GetPath();
            await File.WriteAllTextAsync(
                ListPath, await PgRestore.RestoreAsync(Source.ConnString, new PgRestoreOptions { List = true }, BackupPath));
            FilterPath = GetPath();
            await File.WriteAllTextAsync(FilterPath, "exclude schema s\n");

            _connection = new NpgsqlConnection(Source.ConnString);
            await _connection.OpenAsync();
            await using var command = new NpgsqlCommand("BEGIN ISOLATION LEVEL REPEATABLE READ; SELECT pg_export_snapshot()", _connection);
            Snapshot = (string)(await command.ExecuteScalarAsync())!;
        }

        public async Task DisposeAsync()
        {
            await _connection.DisposeAsync();
            await Source.DisposeAsync();
            Directory.Delete(_directory, true);
        }
    }
}
