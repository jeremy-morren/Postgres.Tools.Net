#if !NET10_0_OR_GREATER
using System.Reflection;
#endif

namespace Postgres.Tools.Net.Internal;

/// <summary>
/// Starts <c>COPY</c> with text
/// </summary>
internal static class NpgsqlCopy
{
    /// <summary>
    /// Starts <c>COPY FROM STDIN</c>. Bytes can be written to the <see cref="StreamWriter.BaseStream"/>
    /// </summary>
    public static async Task<NpgsqlCopyTextWriter> BeginTextImportAsync(
        NpgsqlConnection connection, string statement, int timeout, CancellationToken ct)
    {
        var writer = await WithTimeoutAsync(t => BeginImportAsync(connection, statement, t), timeout, ct).ConfigureAwait(false);
        SetTimeout(writer.BaseStream, timeout);
        return writer;
    }

    /// <summary>
    /// Starts <c>COPY TO STDOUT</c>
    /// </summary>
    public static async Task<NpgsqlCopyTextReader> BeginTextExportAsync(
        NpgsqlConnection connection, string statement, int timeout, CancellationToken ct)
    {
        var reader = await WithTimeoutAsync(t => BeginExportAsync(connection, statement, t), timeout, ct).ConfigureAwait(false);
        SetTimeout(reader.BaseStream, timeout);
        return reader;
    }

    /// <summary>
    /// Both are used in both directions: completing an import waits for the response of the server
    /// </summary>
    private static void SetTimeout(Stream stream, int timeout)
    {
        stream.ReadTimeout = timeout * 1000;
        stream.WriteTimeout = timeout * 1000;
    }

    private static async Task<T> WithTimeoutAsync<T>(Func<CancellationToken, Task<T>> begin, int timeout, CancellationToken ct)
    {
        // Npgsql has no timeout for this, but the server can send the first response much later, with the first rows
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        if (timeout > 0)
            cts.CancelAfter(TimeSpan.FromSeconds(timeout));
        try
        {
            return await begin(cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new NpgsqlException("Exception while reading from stream", new TimeoutException("Timeout during COPY"));
        }
    }

#if NET10_0_OR_GREATER
    private static Task<NpgsqlCopyTextWriter> BeginImportAsync(NpgsqlConnection connection, string statement, CancellationToken ct) =>
        connection.BeginTextImportAsync(statement, ct);

    private static Task<NpgsqlCopyTextReader> BeginExportAsync(NpgsqlConnection connection, string statement, CancellationToken ct) =>
        connection.BeginTextExportAsync(statement, ct);
#else
    // Npgsql 10 changed what these methods return, e.g. from Task<TextWriter> to Task<NpgsqlCopyTextWriter>. A compiled call only finds
    // a method with the same return type. This build is compiled with Npgsql 8, but .NET 8 and 9 apps can use Npgsql 10, where a direct call
    // would throw a MissingMethodException. So the methods are found when the app runs, as a delegate that supports both return types

    private delegate Task BeginDelegate(NpgsqlConnection connection, string statement, CancellationToken cancellationToken);

    private static readonly Type[] Parameters = [typeof(string), typeof(CancellationToken)];

    private static readonly BeginDelegate BeginImport = CreateDelegate(
        typeof(NpgsqlConnection).GetMethod(nameof(NpgsqlConnection.BeginTextImportAsync), Parameters));

    private static readonly BeginDelegate BeginExport = CreateDelegate(
        typeof(NpgsqlConnection).GetMethod(nameof(NpgsqlConnection.BeginTextExportAsync), Parameters));

    private static BeginDelegate CreateDelegate(MethodInfo? method) =>
        (BeginDelegate?)method?.CreateDelegate(typeof(BeginDelegate))
        ?? throw new NotSupportedException("This version of Npgsql doesn't have the methods for COPY with text");

    private static async Task<NpgsqlCopyTextWriter> BeginImportAsync(NpgsqlConnection connection, string statement, CancellationToken ct)
    {
        var task = BeginImport(connection, statement, ct);
        return task is Task<TextWriter> writer
            ? (NpgsqlCopyTextWriter)await writer.ConfigureAwait(false)
            : await ((Task<NpgsqlCopyTextWriter>)task).ConfigureAwait(false);
    }

    private static async Task<NpgsqlCopyTextReader> BeginExportAsync(NpgsqlConnection connection, string statement, CancellationToken ct)
    {
        var task = BeginExport(connection, statement, ct);
        return task is Task<TextReader> reader
            ? (NpgsqlCopyTextReader)await reader.ConfigureAwait(false)
            : await ((Task<NpgsqlCopyTextReader>)task).ConfigureAwait(false);
    }
#endif
}
