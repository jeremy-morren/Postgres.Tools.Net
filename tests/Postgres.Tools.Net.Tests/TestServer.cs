using System.Collections.Concurrent;
using Postgres.Tools.Net.Commands;
using Postgres.Tools.Net.Internal;
using Postgres.Tools.Net.Psql;

namespace Postgres.Tools.Net.Tests;

/// <summary>
/// A server to test with. There is one for each version of PostgreSQL
/// </summary>
/// <remarks>
/// Start them with <c>docker</c> (see <c>Dockerfile</c>), or specify others in <c>PG_TEST_SERVERS</c>.
/// </remarks>
public sealed class TestServer
{
    private const string Variable = "PG_TEST_SERVERS";

    private static readonly string[] Addresses =
        (Environment.GetEnvironmentVariable(Variable) is { Length: > 0 } servers
            ? servers
            : "localhost:5414,localhost:5415,localhost:5416,localhost:5417,localhost:5418")
        .Split([','], StringSplitOptions.RemoveEmptyEntries);

    private static readonly ConcurrentDictionary<string, TestServer> Servers = new();

    private readonly Lazy<Task<string>> _seed;

    private TestServer(string address)
    {
        var parts = address.Split(':');
        MasterConnString =
            $"Host={parts[0]};Port={parts[1]};Username=postgres;Password=postgres;Command Timeout=0;Timeout=60;Maximum Pool Size=20;Include Error Detail=true";
#if NETCOREAPP2_2

        // Processes started while a connection is open can break it, see SocketHelpers
        if (OperatingSystem.IsWindows())
            MasterConnString += ";Pooling=false";

#endif
        _seed = new Lazy<Task<string>>(CreateSeedAsync);
    }

    /// <summary>
    /// Addresses of all servers, for theories
    /// </summary>
    public static TheoryData<string> All => new(Addresses);

    public static TestServer Get(string address) => Servers.GetOrAdd(address, a => new TestServer(a));

    /// <summary>
    /// The server with the latest version, for tests that don't depend on it
    /// </summary>
    public static TestServer Latest => Get(Addresses[^1]);

    public static TestServer Oldest => Get(Addresses[0]);

    /// <summary>
    /// Connection string to the default database
    /// </summary>
    public string MasterConnString { get; }

    public string GetConnString(string database) => $"{MasterConnString};Database={database}";

    public async Task<Version> GetVersionAsync() => (await GetConnectionInfoAsync()).ServerVersion;

    internal async Task<PgConnectionInfo> GetConnectionInfoAsync()
    {
        await using var connection = new NpgsqlConnection(MasterConnString);
        return await PgConnectionInfo.GetAsync(connection, default);
    }

    /// <summary>
    /// Gets the name of a database that has all features. Tests must not change it
    /// </summary>
    public Task<string> GetSeedDatabaseAsync() => _seed.Value;

    /// <summary>
    /// Creates an empty database, that is dropped when disposed
    /// </summary>
    /// <param name="settings">Settings of the database, e.g. the encoding</param>
    public async Task<TestDatabase> CreateDatabaseAsync(string settings = "")
    {
        var name = $"br_{Guid.NewGuid():N}";
        await CreateNamedDatabaseAsync(name, settings);
        return new TestDatabase(this, name);
    }

    public Task CreateNamedDatabaseAsync(string name, string settings = "") =>
        // Background workers can be connected to template1
        ExecuteAsync(MasterConnString, $"CREATE DATABASE \"{name.Replace("\"", "\"\"")}\" TEMPLATE template0 {settings}");

    public Task DropDatabaseAsync(string name) =>
        ExecuteAsync(MasterConnString, $"DROP DATABASE IF EXISTS \"{name.Replace("\"", "\"\"")}\" WITH (FORCE)");

    private async Task<string> CreateSeedAsync()
    {
        // Other test processes can use the same server
        var name = $"br_seed_{DatabaseNameHelpers.FrameworkName}_{Environment.ProcessId}";
        AppDomain.CurrentDomain.ProcessExit += (_, _) => DropDatabaseAsync(name).Wait(TimeSpan.FromSeconds(10));
        await CreateNamedDatabaseAsync(name);
        await SeedAsync(name);
        return name;
    }

    public static string SeedDirectory { get; } = Path.Combine(AppContext.BaseDirectory, "Seed");

    /// <summary>
    /// Creates the objects of the seed database, with <see cref="PsqlRestore"/>
    /// </summary>
    public Task SeedAsync(string database) =>
        PsqlRestore.RestoreAsync(
            $"{GetConnString(database)};Pooling=false",
            Path.Combine(SeedDirectory, "seed.sql"),
            new PsqlRestoreOptions { Handler = new IncludeHandler(SeedDirectory) });

    /// <summary>
    /// Executes a script with the real <c>psql</c>
    /// </summary>
    public async Task<string> ExecutePsqlAsync(string database, params string[] args)
    {
        var connection = await GetConnectionInfoAsync();
        var psql = PgToolFinder.FindPgTool("psql", connection.ServerVersion, selection: PgToolSelection.PreferMatchingVersion);
        return await LongCmdRunner.RunAsync(
            psql,
            ["--no-psqlrc", "--quiet", "--set=ON_ERROR_STOP=1", $"--dbname={CommandHelpers.GetDatabaseArg(database)}", .. args],
            connection.GetEnvVariables(),
            null,
            default);
    }

    public static async Task ExecuteAsync(string connString, string sql)
    {
        await using var connection = new NpgsqlConnection(connString);
        await connection.OpenAsync();
        using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    public static async Task<T> QueryAsync<T>(string connString, string sql)
    {
        await using var connection = new NpgsqlConnection(connString);
        await connection.OpenAsync();
        using var command = new NpgsqlCommand(sql, connection);
        return (T)(await command.ExecuteScalarAsync())!;
    }

    /// <summary>
    /// A handler that supports <c>\i</c> and <c>\ir</c>
    /// </summary>
    public sealed class IncludeHandler(string directory) : PsqlCommandHandler
    {
        protected override Task<Stream> OpenIncludeAsync(PsqlSession session, string fileName, bool isRelative, CancellationToken cancellationToken) =>
            Task.FromResult<Stream>(File.OpenRead(Path.Combine(directory, fileName)));
    }
}

/// <summary>
/// A temporary database
/// </summary>
public sealed class TestDatabase(TestServer server, string name) : IAsyncDisposable
{
    public string Name => name;

    public string ConnString { get; } = $"{server.GetConnString(name)};Pooling=false";

    public Task ExecuteAsync(string sql) => TestServer.ExecuteAsync(ConnString, sql);

    public Task<T> QueryAsync<T>(string sql) => TestServer.QueryAsync<T>(ConnString, sql);

    public async ValueTask DisposeAsync() => await server.DropDatabaseAsync(name);
}
