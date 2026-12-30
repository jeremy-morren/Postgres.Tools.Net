// ReSharper disable InconsistentNaming
// ReSharper disable IdentifierTypo

namespace Postgres.Tools.Net.Psql.Scanner;

/// <summary>
/// Start conditions of the <c>psql</c> lexers. The names are the same as in PostgreSQL
/// </summary>
internal enum PsqlStartCondition
{
    INITIAL,

    // psqlscan.l

    /// <summary>bit string literal</summary>
    xb,
    /// <summary>extended C-style comments</summary>
    xc,
    /// <summary>delimited identifiers (double-quoted identifiers)</summary>
    xd,
    /// <summary>hexadecimal byte string</summary>
    xh,
    /// <summary>standard quoted strings</summary>
    xq,
    /// <summary>quote stop (detect continued strings)</summary>
    xqs,
    /// <summary>extended quoted strings (support backslash escape sequences)</summary>
    xe,
    /// <summary><c>$foo$</c> quoted strings</summary>
    xdolq,
    /// <summary>quoted identifier with Unicode escapes</summary>
    xui,
    /// <summary>quoted string with Unicode escapes</summary>
    xus,

    // psqlscanslash.l

    xslashcmd,
    xslashargstart,
    xslasharg,
    xslashquote,
    xslashbackquote,
    xslashdquote,
    xslashwholeline,
    xslashend
}
