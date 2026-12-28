using System.Text;
using Postgres.Tools.Net.Psql.Scanner;

namespace Postgres.Tools.Net.Internal;

/// <summary>
/// Converts text from another encoding to UTF-8 while it is read. Throws if it isn't valid
/// </summary>
internal sealed class Utf8TranscodingStream(Stream source, Encoding encoding) : ReadOnlyStream
{
    private const int BufferSize = 16 * 1024;

    private readonly Decoder _decoder = encoding.GetDecoder();
    private readonly Encoder _encoder = ByteBuffer.Utf8.GetEncoder();
    private readonly byte[] _input = new byte[BufferSize];
    // The decoder can have a character from the previous read
    private readonly char[] _chars = new char[encoding.GetMaxCharCount(BufferSize)];
    private byte[] _output = [];
    private int _start;
    private int _end;
    private bool _done;

    protected override async ValueTask<int> ReadCoreAsync(Memory<byte> buffer, CancellationToken cancellationToken)
    {
        while (_start == _end && !_done)
            Convert(await source.ReadAsync(_input, 0, _input.Length, cancellationToken).ConfigureAwait(false));
        return Copy(buffer.Span);
    }

    protected override int ReadCore(Span<byte> buffer)
    {
        while (_start == _end && !_done)
            Convert(source.Read(_input, 0, _input.Length));
        return Copy(buffer);
    }

    private void Convert(int length)
    {
        _done = length == 0;
        // At the end, this throws if the last character is incomplete
        var chars = _decoder.GetChars(_input, 0, length, _chars, 0, flush: _done);
        var required = _encoder.GetByteCount(_chars, 0, chars, flush: _done);
        if (_output.Length < required)
            _output = new byte[required];
        _start = 0;
        _end = _encoder.GetBytes(_chars, 0, chars, _output, 0, flush: _done);
    }

    private int Copy(Span<byte> buffer)
    {
        var length = Math.Min(buffer.Length, _end - _start);
        _output.AsSpan(_start, length).CopyTo(buffer);
        _start += length;
        return length;
    }
}
