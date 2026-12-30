#if NET8_0_OR_GREATER
using System.Runtime.CompilerServices;
#endif
using Postgres.Tools.Net.Commands;
using Postgres.Tools.Net.Internal;
using Postgres.Tools.Net.Psql;

namespace Postgres.Tools.Net.Tests;

/// <summary>
/// The tools must authenticate with the password that the connection was authenticated with, for all ways to specify it
/// </summary>
public class PasswordTests
{
    private static readonly TestServer Server = TestServer.Latest;

    private static readonly string WithoutPassword =
        new NpgsqlConnectionStringBuilder(Server.GetConnString("postgres")) { Password = null, Pooling = false }.ConnectionString;

    /// <summary>
    /// After it is opened, the connection string doesn't have the password
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ConnectionString(bool open)
    {
        await using var connection = new NpgsqlConnection(Server.GetConnString("postgres"));
        await connection.OpenAsync();
        connection.ConnectionString.Should().NotContain("Password");
        if (!open)
            await connection.CloseAsync();
        await ShouldBackupAsync(connection);
    }

    [Fact]
    public async Task DataSource()
    {
        await using var dataSource = NpgsqlDataSource.Create(Server.GetConnString("postgres"));
        await using var connection = dataSource.CreateConnection();
        await ShouldBackupAsync(connection);
    }

    /// <summary>
    /// Tokens can expire, so the provider must be called for the tool too
    /// </summary>
    [Fact]
    public async Task PasswordProvider()
    {
        var count = 0;
        var builder = new NpgsqlDataSourceBuilder(WithoutPassword);
        builder.UsePasswordProvider(_ => Get(), (_, _) => new ValueTask<string>(Get()));
        await using var dataSource = builder.Build();
        await using var connection = await dataSource.OpenConnectionAsync();
        count.Should().Be(1);
        await ShouldBackupAsync(connection);
        count.Should().Be(2);
        return;

        string Get()
        {
            count++;
            return "postgres";
        }
    }

    [Fact]
    public async Task PeriodicPasswordProvider()
    {
        var builder = new NpgsqlDataSourceBuilder(WithoutPassword);
        builder.UsePeriodicPasswordProvider((_, _) => new ValueTask<string>("postgres"), TimeSpan.FromHours(1), TimeSpan.FromHours(1));
        await using var dataSource = builder.Build();
        await using var connection = dataSource.CreateConnection();
        await ShouldBackupAsync(connection);
    }

    [Fact]
    public async Task Passfile()
    {
        // This has priority, and is set on the Windows runners of GitHub
        const string variable = "PGPASSWORD";
        var previous = Environment.GetEnvironmentVariable(variable);
        Environment.SetEnvironmentVariable(variable, null);
        using var file = TempFile.Create("*:*:*:*:postgres\n");
        try
        {
            if (!OperatingSystem.IsWindows())
                ShortCmdRunner.Run("chmod", "600", file.Path);
            await using var connection = new NpgsqlConnection($"{WithoutPassword};Passfile={file.Path}");
            await ShouldBackupAsync(connection);
        }
        finally
        {
            Environment.SetEnvironmentVariable(variable, previous);
        }
    }

    [Fact]
    public async Task WrongPassword()
    {
        await using var connection = new NpgsqlConnection($"{WithoutPassword};Password=wrong");
        await FluentActions.Awaiting(() => ShouldBackupAsync(connection)).Should().ThrowAsync<PostgresException>();
    }

    [Fact]
    public async Task PasswordWithSpecialCharacters()
    {
        const string password = "a b;c'd\"e\\f=%PATH%$HOME日本";
        var user = $"br_{Guid.NewGuid():N}";
        await TestServer.ExecuteAsync(Server.MasterConnString, $"CREATE USER {user} PASSWORD '{password.Replace("'", "''")}'");
        try
        {
            var connString = new NpgsqlConnectionStringBuilder(WithoutPassword) { Username = user, Password = password }.ConnectionString;
            await using var connection = new NpgsqlConnection(connString);
            await ShouldBackupAsync(connection);
        }
        finally
        {
            await TestServer.ExecuteAsync(Server.MasterConnString, $"DROP USER {user}");
        }
    }

    private static async Task ShouldBackupAsync(NpgsqlConnection connection)
    {
        using var stream = new MemoryStream();
        await PgBackup.BackupAsync(connection, new PgBackupOptions { SchemaOnly = true }, stream);
        PgBackupFile.GetInfo(stream.ToArray()).IsText.Should().BeTrue();
        stream.Length.Should().BePositive();
    }

    /// <summary>
    /// If the internals of Npgsql change, there must be a clear error
    /// </summary>
    [Fact]
    public void ChangedInternals()
    {
#if NET8_0_OR_GREATER
        var changed = new Changed();
        Validate(() => NpgsqlPasswordResolver.Access(() => Missing(changed)), "Missing");
        Validate(() => NpgsqlPasswordResolver.Access(() => GetInferredUserName(changed)), "get_InferredUserName");
        Validate(() => NpgsqlPasswordResolver.Access(() => GetPasswordAsync(changed, "")), "GetPassword");
        Validate(() => NpgsqlPasswordResolver.Access(() => GetPassword(changed, false)), "GetPassword");
        NpgsqlPasswordResolver.Access(() => GetPassword(changed, "a")).Should().Be("a");
        // Not from accessing the member
        FluentActions.Invoking(() => NpgsqlPasswordResolver.Access<string>(() => throw new InvalidTimeZoneException())).Should().Throw<InvalidTimeZoneException>();
#else
        Validate(() => NpgsqlPasswordResolver.GetProperty(typeof(Changed), "Missing", typeof(string)), "Missing");
        Validate(() => NpgsqlPasswordResolver.GetProperty(typeof(Changed), "InferredUserName", typeof(string)), "InferredUserName");
        Validate(() => NpgsqlPasswordResolver.GetMethod(typeof(Changed), "GetPassword", typeof(ValueTask<string?>), [typeof(string)]), "GetPassword");
        Validate(() => NpgsqlPasswordResolver.GetMethod(typeof(Changed), "GetPassword", typeof(ValueTask<string?>), [typeof(bool)]), "GetPassword");
        NpgsqlPasswordResolver.GetMethod(typeof(Changed), "GetPassword", typeof(string), [typeof(string)]).Should().NotBeNull();
#endif
        return;

        static void Validate(Func<object> action, string member) =>
            action.Should().Throw<NotSupportedException>().WithMessage($"*different internal representation*{member}*");
    }

#if NET8_0_OR_GREATER
    [UnsafeAccessor(UnsafeAccessorKind.Method)]
    private static extern string Missing(Changed changed);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "get_InferredUserName")]
    private static extern string GetInferredUserName(Changed changed);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "GetPassword")]
    private static extern ValueTask<string?> GetPasswordAsync(Changed changed, string userName);

    [UnsafeAccessor(UnsafeAccessorKind.Method)]
    private static extern string GetPassword(Changed changed, bool userName);

    [UnsafeAccessor(UnsafeAccessorKind.Method)]
    private static extern string GetPassword(Changed changed, string userName);
#endif

    // ReSharper disable UnusedMember.Local
    private sealed class Changed
    {
        internal int InferredUserName => 0;

        private string GetPassword(string userName) => userName;
    }
}
