using System.Linq.Expressions;

namespace Postgres.Tools.Net.Internal;

/// <summary>
/// Starts <c>COPY</c> with text
/// </summary>
/// <remarks>
/// Npgsql 10 changed the return type of these methods. This library is compiled with Npgsql 8, so calling them directly
/// would throw a <see cref="MissingMethodException"/> with later versions
/// </remarks>
internal static class NpgsqlCopy
{
    private static readonly Func<NpgsqlConnection, string, CancellationToken, Task> BeginImport =
        Compile(nameof(NpgsqlConnection.BeginTextImportAsync));

    private static readonly Func<NpgsqlConnection, string, CancellationToken, Task> BeginExport =
        Compile(nameof(NpgsqlConnection.BeginTextExportAsync));

    /// <summary>
    /// Starts <c>COPY FROM STDIN</c>. Bytes can be written to the <see cref="StreamWriter.BaseStream"/>
    /// </summary>
    public static async Task<NpgsqlCopyTextWriter> BeginTextImportAsync(
        NpgsqlConnection connection, string statement, int timeout, CancellationToken ct)
    {
        var writer = (NpgsqlCopyTextWriter)await BeginAsync(BeginImport, connection, statement, timeout, ct).ConfigureAwait(false);
        SetTimeout(writer.BaseStream, timeout);
        return writer;
    }

    /// <summary>
    /// Starts <c>COPY TO STDOUT</c>
    /// </summary>
    public static async Task<NpgsqlCopyTextReader> BeginTextExportAsync(
        NpgsqlConnection connection, string statement, int timeout, CancellationToken ct)
    {
        var reader = (NpgsqlCopyTextReader)await BeginAsync(BeginExport, connection, statement, timeout, ct).ConfigureAwait(false);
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

    private static async Task<object> BeginAsync(
        Func<NpgsqlConnection, string, CancellationToken, Task> begin,
        NpgsqlConnection connection,
        string statement,
        int timeout,
        CancellationToken ct)
    {
        // Npgsql has no timeout for this, but the server can send the first response much later, with the first rows
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        if (timeout > 0)
            cts.CancelAfter(TimeSpan.FromSeconds(timeout));
        var task = begin(connection, statement, cts.Token);
        try
        {
            await task.ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new NpgsqlException("Exception while reading from stream", new TimeoutException("Timeout during COPY"));
        }
        return task.GetType().GetProperty(nameof(Task<>.Result))!.GetValue(task)!;
    }

    private static Func<NpgsqlConnection, string, CancellationToken, Task> Compile(string name)
    {
        var connection = Expression.Parameter(typeof(NpgsqlConnection));
        var statement = Expression.Parameter(typeof(string));
        var ct = Expression.Parameter(typeof(CancellationToken));
        var method = typeof(NpgsqlConnection).GetMethod(name, [typeof(string), typeof(CancellationToken)])
                     ?? throw new NotSupportedException($"This version of Npgsql doesn't have {name}");
        return Expression.Lambda<Func<NpgsqlConnection, string, CancellationToken, Task>>(
            Expression.Call(connection, method, statement, ct), connection, statement, ct).Compile();
    }
}
