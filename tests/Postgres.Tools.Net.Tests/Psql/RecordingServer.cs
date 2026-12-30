using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;

namespace Postgres.Tools.Net.Tests.Psql;

/// <summary>
/// A PostgreSQL server that doesn't execute anything (except setting <c>standard_conforming_strings</c>, which affects parsing),
/// but records everything that a client sends.
/// Used to compare our parser with the real <c>psql</c>
/// </summary>
public sealed class RecordingServer : IAsyncDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _task;
    private readonly List<string> _received = [];

    public RecordingServer()
    {
        _listener.Server.DisableInheritance();
        _listener.Start();
        _task = AcceptAsync();
    }

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    /// <summary>
    /// The queries, and data of COPY
    /// </summary>
    public IReadOnlyList<string> Received => _received;

    private async Task AcceptAsync()
    {
        // \connect opens the new connection before it closes the previous one
        var clients = new List<Task>();
        try
        {
            while (true)
                clients.Add(HandleClientAsync(await _listener.AcceptTcpClientAsync().WaitAsync(_stop.Token)));
        }
        catch (Exception) when (_stop.IsCancellationRequested)
        {
            // Stopped. The type of the exception depends on what it was doing
        }
        await Task.WhenAll(clients);
    }

    private async Task HandleClientAsync(TcpClient client)
    {
        using var _ = client;
        client.Client.DisableInheritance();
        client.NoDelay = true;
        using var stream = client.GetStream();
        try
        {
            await HandleAsync(stream);
        }
        catch (IOException)
        {
            // Disconnected
        }
    }

    private async Task HandleAsync(Stream stream)
    {
        const int protocolVersion3 = 3 << 16;
        while (true)
        {
            var startup = await ReadAsync(stream, await ReadLengthAsync(stream));
            if (BinaryPrimitives.ReadInt32BigEndian(startup) >> 16 == protocolVersion3 >> 16)
                break;
            await stream.WriteAsync("N"u8.ToArray()); // Encryption isn't supported
        }
        await WriteAsync(stream, 'R', [0, 0, 0, 0]);
        await WriteAsync(stream, 'S', "server_version\019.0\0"u8.ToArray());
        await WriteAsync(stream, 'S', "client_encoding\0UTF8\0"u8.ToArray());
        await WriteStandardStringsAsync(stream, "on");
        await WriteAsync(stream, 'K', new byte[8]);
        await WriteAsync(stream, 'Z', "I"u8.ToArray());

        while (true)
        {
            var type = (char)(await ReadAsync(stream, 1))[0];
            var body = await ReadAsync(stream, await ReadLengthAsync(stream));
            switch (type)
            {
                case 'Q':
                    var query = Encoding.UTF8.GetString(body.AsSpan()[..^1]);
                    _received.Add(query);
                    if (IsCopyFromStdin(query))
                    {
                        await WriteAsync(stream, 'G', [0, 0, 0]);
                        await stream.FlushAsync();
                        _received.Add(await ReadCopyDataAsync(stream));
                    }
                    if (StandardStringsRegex.Match(query) is { Success: true } setting)
                        await WriteStandardStringsAsync(stream, setting.Groups["value"] is { Success: true } value ? value.Value.ToLowerInvariant() : "on");
                    await WriteAsync(stream, 'C', "OK\0"u8.ToArray());
                    await WriteAsync(stream, 'Z', "I"u8.ToArray());
                    break;
                case 'X':
                    return;
                default:
                    throw new InvalidOperationException($"Unexpected message {type}");
            }
        }
    }

    /// <summary>
    /// Whether a query is a valid <c>COPY FROM STDIN</c>. Names can contain anything
    /// </summary>
    public static bool IsCopyFromStdin(string query) => CopyRegex.IsMatch(QuotedIdentifierRegex.Replace(query, "x"));

    private static Task WriteStandardStringsAsync(Stream stream, string value) =>
        WriteAsync(stream, 'S', Encoding.UTF8.GetBytes($"standard_conforming_strings\0{value}\0"));

    private static async Task<string> ReadCopyDataAsync(Stream stream)
    {
        using var data = new MemoryStream();
        while (true)
        {
            var type = (char)(await ReadAsync(stream, 1))[0];
            var body = await ReadAsync(stream, await ReadLengthAsync(stream));
            if (type != 'd')
                return $"{type}:{Encoding.UTF8.GetString(data.ToArray())}";
            data.Write(body);
        }
    }

    private static async Task<int> ReadLengthAsync(Stream stream) => BinaryPrimitives.ReadInt32BigEndian(await ReadAsync(stream, 4)) - 4;

    private static async Task<byte[]> ReadAsync(Stream stream, int length)
    {
        var buffer = new byte[length];
        await stream.ReadExactlyAsync(buffer);
        return buffer;
    }

    private static async Task WriteAsync(Stream stream, char type, byte[] body)
    {
        var message = new byte[body.Length + 5];
        message[0] = (byte)type;
        BinaryPrimitives.WriteInt32BigEndian(message.AsSpan(1), body.Length + 4);
        body.CopyTo(message, 5);
        await stream.WriteAsync(message);
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        _listener.Stop();
        await _task;
    }

    private static readonly Regex QuotedIdentifierRegex = new("\"[^\"]*\"");

    private static readonly Regex CopyRegex = new(@"^\s*copy\s(?!.*;\s*copy).*\sfrom\s+std(in|out)\b", RegexOptions.IgnoreCase | RegexOptions.Singleline);

    public static readonly Regex StandardStringsRegex = new(@"^\s*(SET\s+standard_conforming_strings\s*(=|\bTO\b)\s*(?<value>on|off)|RESET\s+standard_conforming_strings)\s*;?\s*\z",
        RegexOptions.IgnoreCase | RegexOptions.Multiline);
}
