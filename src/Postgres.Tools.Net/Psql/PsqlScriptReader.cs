using System.Text;
using Postgres.Tools.Net.Psql.Scanner;

namespace Postgres.Tools.Net.Psql;

/// <summary>
/// Reads lines and <c>COPY</c> data from a script
/// </summary>
/// <remarks>
/// A script can switch encoding at any line, so it is read as bytes. In all encodings that PostgreSQL supports,
/// a newline can't be a part of another character.
/// </remarks>
internal sealed class PsqlScriptReader(Stream stream, int bufferSize = 64 * 1024)
{
    // The end marker of COPY data must fit
    private readonly byte[] _buffer = new byte[Math.Max(bufferSize, 16)];
    private int _start;
    private int _end;

    /// <summary>
    /// Number of lines that have been read
    /// </summary>
    public int LineNumber { get; private set; }

    /// <summary>
    /// Reads more data into the buffer
    /// </summary>
    /// <returns>Whether there was more data</returns>
    private async ValueTask<bool> FillAsync(CancellationToken ct)
    {
        if (_start == _end)
            _start = _end = 0;
        else if (_end == _buffer.Length)
        {
            _buffer.AsSpan(_start.._end).CopyTo(_buffer);
            _end -= _start;
            _start = 0;
        }

        var read = await stream.ReadAsync(_buffer.AsMemory(_end), ct).ConfigureAwait(false);
        _end += read;
        return read > 0;
    }

    /// <summary>
    /// Reads a line, without the newline at the end
    /// </summary>
    /// <param name="line">Buffer to write the line to, as UTF-8</param>
    /// <param name="encoding">Encoding of the script, or <c>null</c> for UTF-8</param>
    /// <param name="ct"></param>
    /// <returns>Whether there was a line</returns>
    public async ValueTask<bool> ReadLineAsync(ByteBuffer line, Encoding? encoding, CancellationToken ct)
    {
        line.Clear();
        var any = false;
        while (true)
        {
            if (_start == _end && !await FillAsync(ct).ConfigureAwait(false))
                break;
            any = true;

            var data = _buffer.AsSpan(_start.._end);
            var newline = data.IndexOf((byte)'\n');
            line.Append(newline >= 0 ? data[..newline] : data);
            _start += newline >= 0 ? newline + 1 : data.Length;
            if (newline >= 0)
                break;
        }
        if (!any)
            return false;

        LineNumber++;
        if (encoding != null && !Ascii.IsValid(line.Span))
        {
            var text = encoding.GetString(line.Span);
            line.Clear();
            line.Append(text);
        }
        return true;
    }

    /// <summary>
    /// Gets the <c>COPY</c> data that starts at the next line. All of it must be read before reading the next line
    /// </summary>
    public Stream ReadCopyData() => new CopyDataStream(this);

    /// <summary>
    /// Data for <c>COPY</c>, which ends at a line that is <c>\.</c>, or at the end of the script (<c>handleCopyIn</c>)
    /// </summary>
    private sealed class CopyDataStream(PsqlScriptReader reader) : ReadOnlyStream
    {
        private bool _atLineBegin = true;
        private bool _done;

        protected override async ValueTask<int> ReadCoreAsync(Memory<byte> buffer, CancellationToken cancellationToken)
        {
            var total = 0;
            while (!_done && total < buffer.Length)
            {
                if (reader._start == reader._end)
                {
                    // Return what we have before waiting for more
                    if (total > 0) break;
                    if (!await reader.FillAsync(cancellationToken).ConfigureAwait(false))
                    {
                        _done = true;
                        break;
                    }
                }

                if (_atLineBegin && reader._buffer[reader._start] == '\\' && await TryReadEndMarkerAsync(cancellationToken).ConfigureAwait(false))
                {
                    _done = true;
                    break;
                }
                total += Copy(buffer.Span[total..]);
            }
            return total;
        }

        /// <summary>
        /// Copies data up to the next line that could be the end marker
        /// </summary>
        private int Copy(Span<byte> destination)
        {
            var data = reader._buffer.AsSpan(reader._start..reader._end);
            var next = data.IndexOf("\n\\"u8);
            if (next >= 0)
                data = data[..(next + 1)];
            if (data.Length > destination.Length)
                data = data[..destination.Length];

            data.CopyTo(destination);
            reader._start += data.Length;
            reader.LineNumber += CountLines(data);
            _atLineBegin = data[^1] == '\n';
            return data.Length;
        }

        private static int CountLines(ReadOnlySpan<byte> data)
        {
            var count = 0;
            int index;
            while ((index = data.IndexOf((byte)'\n')) >= 0)
            {
                count++;
                data = data[(index + 1)..];
            }
            return count;
        }

        /// <summary>
        /// Skips the end marker, if the next line is one
        /// </summary>
        private async ValueTask<bool> TryReadEndMarkerAsync(CancellationToken ct)
        {
            while (true)
            {
                var data = reader._buffer.AsMemory(reader._start..reader._end);
                foreach (var marker in EndMarkers)
                {
                    if (!data.Span.StartsWith(marker)) continue;
                    reader._start += marker.Length;
                    reader.LineNumber++;
                    return true;
                }

                // Read more if it could still be the marker
                if (!EndMarkers.Any(m => m.AsSpan().StartsWith(data.Span)) || !await reader.FillAsync(ct).ConfigureAwait(false))
                    return false;
            }
        }

        private static readonly byte[][] EndMarkers = ["\\.\n"u8.ToArray(), "\\.\r\n"u8.ToArray()];

        protected override int ReadCore(Span<byte> buffer)
        {
            var bytes = new byte[buffer.Length];
            var read = ReadCoreAsync(bytes, CancellationToken.None).AsTask().GetAwaiter().GetResult();
            bytes.AsSpan(0, read).CopyTo(buffer);
            return read;
        }
    }
}
