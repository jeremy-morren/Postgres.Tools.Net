#if NETSTANDARD2_0

namespace Postgres.Tools.Net.Internal;

/// <summary>
/// Members that netstandard2.0 doesn't have, and that the Polyfill package doesn't include
/// </summary>
internal static class Polyfills
{
    public static Span<T> AsSpan<T>(this T[] array, Range range)
    {
        var (offset, length) = range.GetOffsetAndLength(array.Length);
        return array.AsSpan(offset, length);
    }

    public static Memory<T> AsMemory<T>(this T[] array, Range range)
    {
        var (offset, length) = range.GetOffsetAndLength(array.Length);
        return array.AsMemory(offset, length);
    }

    /// <summary>
    /// Npgsql doesn't have an asynchronous overload on any framework, but the base class does
    /// </summary>
    public static Task ChangeDatabaseAsync(this NpgsqlConnection connection, string database, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        connection.ChangeDatabase(database);
        return Task.CompletedTask;
    }
}

#endif
