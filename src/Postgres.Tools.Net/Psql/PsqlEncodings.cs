// ReSharper disable StringLiteralTypo

using System.Text;

namespace Postgres.Tools.Net.Psql;

/// <summary>
/// Gets .NET encodings for PostgreSQL encodings
/// </summary>
/// <remarks>
/// See <see href="https://www.postgresql.org/docs/current/multibyte.html#MULTIBYTE-CHARSET-SUPPORTED">multibyte.html#MULTIBYTE-CHARSET-SUPPORTED</see>
/// </remarks>
internal static class PsqlEncodings
{
    public const string Utf8Name = "UTF8";

    /// <summary>
    /// PostgreSQL names and aliases, without punctuation and in lower case
    /// </summary>
    private static readonly Dictionary<string, (string Name, int CodePage)> Encodings = new()
    {
        ["utf8"] = (Utf8Name, Utf8),
        ["unicode"] = (Utf8Name, Utf8),
        ["sqlascii"] = ("SQL_ASCII", Utf8), // No conversion

        ["latin1"] = ("LATIN1", 28591),
        ["iso88591"] = ("LATIN1", 28591),
        ["latin2"] = ("LATIN2", 28592),
        ["iso88592"] = ("LATIN2", 28592),
        ["latin3"] = ("LATIN3", 28593),
        ["iso88593"] = ("LATIN3", 28593),
        ["latin4"] = ("LATIN4", 28594),
        ["iso88594"] = ("LATIN4", 28594),
        ["latin5"] = ("LATIN5", 28599),
        ["iso88599"] = ("LATIN5", 28599),
        ["latin7"] = ("LATIN7", 28603),
        ["iso885913"] = ("LATIN7", 28603),
        ["latin9"] = ("LATIN9", 28605),
        ["iso885915"] = ("LATIN9", 28605),
        ["iso88595"] = ("ISO_8859_5", 28595),
        ["iso88596"] = ("ISO_8859_6", 28596),
        ["iso88597"] = ("ISO_8859_7", 28597),
        ["iso88598"] = ("ISO_8859_8", 28598),

        ["win1250"] = ("WIN1250", 1250),
        ["windows1250"] = ("WIN1250", 1250),
        ["win1251"] = ("WIN1251", 1251),
        ["win"] = ("WIN1251", 1251),
        ["windows1251"] = ("WIN1251", 1251),
        ["win1252"] = ("WIN1252", 1252),
        ["windows1252"] = ("WIN1252", 1252),
        ["win1253"] = ("WIN1253", 1253),
        ["windows1253"] = ("WIN1253", 1253),
        ["win1254"] = ("WIN1254", 1254),
        ["windows1254"] = ("WIN1254", 1254),
        ["win1255"] = ("WIN1255", 1255),
        ["windows1255"] = ("WIN1255", 1255),
        ["win1256"] = ("WIN1256", 1256),
        ["windows1256"] = ("WIN1256", 1256),
        ["win1257"] = ("WIN1257", 1257),
        ["windows1257"] = ("WIN1257", 1257),
        ["win1258"] = ("WIN1258", 1258),
        ["windows1258"] = ("WIN1258", 1258),
        ["abc"] = ("WIN1258", 1258),
        ["tcvn"] = ("WIN1258", 1258),
        ["tcvn5712"] = ("WIN1258", 1258),
        ["vscii"] = ("WIN1258", 1258),
        ["win866"] = ("WIN866", 866),
        ["windows866"] = ("WIN866", 866),
        ["alt"] = ("WIN866", 866),
        ["win874"] = ("WIN874", 874),
        ["windows874"] = ("WIN874", 874),
        ["koi8"] = ("KOI8R", 20866),
        ["koi8r"] = ("KOI8R", 20866),
        ["koi8u"] = ("KOI8U", 21866),

        ["eucjp"] = ("EUC_JP", 51932),
        ["euckr"] = ("EUC_KR", 51949),
        ["euccn"] = ("EUC_CN", 51936),
        ["sjis"] = ("SJIS", 932),
        ["shiftjis"] = ("SJIS", 932),
        ["mskanji"] = ("SJIS", 932),
        ["win932"] = ("SJIS", 932),
        ["windows932"] = ("SJIS", 932),
        ["big5"] = ("BIG5", 950),
        ["win950"] = ("BIG5", 950),
        ["windows950"] = ("BIG5", 950),
        ["gbk"] = ("GBK", 936),
        ["win936"] = ("GBK", 936),
        ["windows936"] = ("GBK", 936),
        ["uhc"] = ("UHC", 949),
        ["win949"] = ("UHC", 949),
        ["windows949"] = ("UHC", 949),
        ["gb18030"] = ("GB18030", 54936),
        ["johab"] = ("JOHAB", 1361),
        // .NET doesn't have EUC_TW, EUC_JIS_2004, SHIFT_JIS_2004, MULE_INTERNAL, LATIN6, LATIN8, or LATIN10
    };

    private const int Utf8 = 65001;

    /// <summary>
    /// Gets an encoding
    /// </summary>
    /// <param name="name">PostgreSQL name</param>
    /// <returns>The official name, and the encoding that throws for invalid data. The encoding is <c>null</c> if the text is already UTF-8</returns>
    /// <exception cref="PsqlNotSupportedException">The encoding isn't supported</exception>
    public static (string Name, Encoding? Encoding) Get(string name)
    {
        // Same as clean_encoding_name
        var key = string.Concat(name.Where(char.IsAsciiLetterOrDigit)).ToLowerInvariant();
        if (!Encodings.TryGetValue(key, out var value))
            throw new PsqlNotSupportedException($"The encoding '{name}' is not supported");
        if (value.CodePage == Utf8)
            return (value.Name, null);

        // The provider returns null for encodings that .NET has built-in, i.e. LATIN1
        var encoding =
            CodePagesEncodingProvider.Instance.GetEncoding(value.CodePage, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback)
            ?? Encoding.GetEncoding(value.CodePage, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
        return (value.Name, encoding);
    }
}
