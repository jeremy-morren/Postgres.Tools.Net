namespace Postgres.Tools.Net.Internal;

internal static class PgEncodingExtensions
{
    /// <summary>
    /// Gets the PostgreSQL name of an encoding
    /// </summary>
    public static string ToPgName(this PgEncoding encoding) => encoding switch
    {
        PgEncoding.Utf8 => "UTF8",
        PgEncoding.SqlAscii => "SQL_ASCII",
        PgEncoding.Latin1 => "LATIN1",
        PgEncoding.Latin2 => "LATIN2",
        PgEncoding.Latin3 => "LATIN3",
        PgEncoding.Latin4 => "LATIN4",
        PgEncoding.Latin5 => "LATIN5",
        PgEncoding.Latin6 => "LATIN6",
        PgEncoding.Latin7 => "LATIN7",
        PgEncoding.Latin8 => "LATIN8",
        PgEncoding.Latin9 => "LATIN9",
        PgEncoding.Latin10 => "LATIN10",
        PgEncoding.Iso88595 => "ISO_8859_5",
        PgEncoding.Iso88596 => "ISO_8859_6",
        PgEncoding.Iso88597 => "ISO_8859_7",
        PgEncoding.Iso88598 => "ISO_8859_8",
        PgEncoding.Win866 => "WIN866",
        PgEncoding.Win874 => "WIN874",
        PgEncoding.Win1250 => "WIN1250",
        PgEncoding.Win1251 => "WIN1251",
        PgEncoding.Win1252 => "WIN1252",
        PgEncoding.Win1253 => "WIN1253",
        PgEncoding.Win1254 => "WIN1254",
        PgEncoding.Win1255 => "WIN1255",
        PgEncoding.Win1256 => "WIN1256",
        PgEncoding.Win1257 => "WIN1257",
        PgEncoding.Win1258 => "WIN1258",
        PgEncoding.Koi8R => "KOI8R",
        PgEncoding.Koi8U => "KOI8U",
        PgEncoding.Big5 => "BIG5",
        PgEncoding.EucCn => "EUC_CN",
        PgEncoding.EucTw => "EUC_TW",
        PgEncoding.Gb18030 => "GB18030",
        PgEncoding.Gbk => "GBK",
        PgEncoding.EucJp => "EUC_JP",
        PgEncoding.EucJis2004 => "EUC_JIS_2004",
        PgEncoding.Sjis => "SJIS",
        PgEncoding.ShiftJis2004 => "SHIFT_JIS_2004",
        PgEncoding.EucKr => "EUC_KR",
        PgEncoding.Johab => "JOHAB",
        PgEncoding.Uhc => "UHC",
        PgEncoding.MuleInternal => "MULE_INTERNAL",
        _ => throw new ArgumentOutOfRangeException(nameof(encoding), encoding, null)
    };
}
