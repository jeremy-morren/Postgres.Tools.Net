#pragma warning disable NPG9001 // The connector is experimental. It can change, which is checked

#if NET8_0_OR_GREATER
using System.Runtime.CompilerServices;
using Npgsql.Internal;
#else
using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;
#endif

namespace Postgres.Tools.Net.Internal;

/// <summary>
/// Gets the credentials that Npgsql authenticates a connection with, to authenticate the PostgreSQL tools in the same way
/// </summary>
/// <remarks>
/// <para>
/// Npgsql has no public API for this: <see cref="NpgsqlConnection.ConnectionString"/> doesn't have the password after the connection is opened
/// (unless <c>Persist Security Info</c> is set), and never has one that isn't from the connection string.
/// </para>
/// <para>
/// This calls the method that Npgsql itself uses when it authenticates (<c>NpgsqlConnector.GetPassword</c>). It supports all sources:
/// the connection string, password providers of the data source, <c>ProvidePasswordCallback</c>, <c>PGPASSWORD</c>, and passfiles.
/// A password provider is called again, so that a token which expires is current.
/// </para>
/// <para>
/// The members are internal, but are the same in Npgsql 8 to 11. If they change, this throws rather than using the wrong password.
/// </para>
/// </remarks>
internal static class NpgsqlPasswordResolver
{
#if NET8_0_OR_GREATER
    /// <summary>
    /// Gets the credentials of an open connection
    /// </summary>
    /// <returns>The user, and the password or <c>null</c> if there isn't one (e.g. for <c>trust</c> or certificate authentication)</returns>
    public static async Task<(string UserName, string? Password)> GetCredentialsAsync(NpgsqlConnection connection, CancellationToken ct)
    {
        var (userName, password) = Access(() => StartGetCredentials(connection, ct));
        return (userName, await password.ConfigureAwait(false));
    }

    /// <summary>
    /// Calls the internal members. Exceptions of the password provider are in the task, and not thrown by this
    /// </summary>
    private static (string UserName, ValueTask<string?> Password) StartGetCredentials(NpgsqlConnection connection, CancellationToken ct)
    {
        var connector = GetConnector(connection);
        var userName = GetInferredUserName(connector);
        return (userName, GetPassword(connector, userName, true, ct));
    }

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "get_Connector")]
    private static extern NpgsqlConnector GetConnector(NpgsqlConnection connection);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "get_InferredUserName")]
    private static extern string GetInferredUserName(NpgsqlConnector connector);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "GetPassword")]
    private static extern ValueTask<string?> GetPassword(NpgsqlConnector connector, string userName, bool async, CancellationToken cancellationToken);

    /// <summary>
    /// Accesses internal members. The runtime only checks that they exist, with the same signature, when they are called
    /// </summary>
    internal static T Access<T>(Func<T> access)
    {
        try
        {
            return access();
        }
        catch (Exception e) when (e is MissingMemberException or TypeLoadException)
        {
            throw Changed(e.Message, e);
        }
    }
#else
    // UnsafeAccessor requires .NET 8

    private delegate ValueTask<string?> GetPasswordDelegate(NpgsqlConnection connection, CancellationToken cancellationToken);

    private sealed record Accessors(Func<NpgsqlConnection, string> GetUserName, GetPasswordDelegate GetPassword);

    // Lazy also caches the exception
    private static readonly Lazy<Accessors> Instance = new(Compile);

    /// <summary>
    /// Gets the credentials of an open connection
    /// </summary>
    /// <returns>The user, and the password or <c>null</c> if there isn't one (e.g. for <c>trust</c> or certificate authentication)</returns>
    public static async Task<(string UserName, string? Password)> GetCredentialsAsync(NpgsqlConnection connection, CancellationToken ct)
    {
        var accessors = Instance.Value;
        return (accessors.GetUserName(connection), await accessors.GetPassword(connection, ct).ConfigureAwait(false));
    }

    /// <summary>
    /// Compiles these, which are as fast as calling the members directly:
    /// <code>
    /// connection => connection.Connector.InferredUserName
    /// (connection, ct) => connection.Connector.GetPassword(connection.Connector.InferredUserName, true, ct)
    /// </code>
    /// </summary>
    /// <remarks>
    /// The types are constants, so that trimming (such as for native AOT) keeps these members
    /// </remarks>
    private static Accessors Compile()
    {
        var connectorType = Type.GetType("Npgsql.Internal.NpgsqlConnector, Npgsql") ?? throw Changed(typeof(NpgsqlConnection), "Connector");

        var connection = Expression.Parameter(typeof(NpgsqlConnection), "connection");
        var ct = Expression.Parameter(typeof(CancellationToken), "cancellationToken");

        var connector = Expression.Property(connection, GetProperty(typeof(NpgsqlConnection), "Connector", connectorType));
        var userName = Expression.Property(connector, GetProperty(connectorType, "InferredUserName", typeof(string)));
        var getPassword = GetMethod(
            connectorType, "GetPassword", typeof(ValueTask<string?>), [typeof(string), typeof(bool), typeof(CancellationToken)]);

        return new Accessors(
            Expression.Lambda<Func<NpgsqlConnection, string>>(userName, connection).Compile(),
            Expression.Lambda<GetPasswordDelegate>(
                Expression.Call(connector, getPassword, userName, Expression.Constant(true), ct), connection, ct).Compile());
    }

    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    internal static PropertyInfo GetProperty(
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties | DynamicallyAccessedMemberTypes.NonPublicProperties)] Type type,
        string name,
        Type propertyType) =>
        type.GetProperty(name, Flags) is { GetMethod: not null } property && property.PropertyType == propertyType
            ? property
            : throw Changed(type, name);

    internal static MethodInfo GetMethod(
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicMethods | DynamicallyAccessedMemberTypes.NonPublicMethods)] Type type,
        string name,
        Type returnType,
        Type[] parameters) =>
        type.GetMethod(name, Flags, null, parameters, null) is { } method && method.ReturnType == returnType
            ? method
            : throw Changed(type, name);

    private static NotSupportedException Changed(Type type, string member) =>
        Changed($"{type.FullName}.{member} was not found, or has a different signature");
#endif

    private static NotSupportedException Changed(string message, Exception? innerException = null) => new(
        $"The password of the connection can't be read, because this version of Npgsql ({typeof(NpgsqlConnection).Assembly.GetName().Version}) " +
        $"has a different internal representation: {message.TrimEnd('.')}. " +
        "Use a version of Npgsql that is supported (8 to 11), or a newer version of Postgres.Tools.Net", innerException);
}
