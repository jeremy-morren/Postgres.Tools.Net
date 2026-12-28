// Port of parse_slash_copy in src/bin/psql/copy.c of PostgreSQL 19. See THIRD-PARTY-NOTICES.txt

using System.Text;
using JetBrains.Annotations;

namespace Postgres.Tools.Net.Psql;

/// <summary>
/// The arguments of <c>\copy</c>
/// </summary>
[PublicAPI]
public sealed class PsqlCopyCommand
{
    private PsqlCopyCommand() {}

    /// <summary>Statement to execute: <c>COPY FROM STDIN</c> or <c>COPY TO STDOUT</c></summary>
    public required string Statement { get; init; }

    /// <summary>Whether data is copied to the database (<c>FROM</c>), rather than from it (<c>TO</c>)</summary>
    public required bool IsFrom { get; init; }

    /// <summary>File name, or shell command if <see cref="IsProgram"/>. <c>null</c> to copy from the script, or to the output</summary>
    public required string? File { get; init; }

    /// <summary>Whether <see cref="File"/> is a shell command</summary>
    public required bool IsProgram { get; init; }

    /// <summary>Whether to use the standard input or output of the process (<c>pstdin</c> or <c>pstdout</c>)</summary>
    public required bool IsStandardInputOutput { get; init; }

    /// <summary>
    /// parses \copy command line (<c>parse_slash_copy</c>)
    /// </summary>
    /// <remarks>
    /// The documented syntax is:
    /// <code>
    /// \copy tablename [(columnlist)] from|to filename [options]
    /// \copy ( query stmt ) to filename [options]
    /// </code>
    /// where 'filename' can be one of the following:
    /// <code>
    /// 'file path' | PROGRAM 'command' | stdin | stdout | pstdout | pstdout
    /// </code>
    /// An undocumented fact is that you can still write BINARY before the
    /// tablename; this is a hangover from the pre-7.3 syntax.  The options
    /// syntax varies across backend versions, but we avoid all that mess
    /// by just transmitting the stuff after the filename literally.
    /// </remarks>
    internal static PsqlCopyCommand Parse(string? args, bool standardStrings)
    {
        if (args == null)
            throw new PsqlCommandException("\\copy: arguments required");

        var nonstdBackslash = standardStrings ? '\0' : '\\';
        var tokenizer = new PsqlTokenizer(args, " \t\n\r");
        var beforeToFrom = new StringBuilder();
        var token = Next(".,()", "\"");

        /* The following can be removed when we drop 7.3 syntax support */
        if (IsKeyword("binary"))
        {
            beforeToFrom.Append(token);
            token = Next(".,()", "\"");
        }

        /* Handle COPY (query) case */
        if (token[0] == '(')
        {
            var parens = 1;
            while (parens > 0)
            {
                beforeToFrom.Append(' ').Append(token);
                token = Next("()", "\"'", nonstdBackslash, true);
                if (token[0] == '(')
                    parens++;
                else if (token[0] == ')')
                    parens--;
            }
        }

        beforeToFrom.Append(' ').Append(token);
        token = Next(".,()", "\"");

        if (token[0] == '.')
        {
            /* handle schema . table */
            beforeToFrom.Append(token);
            token = Next(".,()", "\"");
            beforeToFrom.Append(token);
            token = Next(".,()", "\"");
        }

        if (token[0] == '(')
        {
            /* handle parenthesized column list */
            while (true)
            {
                beforeToFrom.Append(' ').Append(token);
                token = Next("()", "\"");
                if (token[0] == ')')
                    break;
            }
            beforeToFrom.Append(' ').Append(token);
            token = Next(".,()", "\"");
        }

        bool from;
        if (IsKeyword("from"))
            from = true;
        else if (IsKeyword("to"))
            from = false;
        else
            throw Error(token);

        /* { 'filename' | PROGRAM 'command' | STDIN | STDOUT | PSTDIN | PSTDOUT } */
        token = Next(";", "'");
        string? file = null;
        var program = false;
        var psqlInOut = false;
        if (IsKeyword("program"))
        {
            token = Next(";", "'");
            /*
             * The shell command must be quoted. This isn't fool-proof, but
             * catches most quoting errors.
             */
            if (token[0] != '\'' || token.Length < 2 || token[^1] != '\'')
                throw Error(token);
            program = true;
            file = PsqlTokenizer.StripQuotes(token, '\'');
        }
        else if (IsKeyword("pstdin") || IsKeyword("pstdout"))
            psqlInOut = true;
        else if (!IsKeyword("stdin") && !IsKeyword("stdout"))
            /* filename can be optionally quoted */
            file = PsqlTokenizer.StripQuotes(token, '\'');

        return new PsqlCopyCommand
        {
            /* Collect the rest of the line (COPY options) */
            Statement = $"COPY {beforeToFrom} {(from ? "FROM STDIN" : "TO STDOUT")} {tokenizer.Rest()?.TrimStart()}",
            IsFrom = from,
            File = file,
            IsProgram = program,
            IsStandardInputOutput = psqlInOut
        };

        string Next(string delim, string quote, char escape = '\0', bool eStrings = false) =>
            tokenizer.Next(delim, quote, escape, eStrings) ?? throw Error(null);

        bool IsKeyword(string keyword) => token.Equals(keyword, StringComparison.OrdinalIgnoreCase);

        static PsqlCommandException Error(string? token) => new(token != null
            ? $"\\copy: parse error at \"{token}\""
            : "\\copy: parse error at end of line");
    }

    /// <summary>
    /// Gets whether a statement is <c>COPY TO STDOUT</c>, and the text after it
    /// </summary>
    /// <remarks>
    /// Not in PostgreSQL. psql handles the response of the server, but Npgsql requires calling a different method
    /// </remarks>
    internal static bool IsCopyToStdout(string statement) => TryGetOptions(statement, "to", out _);

    /// <summary>
    /// Gets whether <c>COPY FROM STDIN</c> specifies the encoding of its data
    /// </summary>
    internal static bool HasEncoding(string statement) =>
        TryGetOptions(statement, "from", out var options) && options.Contains("encoding", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Whether PostgreSQL ignores a character between tokens. It doesn't ignore whitespace that isn't ASCII
    /// </summary>
    internal static bool IsSpace(char c) => c is ' ' or (>= '\t' and <= '\r');

    /// <summary>
    /// Removes whitespace and comments before a statement
    /// </summary>
    internal static string RemoveLeadingComments(string statement)
    {
        var i = 0;
        while (i < statement.Length)
        {
            if (IsSpace(statement[i]))
                i++;
            else if (string.CompareOrdinal(statement, i, "--", 0, 2) == 0)
            {
                var end = statement.IndexOfAny(['\n', '\r'], i);
                i = end < 0 ? statement.Length : end + 1;
            }
            else if (string.CompareOrdinal(statement, i, "/*", 0, 2) == 0)
            {
                // These can be nested
                var depth = 0;
                do
                {
                    if (string.CompareOrdinal(statement, i, "/*", 0, 2) == 0)
                    {
                        depth++;
                        i += 2;
                    }
                    else if (string.CompareOrdinal(statement, i, "*/", 0, 2) == 0)
                    {
                        depth--;
                        i += 2;
                    }
                    else
                        i++;
                } while (depth > 0 && i < statement.Length);
            }
            else
                break;
        }
        return statement[i..];
    }

    private static bool TryGetOptions(string statement, string direction, out string options)
    {
        options = "";
        var tokenizer = new PsqlTokenizer(RemoveLeadingComments(statement), " \t\n\r\f\v");
        if (!"copy".Equals(tokenizer.Next("();", "\"'"), StringComparison.OrdinalIgnoreCase))
            return false;

        // Ignore column names and queries, which are in parentheses
        var depth = 0;
        var previous = "";
        while (tokenizer.Next("();", "\"'", eStrings: true) is { } token)
        {
            if (token == "(") depth++;
            else if (token == ")") depth--;
            else if (depth == 0
                     && previous.Equals(direction, StringComparison.OrdinalIgnoreCase)
                     && token.ToLowerInvariant() is "stdin" or "stdout")
            {
                options = tokenizer.Rest() ?? "";
                return true;
            }
            previous = depth == 0 ? token : "";
        }
        return false;
    }
}
