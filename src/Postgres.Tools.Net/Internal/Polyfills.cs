#if !NET
using System.Runtime.CompilerServices;

namespace Postgres.Tools.Net.Internal;

/// <summary>
/// Members that netstandard2.0 doesn't have, and that the Polyfill package doesn't include
/// </summary>
internal static class Polyfills
{
    extension(ArgumentNullException)
    {
        public static void ThrowIfNull(object? argument, [CallerArgumentExpression(nameof(argument))] string? paramName = null)
        {
            if (argument is null)
                throw new ArgumentNullException(paramName);
        }
    }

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

/// <summary>
/// On this framework, classes of Npgsql have <c>DisposeAsync</c>, but not <c>IAsyncDisposable</c>
/// </summary>
internal static class NpgsqlDisposeExtensions
{
    public static ConfiguredDisposable ConfigureAwait(this NpgsqlConnection value, bool continueOnCapturedContext) =>
        new(value.DisposeAsync, continueOnCapturedContext);

    public static ConfiguredDisposable ConfigureAwait(this NpgsqlDataReader value, bool continueOnCapturedContext) =>
        new(value.DisposeAsync, continueOnCapturedContext);

    public readonly struct ConfiguredDisposable(Func<ValueTask> dispose, bool continueOnCapturedContext)
    {
        public ConfiguredValueTaskAwaitable DisposeAsync() => dispose().ConfigureAwait(continueOnCapturedContext);
    }
}

#endif
