using System.IO.Compression;
using System.Text;

namespace Postgres.Tools.Net;

/// <summary>
/// Detects the format of a backup
/// </summary>
public static class PgBackupFile
{
    /// <summary>
    /// Length of the header that is required to detect everything: a block of a tar archive, and the start of the file in it
    /// </summary>
    private const int HeaderLength = 1024;

    internal static ReadOnlySpan<byte> CustomFormatMagic => "PGDMP"u8;

    /// <summary>
    /// Gets information about a backup from the start of its content
    /// </summary>
    /// <param name="header">The first bytes of the backup. 5 are enough to detect the custom format, and 1024 are enough for everything</param>
    public static PgBackupInfo GetInfo(ReadOnlySpan<byte> header)
    {
        if (header.StartsWith(CustomFormatMagic))
            return GetArchiveInfo(PgBackupFormat.Custom, header);

        // The first file in the archive is the table of contents, which has the same header as the custom format
        const int tarBlock = 512;
        if (header.StartsWith("toc.dat\0"u8) && header.Length >= tarBlock && header[257..].StartsWith("ustar"u8))
            return GetArchiveInfo(PgBackupFormat.Tar, header[tarBlock..]);

        // Only scripts are compressed as a whole
        var compression =
            header.StartsWith((ReadOnlySpan<byte>)[0x1f, 0x8b]) ? PgBackupCompression.Gzip : 
            header.StartsWith((ReadOnlySpan<byte>)[0x04, 0x22, 0x4d, 0x18]) ? PgBackupCompression.Lz4 : 
            header.StartsWith((ReadOnlySpan<byte>)[0x28, 0xb5, 0x2f, 0xfd]) ? PgBackupCompression.Zstd : 
            PgBackupCompression.None;

        // Text in all encodings that PostgreSQL supports can't contain null characters (but UTF-16 does)
        var isText = compression != PgBackupCompression.None || !header.Contains((byte)0);
        return new PgBackupInfo(isText ? PgBackupFormat.Plain : null, compression);
    }

    /// <summary>
    /// Gets information about a backup
    /// </summary>
    /// <param name="path">File, or directory for <see cref="PgBackupFormat.Directory"/></param>
    /// <param name="cancellationToken"></param>
    public static async Task<PgBackupInfo> GetInfoAsync(string path, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);

        var directory = Directory.Exists(path);
        if (directory)
        {
            path = Path.Combine(path, "toc.dat");
            // The files can be compressed after the backup
            if (!File.Exists(path) && new[] { ".gz", ".lz4", ".zst" }.Any(e => File.Exists(path + e)))
                return new PgBackupInfo(PgBackupFormat.Directory);
            if (!File.Exists(path))
                return new PgBackupInfo(null);
        }

        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.Asynchronous);
        var header = await ReadHeaderAsync(stream, cancellationToken).ConfigureAwait(false);
        return directory ? GetArchiveInfo(PgBackupFormat.Directory, header.Span) : GetInfo(header.Span);
    }

    /// <summary>
    /// Gets information about a backup, without changing the position of the stream
    /// </summary>
    /// <param name="stream">Stream that supports seeking. For other streams, use <see cref="PeekAsync"/></param>
    /// <param name="cancellationToken"></param>
    public static async Task<PgBackupInfo> GetInfoAsync(Stream stream, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanSeek)
            throw new ArgumentException($"The stream doesn't support seeking. Use {nameof(PeekAsync)} instead", nameof(stream));

        var position = stream.Position;
        var header = await ReadHeaderAsync(stream, cancellationToken).ConfigureAwait(false);
        stream.Position = position;
        return GetInfo(header.Span);
    }

    /// <summary>
    /// Gets information about a backup from any stream
    /// </summary>
    /// <param name="stream">Stream. After this, the returned stream must be used instead</param>
    /// <param name="cancellationToken"></param>
    /// <returns>The information, and a stream with all the content. Disposing it disposes the original stream</returns>
    public static async Task<(PgBackupInfo Info, Stream Stream)> PeekAsync(Stream stream, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);

        if (stream.CanSeek)
            return (await GetInfoAsync(stream, cancellationToken).ConfigureAwait(false), stream);
        var header = await ReadHeaderAsync(stream, cancellationToken).ConfigureAwait(false);
        return (GetInfo(header.Span), new PrefixedStream(header, stream));
    }

    /// <summary>
    /// Opens a script, and decompresses it if required
    /// </summary>
    /// <returns>A stream that doesn't dispose the original stream</returns>
    internal static async Task<Stream> OpenPlainAsync(Stream script, CancellationToken ct)
    {
        var header = await ReadHeaderAsync(script, ct).ConfigureAwait(false);
        var info = GetInfo(header.Span);
        if (info.Format == null)
            throw new InvalidDataException("The input is not text in an encoding that PostgreSQL supports");
        if (!info.IsText)
            throw new InvalidDataException(
                $"The input is a PostgreSQL {info.Format.Value.ToString().ToLowerInvariant()}-format dump. Use {nameof(PgRestore)} to restore it");

        var stream = new PrefixedStream(header, script, leaveOpen: true);
        return info.Compression switch
        {
            PgBackupCompression.None => stream,
            PgBackupCompression.Gzip => new GZipStream(stream, CompressionMode.Decompress),
#if NET11_0_OR_GREATER
            PgBackupCompression.Zstd => new ZstandardStream(stream, CompressionMode.Decompress),
#endif
            _ => throw new NotSupportedException($"The input is compressed with {info.Compression}. Decompress it first")
        };
    }

    private static async Task<ReadOnlyMemory<byte>> ReadHeaderAsync(Stream stream, CancellationToken ct)
    {
        var buffer = new byte[HeaderLength];
        var read = await stream.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, ct).ConfigureAwait(false);
        return buffer.AsMemory(0, read);
    }

    /// <summary>
    /// Reads the header of an archive (<c>ReadHead</c> in <c>src/bin/pg_dump/pg_backup_archiver.c</c>)
    /// </summary>
    private static PgBackupInfo GetArchiveInfo(PgBackupFormat format, ReadOnlySpan<byte> header)
    {
        try
        {
            var reader = new ArchiveHeaderReader(header);
            var (tool, server) = reader.ReadVersions();
            return new PgBackupInfo(
                format,
                toolVersion: PgToolFinder.ParseVersion(tool),
                serverVersion: PgToolFinder.ParseVersion(server));
        }
        catch (Exception e) when (e is ArgumentOutOfRangeException or IndexOutOfRangeException or InvalidDataException)
        {
            // Not enough of the header, or a version that we don't know
            return new PgBackupInfo(format);
        }
    }

    private ref struct ArchiveHeaderReader(ReadOnlySpan<byte> data)
    {
        private readonly ReadOnlySpan<byte> _data = data;
        private int _position;
        private int _intSize;

        public (string? Tool, string? Server) ReadVersions()
        {
            if (!_data.StartsWith(CustomFormatMagic))
                throw new InvalidDataException();
            _position = CustomFormatMagic.Length;

            var version = new Version(ReadByte(), ReadByte(), ReadByte());
            // The versions were added in 1.10 (PostgreSQL 8.0)
            if (version.Major != 1 || version.Minor < 10)
                throw new InvalidDataException();

            _intSize = ReadByte();
            ReadByte(); // Offset size
            ReadByte(); // Format

            // Compression algorithm, or level in older versions
            if (version.Minor >= 15)
                ReadByte();
            else
                ReadInt();

            for (var i = 0; i < 7; i++)
                ReadInt(); // Date

            ReadString(); // Database name
            var server = ReadString();
            var tool = ReadString();
            return (tool, server);
        }

        private byte ReadByte() => _data[_position++];

        private int ReadInt()
        {
            // Sign, and then the value in little-endian
            var negative = ReadByte() != 0;
            var value = 0;
            for (var i = 0; i < _intSize; i++)
                value |= i < sizeof(int) ? ReadByte() << (i * 8) : ReadByte() * 0;
            return negative ? -value : value;
        }

        private string? ReadString()
        {
            var length = ReadInt();
            if (length < 0)
                return null;
            var value = Encoding.UTF8.GetString(_data.Slice(_position, length));
            _position += length;
            return value;
        }
    }

    /// <summary>
    /// A stream where the start has already been read
    /// </summary>
    private sealed class PrefixedStream(ReadOnlyMemory<byte> prefix, Stream stream, bool leaveOpen = false) : ReadOnlyStream
    {
        private ReadOnlyMemory<byte> _prefix = prefix;

        protected override int ReadCore(Span<byte> buffer) => _prefix.IsEmpty ? stream.Read(buffer) : ReadPrefix(buffer);

        protected override ValueTask<int> ReadCoreAsync(Memory<byte> buffer, CancellationToken cancellationToken) =>
            _prefix.IsEmpty ? stream.ReadAsync(buffer, cancellationToken) : new ValueTask<int>(ReadPrefix(buffer.Span));

        private int ReadPrefix(Span<byte> buffer)
        {
            var length = Math.Min(_prefix.Length, buffer.Length);
            _prefix.Span[..length].CopyTo(buffer);
            _prefix = _prefix[length..];
            return length;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !leaveOpen)
                stream.Dispose();
            base.Dispose(disposing);
        }
    }
}
