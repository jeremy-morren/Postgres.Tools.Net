// Port of src/bin/psql/stringutils.c of PostgreSQL 19. See THIRD-PARTY-NOTICES.txt

using System.Text;

namespace Postgres.Tools.Net.Psql;

/// <summary>
/// Replacement for strtok() (a.k.a. poor man's flex) (<c>strtokx</c>)
/// </summary>
/// <param name="s">string to parse</param>
/// <param name="whitespace">set of whitespace characters that separate tokens</param>
internal sealed class PsqlTokenizer(string s, string whitespace)
{
    private int _position;

    /// <summary>
    /// Splits a string into tokens, returning one token per call, then <c>null</c> when no more tokens exist in the given string
    /// </summary>
    /// <remarks>
    /// Characters in <paramref name="delim"/>, if any, will be returned as single-character tokens unless part of a quoted token.
    /// Double occurrences of the quoting character are always taken to represent a single quote character in the data.
    /// If escape isn't 0, then escape followed by anything (except <c>\0</c>) is a data character too.
    /// </remarks>
    /// <param name="delim">set of non-whitespace separator characters</param>
    /// <param name="quote">set of characters that can quote a token</param>
    /// <param name="escape">character that can quote quotes (0 if none)</param>
    /// <param name="eStrings">if <c>true</c>, treat <c>E'...'</c> syntax as a valid token</param>
    public string? Next(string delim, string quote, char escape = '\0', bool eStrings = false)
    {
        /* skip leading whitespace */
        while (_position < s.Length && whitespace.Contains(s[_position]))
            _position++;

        /* end of string reached? */
        if (_position == s.Length)
            return null;

        var start = _position;

        /* test if delimiter character */
        if (delim.Contains(s[start]))
        {
            _position++;
            return s[start].ToString();
        }

        /* check for E string */
        var p = start;
        if (eStrings && s[p] is 'E' or 'e' && p + 1 < s.Length && s[p + 1] == '\'')
        {
            quote = "'";
            escape = '\\'; /* if std strings before, not any more */
            p++;
        }

        /* test if quoting character */
        if (quote.Contains(s[p]))
        {
            /* okay, we have a quoted token, now scan for the closer */
            var thisquote = s[p++];
            for (; p < s.Length; p++)
            {
                var next = p + 1 < s.Length ? s[p + 1] : '\0';
                if (escape != '\0' && s[p] == escape && next != '\0')
                    p++; /* process escaped anything */
                else if (s[p] == thisquote && next == thisquote)
                    p++; /* process doubled quote */
                else if (s[p] == thisquote)
                {
                    p++; /* skip trailing quote */
                    break;
                }
            }
            _position = Math.Min(p, s.Length);
            return s[start.._position];
        }

        /*
         * Otherwise no quoting character.  Scan till next whitespace, delimiter
         * or quote.  NB: at this point, *start is known not to be '\0',
         * whitespace, delim, or quote, so we will consume at least one character.
         */
        while (p < s.Length && !whitespace.Contains(s[p]) && !delim.Contains(s[p]) && !quote.Contains(s[p]))
            p++;
        _position = p;
        return s[start..p];
    }

    /// <summary>
    /// Gets the rest of the string, or <c>null</c> if there isn't any
    /// </summary>
    public string? Rest()
    {
        var result = s[_position..];
        _position = s.Length;
        return result.Length > 0 ? result : null;
    }

    /// <summary>
    /// Remove quotes from the string (<c>strip_quotes</c>)
    /// </summary>
    /// <remarks>
    /// Leading and trailing occurrences of 'quote' are removed; embedded double occurrences of 'quote' are reduced
    /// to single occurrences.
    /// </remarks>
    public static string StripQuotes(string source, char quote)
    {
        var result = new StringBuilder(source.Length);
        var src = 0;

        if (source.Length > 0 && source[0] == quote)
            src++; /* skip leading quote */

        for (; src < source.Length; src++)
        {
            if (source[src] == quote)
            {
                if (src + 1 == source.Length)
                    break; /* skip trailing quote */
                if (source[src + 1] == quote)
                    src++; /* process doubled quote */
            }
            result.Append(source[src]);
        }
        return result.ToString();
    }
}
