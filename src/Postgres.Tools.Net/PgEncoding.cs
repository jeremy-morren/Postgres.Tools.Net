namespace Postgres.Tools.Net;

/// <summary>
/// Encodings of PostgreSQL
/// </summary>
/// <remarks>
/// See <see href="https://www.postgresql.org/docs/current/multibyte.html#MULTIBYTE-CHARSET-SUPPORTED">multibyte.html#MULTIBYTE-CHARSET-SUPPORTED</see>
/// </remarks>
public enum PgEncoding
{
    /// <summary>
    /// <c>UTF8</c>: Unicode, 8-bit. All languages
    /// </summary>
    Utf8,

    /// <summary>
    /// <c>SQL_ASCII</c>: No encoding. PostgreSQL doesn't convert or validate the text
    /// </summary>
    SqlAscii,

    /// <summary>
    /// <c>LATIN1</c>: ISO 8859-1. Western European
    /// </summary>
    Latin1,

    /// <summary>
    /// <c>LATIN2</c>: ISO 8859-2. Central European
    /// </summary>
    Latin2,

    /// <summary>
    /// <c>LATIN3</c>: ISO 8859-3. South European
    /// </summary>
    Latin3,

    /// <summary>
    /// <c>LATIN4</c>: ISO 8859-4. North European
    /// </summary>
    Latin4,

    /// <summary>
    /// <c>LATIN5</c>: ISO 8859-9. Turkish
    /// </summary>
    Latin5,

    /// <summary>
    /// <c>LATIN6</c>: ISO 8859-10. Nordic
    /// </summary>
    Latin6,

    /// <summary>
    /// <c>LATIN7</c>: ISO 8859-13. Baltic
    /// </summary>
    Latin7,

    /// <summary>
    /// <c>LATIN8</c>: ISO 8859-14. Celtic
    /// </summary>
    Latin8,

    /// <summary>
    /// <c>LATIN9</c>: ISO 8859-15. <c>LATIN1</c> with the Euro sign and accents
    /// </summary>
    Latin9,

    /// <summary>
    /// <c>LATIN10</c>: ISO 8859-16. Romanian
    /// </summary>
    Latin10,

    /// <summary>
    /// <c>ISO_8859_5</c>: ISO 8859-5. Latin/Cyrillic
    /// </summary>
    Iso88595,

    /// <summary>
    /// <c>ISO_8859_6</c>: ISO 8859-6. Latin/Arabic
    /// </summary>
    Iso88596,

    /// <summary>
    /// <c>ISO_8859_7</c>: ISO 8859-7. Latin/Greek
    /// </summary>
    Iso88597,

    /// <summary>
    /// <c>ISO_8859_8</c>: ISO 8859-8. Latin/Hebrew
    /// </summary>
    Iso88598,

    /// <summary>
    /// <c>WIN866</c>: Windows CP866. Cyrillic
    /// </summary>
    Win866,

    /// <summary>
    /// <c>WIN874</c>: Windows CP874. Thai
    /// </summary>
    Win874,

    /// <summary>
    /// <c>WIN1250</c>: Windows CP1250. Central European
    /// </summary>
    Win1250,

    /// <summary>
    /// <c>WIN1251</c>: Windows CP1251. Cyrillic
    /// </summary>
    Win1251,

    /// <summary>
    /// <c>WIN1252</c>: Windows CP1252. Western European
    /// </summary>
    Win1252,

    /// <summary>
    /// <c>WIN1253</c>: Windows CP1253. Greek
    /// </summary>
    Win1253,

    /// <summary>
    /// <c>WIN1254</c>: Windows CP1254. Turkish
    /// </summary>
    Win1254,

    /// <summary>
    /// <c>WIN1255</c>: Windows CP1255. Hebrew
    /// </summary>
    Win1255,

    /// <summary>
    /// <c>WIN1256</c>: Windows CP1256. Arabic
    /// </summary>
    Win1256,

    /// <summary>
    /// <c>WIN1257</c>: Windows CP1257. Baltic
    /// </summary>
    Win1257,

    /// <summary>
    /// <c>WIN1258</c>: Windows CP1258. Vietnamese
    /// </summary>
    Win1258,

    /// <summary>
    /// <c>KOI8R</c>: KOI8-R. Cyrillic (Russian)
    /// </summary>
    Koi8R,

    /// <summary>
    /// <c>KOI8U</c>: KOI8-U. Cyrillic (Ukrainian)
    /// </summary>
    Koi8U,

    /// <summary>
    /// <c>BIG5</c>: Big Five. Traditional Chinese
    /// </summary>
    Big5,

    /// <summary>
    /// <c>EUC_CN</c>: Extended UNIX Code-CN. Simplified Chinese
    /// </summary>
    EucCn,

    /// <summary>
    /// <c>EUC_TW</c>: Extended UNIX Code-TW. Traditional Chinese
    /// </summary>
    EucTw,

    /// <summary>
    /// <c>GB18030</c>: National Standard. Chinese
    /// </summary>
    Gb18030,

    /// <summary>
    /// <c>GBK</c>: Extended National Standard. Simplified Chinese
    /// </summary>
    Gbk,

    /// <summary>
    /// <c>EUC_JP</c>: Extended UNIX Code-JP. Japanese
    /// </summary>
    EucJp,

    /// <summary>
    /// <c>EUC_JIS_2004</c>: Extended UNIX Code-JP, JIS X 0213. Japanese
    /// </summary>
    EucJis2004,

    /// <summary>
    /// <c>SJIS</c>: Shift JIS. Japanese
    /// </summary>
    Sjis,

    /// <summary>
    /// <c>SHIFT_JIS_2004</c>: Shift JIS, JIS X 0213. Japanese
    /// </summary>
    ShiftJis2004,

    /// <summary>
    /// <c>EUC_KR</c>: Extended UNIX Code-KR. Korean
    /// </summary>
    EucKr,

    /// <summary>
    /// <c>JOHAB</c>: JOHAB. Korean (Hangul)
    /// </summary>
    Johab,

    /// <summary>
    /// <c>UHC</c>: Unified Hangul Code. Korean
    /// </summary>
    Uhc,

    /// <summary>
    /// <c>MULE_INTERNAL</c>: Mule internal code, for multilingual Emacs. PostgreSQL 19 removed it
    /// </summary>
    MuleInternal
}
