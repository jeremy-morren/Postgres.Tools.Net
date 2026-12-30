#if NETSTANDARD2_0

using System.Runtime.CompilerServices;

namespace Postgres.Tools.Net.Internal;

/// <summary>
/// On this framework, the classes of Npgsql have <c>DisposeAsync</c>, but not <c>IAsyncDisposable</c>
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
