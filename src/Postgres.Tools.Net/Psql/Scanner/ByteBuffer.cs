using System.Text;

namespace Postgres.Tools.Net.Psql.Scanner;

/// <summary>
/// An expandable buffer of UTF-8 text (<c>PQExpBuffer</c> in PostgreSQL)
/// </summary>
internal sealed class ByteBuffer
{
    /// <summary>
    /// UTF-8 that throws for invalid data, instead of replacing it
    /// </summary>
    public static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private byte[] _data = new byte[256];

    /// <summary>
    /// Length of the text. Can be reduced to truncate it
    /// </summary>
    public int Length
    {
        get => _length;
        set
        {
            if (value < 0 || value > _length)
                throw new ArgumentOutOfRangeException(nameof(value));
            _length = value;
        }
    }
    private int _length;

    public ReadOnlySpan<byte> Span => _data.AsSpan(0, _length);

    /// <summary>
    /// The text, which is valid until the buffer is next changed
    /// </summary>
    public ReadOnlyMemory<byte> Memory => _data.AsMemory(0, _length);

    /// <summary>Same as <c>Array.MaxLength</c></summary>
    private const int MaxLength = 0x7FFFFFC7;

    public byte this[int index] => Span[index];

    public void Append(ReadOnlySpan<byte> value)
    {
        if (_data.Length - _length < value.Length)
            Array.Resize(ref _data, Math.Max(checked(_length + value.Length), (int)Math.Min(_data.Length * 2L, MaxLength)));
        value.CopyTo(_data.AsSpan(_length));
        _length += value.Length;
    }

    public void Append(byte value) => Append([value]);

    public void Append(char value) => Append(checked((byte)value));

    public void Append(string value) => Append(Utf8.GetBytes(value));

    public void Clear() => _length = 0;

    public override string ToString() => Utf8.GetString(Span);
}
