// Port of src/fe_utils/psqlscan.l of PostgreSQL 19
//
// Portions Copyright (c) 1996-2026, PostgreSQL Global Development Group
// Portions Copyright (c) 1994, Regents of the University of California
//
// See THIRD-PARTY-NOTICES.txt

// ReSharper disable StringLiteralTypo
// ReSharper disable CommentTypo

using System.Text;
using Postgres.Tools.Net.Psql.Flex;
using static Postgres.Tools.Net.Psql.Scanner.PsqlStartCondition;

namespace Postgres.Tools.Net.Psql.Scanner;

/*
 * This code is mainly concerned with determining where the end of a SQL
 * statement is: we are looking for semicolons that are not within quotes,
 * comments, or parentheses.  The most reliable way to handle this is to
 * borrow the backend's flex lexer rules, lock, stock, and barrel.  The rules
 * below are (except for a few) the same as the backend's, but their actions
 * are just ECHO whereas the backend's actions generally do other things.
 */
internal sealed partial class PsqlScanner
{
    private static readonly FlexLexer<PsqlScanner, PsqlStartCondition> SqlLexer = CreateSqlLexer();

    private static FlexLexer<PsqlScanner, PsqlStartCondition> CreateSqlLexer()
    {
        #region Definitions

        var lexer = new FlexLexer<PsqlScanner, PsqlStartCondition>(new Dictionary<string, string>
        {
            /*
             * In order to make the world safe for Windows and Mac clients as well as
             * Unix ones, we accept either \n or \r as a newline.  A DOS-style \r\n
             * sequence will be seen as two successive newlines, but that doesn't cause
             * any problems.  Comments that start with -- and extend to the next
             * newline are treated as equivalent to a single whitespace character.
             *
             * NOTE a fine point: if there is no newline following --, we will absorb
             * everything to the end of the input as a comment.  This is correct.  Older
             * versions of Postgres failed to recognize -- as a comment if the input
             * did not end with a newline.
             */
            ["space"] = @"[ \t\n\r\f\v]",
            ["non_newline_space"] = @"[ \t\f\v]",
            ["newline"] = @"[\n\r]",
            ["non_newline"] = @"[^\n\r]",

            ["comment"] = """("--"{non_newline}*)""",

            ["whitespace"] = "({space}+|{comment})",

            /*
             * SQL requires at least one newline in the whitespace separating
             * string literals that are to be concatenated.  Silly, but who are we
             * to argue?  Note that {whitespace_with_newline} should not have * after
             * it, whereas {whitespace} should generally have a * after it...
             */
            ["special_whitespace"] = "({space}+|{comment}{newline})",
            ["non_newline_whitespace"] = "({non_newline_space}|{comment})",
            ["whitespace_with_newline"] = "({non_newline_whitespace}*{newline}{special_whitespace}*)",

            ["quote"] = "'",
            /* If we see {quote} then {quotecontinue}, the quoted string continues */
            ["quotecontinue"] = "{whitespace_with_newline}{quote}",

            /*
             * {quotecontinuefail} is needed to avoid lexer backup when we fail to match
             * {quotecontinue}.  It might seem that this could just be {whitespace}*,
             * but if there's a dash after {whitespace_with_newline}, it must be consumed
             * to see if there's another dash --- which would start a {comment} and thus
             * allow continuation of the {quotecontinue} token.
             */
            ["quotecontinuefail"] = """{whitespace}*"-"?""",

            /* Bit string */
            ["xbstart"] = "[bB]{quote}",
            ["xbinside"] = "[^']*",

            /* Hexadecimal byte string */
            ["xhstart"] = "[xX]{quote}",
            ["xhinside"] = "[^']*",

            /* National character */
            ["xnstart"] = "[nN]{quote}",

            /* Quoted string that allows backslash escapes */
            ["xestart"] = "[eE]{quote}",
            ["xeinside"] = @"[^\\']+",
            ["xeescape"] = @"[\\][^0-7]",
            ["xeoctesc"] = @"[\\][0-7]{1,3}",
            ["xehexesc"] = @"[\\]x[0-9A-Fa-f]{1,2}",
            ["xeunicode"] = @"[\\](u[0-9A-Fa-f]{4}|U[0-9A-Fa-f]{8})",
            ["xeunicodefail"] = @"[\\](u[0-9A-Fa-f]{0,3}|U[0-9A-Fa-f]{0,7})",

            /* Extended quote
             * xqdouble implements embedded quote, ''''
             */
            ["xqstart"] = "{quote}",
            ["xqdouble"] = "{quote}{quote}",
            ["xqinside"] = "[^']+",

            /* $foo$ style quotes ("dollar quoting")
             * The quoted string starts with $foo$ where "foo" is an optional string
             * in the form of an identifier, except that it may not contain "$",
             * and extends to the first occurrence of an identical string.
             * There is *no* processing of the quoted text.
             *
             * {dolqfailed} is an error rule to avoid scanner backup when {dolqdelim}
             * fails to match its trailing "$".
             */
            ["dolq_start"] = @"[A-Za-z\200-\377_]",
            ["dolq_cont"] = @"[A-Za-z\200-\377_0-9]",
            ["dolqdelim"] = @"\$({dolq_start}{dolq_cont}*)?\$",
            ["dolqfailed"] = @"\${dolq_start}{dolq_cont}*",
            ["dolqinside"] = "[^$]+",

            /* Double quote
             * Allows embedded spaces and other special characters into identifiers.
             */
            ["dquote"] = @"\""",
            ["xdstart"] = "{dquote}",
            ["xdstop"] = "{dquote}",
            ["xddouble"] = "{dquote}{dquote}",
            ["xdinside"] = "[^\"]+",

            /* Quoted identifier with Unicode escapes */
            ["xuistart"] = "[uU]&{dquote}",

            /* Quoted string with Unicode escapes */
            ["xusstart"] = "[uU]&{quote}",

            /* error rule to avoid backup */
            ["xufailed"] = "[uU]&",

            /* C-style comments
             *
             * The "extended comment" syntax closely resembles allowable operator syntax.
             * The tricky part here is to get lex to recognize a string starting with
             * slash-star as a comment, when interpreting it as an operator would produce
             * a longer match --- remember lex will prefer a longer match!  Also, if we
             * have something like plus-slash-star, lex will think this is a 3-character
             * operator whereas we want to see it as a + operator and a comment start.
             * The solution is two-fold:
             * 1. append {op_chars}* to xcstart so that it matches as much text as
             *    {operator} would. Then the tie-breaker (first matching rule of same
             *    length) ensures xcstart wins.  We put back the extra stuff with yyless()
             *    in case it contains a star-slash that should terminate the comment.
             * 2. In the operator rule, check for slash-star within the operator, and
             *    if found throw it back with yyless().  This handles the plus-slash-star
             *    problem.
             * Dash-dash comments have similar interactions with the operator rule.
             */
            ["xcstart"] = @"\/\*{op_chars}*",
            ["xcstop"] = @"\*+\/",
            ["xcinside"] = "[^*/]+",

            ["ident_start"] = @"[A-Za-z\200-\377_]",
            ["ident_cont"] = @"[A-Za-z\200-\377_0-9\$]",

            ["identifier"] = "{ident_start}{ident_cont}*",

            /* Assorted special-case operators and operator-like tokens */
            ["typecast"] = "\"::\"",
            ["dot_dot"] = @"\.\.",
            ["colon_equals"] = "\":=\"",

            /*
             * These operator-like tokens (unlike the above ones) also match the {operator}
             * rule, which means that they might be overridden by a longer match if they
             * are followed by a comment start or a + or - character.
             */
            ["equals_greater"] = "\"=>\"",
            ["less_equals"] = "\"<=\"",
            ["greater_equals"] = "\">=\"",
            ["less_greater"] = "\"<>\"",
            ["not_equals"] = "\"!=\"",

            /*
             * "self" is the set of chars that should be returned as single-character
             * tokens.  "op_chars" is the set of chars that can make up "Op" tokens,
             * which can be one or more characters long (but if a single-char token
             * appears in the "self" set, it is not to be returned as an Op).  Note
             * that the sets overlap, but each has some chars that are not in the other.
             */
            ["self"] = @"[,()\[\].;\:\+\-\*\/\%\^\<\>\=]",
            ["op_chars"] = @"[\~\!\@\#\^\&\|\`\?\+\-\*\/\%\<\>\=]",
            ["operator"] = "{op_chars}+",

            /*
             * Numbers
             *
             * {numericfail} is used because we would like "1..10" to lex as 1, dot_dot, 10.
             *
             * {realfail} is added to prevent the need for scanner
             * backup when the {real} rule fails to match completely.
             */
            ["decdigit"] = "[0-9]",
            ["hexdigit"] = "[0-9A-Fa-f]",
            ["octdigit"] = "[0-7]",
            ["bindigit"] = "[0-1]",

            ["decinteger"] = "{decdigit}(_?{decdigit})*",
            ["hexinteger"] = "0[xX](_?{hexdigit})+",
            ["octinteger"] = "0[oO](_?{octdigit})+",
            ["bininteger"] = "0[bB](_?{bindigit})+",

            ["hexfail"] = "0[xX]_?",
            ["octfail"] = "0[oO]_?",
            ["binfail"] = "0[bB]_?",

            ["numeric"] = @"(({decinteger}\.{decinteger}?)|(\.{decinteger}))",
            ["numericfail"] = @"{decinteger}\.\.",

            ["real"] = "({decinteger}|{numeric})[Ee][-+]?{decinteger}",
            ["realfail"] = "({decinteger}|{numeric})[Ee][-+]",

            /* Positional parameters don't accept underscores. */
            ["param"] = @"\${decdigit}+",

            /*
             * An identifier immediately following an integer literal is disallowed because
             * in some cases it's ambiguous what is meant.
             */
            ["integer_junk"] = "{decinteger}{identifier}",
            ["numeric_junk"] = "{numeric}{identifier}",
            ["real_junk"] = "{real}{identifier}",
            ["param_junk"] = @"\${decdigit}+{identifier}",

            /* psql-specific: characters allowed in variable names */
            ["variable_char"] = @"[A-Za-z\200-\377_0-9]",

            ["other"] = ".",
        });

        #endregion

        #region Rules

        /*
         * Dollar quoted strings are totally opaque, and no escaping is done on them.
         * Other quoted strings must allow some special characters such as single-quote
         *  and newline.
         * Note that xcstart must appear before operator, as explained above!
         *  Also whitespace (comment) must appear before operator.
         */

        Rule(INITIAL, "{whitespace}", s =>
        {
            /*
             * Note that the whitespace rule includes both true
             * whitespace and single-line ("--" style) comments.
             * We suppress whitespace until we have collected some
             * non-whitespace data.  (This interacts with some
             * decisions in MainLoop(); see there for details.)
             */
            if (s._outputBuf.Length > 0)
                s.Echo();
        });

        Rule(INITIAL, "{xcstart}", s =>
        {
            s._xcDepth = 0;
            s.Begin(xc);
            /* Put back any characters past slash-star; see above */
            s.YyLess(2);
            s.Echo();
        });

        Rule(xc, "{xcstart}", s =>
        {
            s._xcDepth++;
            /* Put back any characters past slash-star; see above */
            s.YyLess(2);
            s.Echo();
        });

        Rule(xc, "{xcstop}", s =>
        {
            if (s._xcDepth <= 0)
                s.Begin(INITIAL);
            else
                s._xcDepth--;
            s.Echo();
        });

        Rule(xc, "{xcinside}", s => s.Echo());
        Rule(xc, "{op_chars}", s => s.Echo());
        Rule(xc, @"\*+", s => s.Echo());

        Rule(INITIAL, "{xbstart}", s =>
        {
            s.Begin(xb);
            s.Echo();
        });
        Rule(xh, "{xhinside}", s => s.Echo());
        Rule(xb, "{xbinside}", s => s.Echo());

        Rule(INITIAL, "{xhstart}", s =>
        {
            s.Begin(xh);
            s.Echo();
        });

        Rule(INITIAL, "{xnstart}", s =>
        {
            s.YyLess(1); /* eat only 'n' this time */
            s.Echo();
        });

        Rule(INITIAL, "{xqstart}", s =>
        {
            s.Begin(s._stdStrings ? xq : xe);
            s.Echo();
        });
        Rule(INITIAL, "{xestart}", s =>
        {
            s.Begin(xe);
            s.Echo();
        });
        Rule(INITIAL, "{xusstart}", s =>
        {
            s.Begin(xus);
            s.Echo();
        });

        Rules([xb, xh, xq, xe, xus], "{quote}", s =>
        {
            /*
             * When we are scanning a quoted string and see an end
             * quote, we must look ahead for a possible continuation.
             * If we don't see one, we know the end quote was in fact
             * the end of the string.  To reduce the lexer table size,
             * we use a single "xqs" state to do the lookahead for all
             * types of strings.
             */
            s._stateBeforeStrStop = s._yyStart;
            s.Begin(xqs);
            s.Echo();
        });
        Rule(xqs, "{quotecontinue}", s =>
        {
            /*
             * Found a quote continuation, so return to the in-quote
             * state and continue scanning the literal.  Nothing is
             * added to the literal's contents.
             */
            s.Begin(s._stateBeforeStrStop);
            s.Echo();
        });
        Rule(xqs, "{quotecontinuefail}", QuoteContinueFail);
        Rule(xqs, "{other}", QuoteContinueFail);

        Rules([xq, xe, xus], "{xqdouble}", s => s.Echo());
        Rules([xq, xus], "{xqinside}", s => s.Echo());
        Rule(xe, "{xeinside}", s => s.Echo());
        Rule(xe, "{xeunicode}", s => s.Echo());
        Rule(xe, "{xeunicodefail}", s => s.Echo());
        Rule(xe, "{xeescape}", s => s.Echo());
        Rule(xe, "{xeoctesc}", s => s.Echo());
        Rule(xe, "{xehexesc}", s => s.Echo());
        /* This is only needed for \ just before EOF */
        Rule(xe, ".", s => s.Echo());

        Rule(INITIAL, "{dolqdelim}", s =>
        {
            s._dolqStart = s.YyText.ToArray();
            s.Begin(xdolq);
            s.Echo();
        });
        Rule(INITIAL, "{dolqfailed}", s =>
        {
            /* throw back all but the initial "$" */
            s.YyLess(1);
            s.Echo();
        });
        Rule(xdolq, "{dolqdelim}", s =>
        {
            if (s.YyText.SequenceEqual(s._dolqStart))
            {
                s._dolqStart = null;
                s.Begin(INITIAL);
            }
            else
            {
                /*
                 * When we fail to match $...$ to dolqstart, transfer
                 * the $... part to the output, but put back the final
                 * $ for rescanning.  Consider $delim$...$junk$delim$
                 */
                s.YyLess(s._yyLeng - 1);
            }
            s.Echo();
        });
        Rule(xdolq, "{dolqinside}", s => s.Echo());
        Rule(xdolq, "{dolqfailed}", s => s.Echo());
        /* This is only needed for $ inside the quoted text */
        Rule(xdolq, ".", s => s.Echo());

        Rule(INITIAL, "{xdstart}", s =>
        {
            s.Begin(xd);
            s.Echo();
        });
        Rule(INITIAL, "{xuistart}", s =>
        {
            s.Begin(xui);
            s.Echo();
        });
        Rule(xd, "{xdstop}", s =>
        {
            s.Begin(INITIAL);
            s.Echo();
        });
        Rule(xui, "{dquote}", s =>
        {
            s.Begin(INITIAL);
            s.Echo();
        });
        Rules([xd, xui], "{xddouble}", s => s.Echo());
        Rules([xd, xui], "{xdinside}", s => s.Echo());

        Rule(INITIAL, "{xufailed}", s =>
        {
            /* throw back all but the initial u/U */
            s.YyLess(1);
            s.Echo();
        });

        Rule(INITIAL, "{typecast}", s => s.Echo());
        Rule(INITIAL, "{dot_dot}", s => s.Echo());
        Rule(INITIAL, "{colon_equals}", s => s.Echo());
        Rule(INITIAL, "{equals_greater}", s => s.Echo());
        Rule(INITIAL, "{less_equals}", s => s.Echo());
        Rule(INITIAL, "{greater_equals}", s => s.Echo());
        Rule(INITIAL, "{less_greater}", s => s.Echo());
        Rule(INITIAL, "{not_equals}", s => s.Echo());

        /*
         * These rules are specific to psql --- they implement parenthesis
         * counting and detection of command-ending semicolon.  These must
         * appear before the {self} rule so that they take precedence over it.
         */

        Rule(INITIAL, "\"(\"", s =>
        {
            s._parenDepth++;
            s.Echo();
        });

        Rule(INITIAL, "\")\"", s =>
        {
            if (s._parenDepth > 0)
                s._parenDepth--;
            s.Echo();
        });

        lexer.Add(INITIAL, "\";\"", s =>
        {
            s.Echo();
            if (s._parenDepth == 0 && s._beginDepth == 0)
            {
                /* Remember if this subcommand was COPY FROM STDIN */
                if (s.IsCopyFromStdin())
                    s._copyStdinCount++;
                /* Terminate lexing temporarily */
                s._startState = s._yyStart;
                s._initIdentsCount = 0;
                return LexResult.Semicolon;
            }
            return null;
        });

        /*
         * psql-specific rules to handle backslash commands and variable
         * substitution.  We want these before {self}, also.
         */

        Rule(INITIAL, """
                      "\\"[;:]
                      """, s =>
        {
            /* Force a semi-colon or colon into the query buffer */
            s._outputBuf.Append(s.YyText[1]);
            /* Reset BEGIN/END/COPY tracking if semi at outer level */
            if (s.YyText[1] == ';' && s._parenDepth == 0 && s._beginDepth == 0)
            {
                /* Remember if this subcommand was COPY FROM STDIN */
                if (s.IsCopyFromStdin())
                    s._copyStdinCount++;
                s._initIdentsCount = 0;
                s.CommandSeparators.Add(s._outputBuf.Length); // Not in PostgreSQL
            }
        });

        lexer.Add(INITIAL, """
                           "\\"
                           """, s =>
        {
            /* Terminate lexing temporarily */
            s._startState = s._yyStart;
            return LexResult.Backslash;
        });

        Rule(INITIAL, ":{variable_char}+", s =>
        {
            /* Possible psql variable substitution */
            var varname = Utf8String(s.YyText[1..]);
            var value = s._callbacks.GetVariable(varname, PsqlScanQuoteType.Plain);

            if (value != null)
            {
                /* It is a variable, check for recursion */
                if (s._bufferStack.Any(b => b.VariableName == varname))
                {
                    /* Recursive expansion --- don't go there */
                    s._callbacks.Warn($"skipping recursive expansion of variable \"{varname}\"");
                    /* Instead copy the string as is */
                    s.Echo();
                }
                else
                {
                    /* OK, perform substitution */
                    s._bufferStack.Push(new ScanBuffer(ByteBuffer.Utf8.GetBytes(value), varname));
                }
            }
            else
            {
                /*
                 * if the variable doesn't exist we'll copy the string
                 * as is
                 */
                s.Echo();
            }
        });

        Rule(INITIAL, ":'{variable_char}+'", s => s.EscapeVariable(PsqlScanQuoteType.SqlLiteral));
        Rule(INITIAL, @":\""{variable_char}+\""", s => s.EscapeVariable(PsqlScanQuoteType.SqlIdentifier));
        Rule(INITIAL, @":\{\?{variable_char}+\}", s => s.TestVariable());

        /*
         * These rules just avoid the need for scanner backup if one of the
         * three rules above fails to match completely.
         */

        /* Throw back everything but the colon */
        Rule(INITIAL, ":'{variable_char}*", EchoColon);
        Rule(INITIAL, @":\""{variable_char}*", EchoColon);
        Rule(INITIAL, @":\{\?{variable_char}*", EchoColon);
        Rule(INITIAL, @":\{", EchoColon);

        /*
         * Back to backend-compatible rules.
         */

        Rule(INITIAL, "{self}", s => s.Echo());

        Rule(INITIAL, "{operator}", s =>
        {
            /*
             * Check for embedded slash-star or dash-dash; those
             * are comment starts, so operator must stop there.
             * Note that slash-star or dash-dash at the first
             * character will match a prior rule, not this one.
             */
            var yytext = s.YyText;
            var nchars = s._yyLeng;
            var slashstar = yytext.IndexOf("/*"u8);
            var dashdash = yytext.IndexOf("--"u8);

            if (slashstar >= 0 && dashdash >= 0)
            {
                /* if both appear, take the first one */
                if (slashstar > dashdash)
                    slashstar = dashdash;
            }
            else if (slashstar < 0)
                slashstar = dashdash;
            if (slashstar >= 0)
                nchars = slashstar;

            /*
             * For SQL compatibility, '+' and '-' cannot be the
             * last char of a multi-char operator unless the operator
             * contains chars that are not in SQL operators.
             * The idea is to lex '=-' as two operators, but not
             * to forbid operator names like '?-' that could not be
             * sequences of SQL operators.
             */
            if (nchars > 1 && yytext[nchars - 1] is (byte)'+' or (byte)'-')
            {
                if (yytext[..(nchars - 1)].IndexOfAny("~!@#^&|`?%"u8) < 0)
                {
                    /*
                     * didn't find a qualifying character, so remove
                     * all trailing [+-]
                     */
                    do
                    {
                        nchars--;
                    } while (nchars > 1 && yytext[nchars - 1] is (byte)'+' or (byte)'-');
                }
            }

            if (nchars < s._yyLeng)
            {
                /* Strip the unwanted chars from the token */
                s.YyLess(nchars);
            }
            s.Echo();
        });

        Rule(INITIAL, "{param}", s => s.Echo());
        Rule(INITIAL, "{param_junk}", s => s.Echo());

        Rule(INITIAL, "{decinteger}", s => s.Echo());
        Rule(INITIAL, "{hexinteger}", s => s.Echo());
        Rule(INITIAL, "{octinteger}", s => s.Echo());
        Rule(INITIAL, "{bininteger}", s => s.Echo());
        Rule(INITIAL, "{hexfail}", s => s.Echo());
        Rule(INITIAL, "{octfail}", s => s.Echo());
        Rule(INITIAL, "{binfail}", s => s.Echo());
        Rule(INITIAL, "{numeric}", s => s.Echo());
        Rule(INITIAL, "{numericfail}", s =>
        {
            /* throw back the .., and treat as integer */
            s.YyLess(s._yyLeng - 2);
            s.Echo();
        });
        Rule(INITIAL, "{real}", s => s.Echo());
        Rule(INITIAL, "{realfail}", s => s.Echo());
        Rule(INITIAL, "{integer_junk}", s => s.Echo());
        Rule(INITIAL, "{numeric_junk}", s => s.Echo());
        Rule(INITIAL, "{real_junk}", s => s.Echo());

        Rule(INITIAL, "{identifier}", s =>
        {
            s.TrackIdentifier(s.YyText);
            s.Echo();
        });

        Rule(INITIAL, "{other}", s => s.Echo());

        #endregion

        return lexer;

        void Rule(PsqlStartCondition condition, string pattern, Action<PsqlScanner> action) =>
            Rules([condition], pattern, action);

        void Rules(PsqlStartCondition[] conditions, string pattern, Action<PsqlScanner> action) =>
            lexer.Add(conditions, pattern, s =>
            {
                action(s);
                return null;
            });

        static void QuoteContinueFail(PsqlScanner s)
        {
            /*
             * Failed to see a quote continuation.  Throw back
             * everything after the end quote, and handle the string
             * according to the state we were in previously.
             */
            s.YyLess(0);
            s.Begin(INITIAL);
            /* There's nothing to echo ... */
        }

        static void EchoColon(PsqlScanner s)
        {
            s.YyLess(1);
            s.Echo();
        }
    }

    private readonly PsqlScanCallbacks _callbacks = callbacks;

    private static string Utf8String(ReadOnlySpan<byte> bytes) => ByteBuffer.Utf8.GetString(bytes);

    private static bool EqualsIgnoreCase(ReadOnlySpan<byte> left, ReadOnlySpan<byte> right) => Ascii.EqualsIgnoreCase(left, right);

    /// <summary>
    /// Record the first few keywords/identifiers of a statement in <see cref="_initIdents"/> (<c>psqlscan_record_initial_keyword</c>)
    /// </summary>
    /// <remarks>
    /// We record the interesting keywords using their first character, which works so long as those are all different.
    /// </remarks>
    private void RecordInitialKeyword(ReadOnlySpan<byte> identifier)
    {
        if (_initIdentsCount >= _initIdents.Length)
            return;

        /*
         * What we need to recognize is CREATE [OR REPLACE] FUNCTION/PROCEDURE.
         * We record these keywords in lower case.  We also need to recognize
         * COPY ... FROM STDIN.  (Note: the backend grammar doesn't
         * distinguish STDIN from STDOUT, so we should not do so here either.)
         * We record these keywords in upper case, to avoid conflicting with
         * the first set.
         */
        if (EqualsIgnoreCase(identifier, "create"u8) ||
            EqualsIgnoreCase(identifier, "function"u8) ||
            EqualsIgnoreCase(identifier, "procedure"u8) ||
            EqualsIgnoreCase(identifier, "or"u8) ||
            EqualsIgnoreCase(identifier, "replace"u8))
            _initIdents[_initIdentsCount] = (byte)(identifier[0] | 0x20); /* lower case */
        else if (EqualsIgnoreCase(identifier, "copy"u8) ||
                 EqualsIgnoreCase(identifier, "from"u8) ||
                 EqualsIgnoreCase(identifier, "stdin"u8) ||
                 EqualsIgnoreCase(identifier, "stdout"u8))
            _initIdents[_initIdentsCount] = (byte)(identifier[0] & ~0x20); /* upper case */
        /* For other keywords or identifiers, leave '\0' in the array entry */
        _initIdentsCount++;
    }

    /// <summary>
    /// Does the current input match <c>CREATE [OR REPLACE] {FUNCTION|PROCEDURE}</c>? (<c>psqlscan_is_create_routine</c>)
    /// </summary>
    private bool IsCreateRoutine() =>
        _initIdents[0] == 'c' &&
        (_initIdents[1] == 'f' || _initIdents[1] == 'p' ||
         (_initIdents[1] == 'o' && _initIdents[2] == 'r' &&
          (_initIdents[3] == 'f' || _initIdents[3] == 'p')));

    /// <summary>
    /// Does the current input match <c>COPY ... FROM STDIN</c>? (<c>psqlscan_is_copy_from_stdin</c>)
    /// </summary>
    private bool IsCopyFromStdin()
    {
        /*
         * The first word must be COPY, but after that there could be up to four
         * identifiers (BINARY database.schema.table) before FROM.  Since some of
         * the words we track are not reserved words, don't assume the intervening
         * array entries are '\0'.  Life is simplified here by the fact that
         * TrackIdentifier ignores everything within parens: we won't
         * see column lists nor the query in COPY (query).
         */
        if (_initIdents[0] != 'C')
            return false;
        for (var i = 1; i < _initIdents.Length - 1; i++)
        {
            /* Scan to find FROM; if not seen within range, it's not valid COPY */
            if (_initIdents[i] != 'F')
                continue;
            /* It's COPY FROM STDIN only if the next word is STDIN */
            return _initIdents[i + 1] == 'S';
        }
        return false;
    }

    /// <summary>
    /// This function is called each time the lexer recognizes an unquoted identifier (<c>psqlscan_track_identifier</c>)
    /// </summary>
    /// <remarks>
    /// <para>
    /// 1. Track whether we are inside <c>BEGIN .. END</c> in a function definition,
    /// so that semicolons contained therein don't terminate the whole statement.
    /// Short of writing a full parser here, the following heuristic should work.
    /// We track whether the beginning of the statement matches <c>CREATE [OR REPLACE] {FUNCTION|PROCEDURE}</c>.
    /// If so, count <c>BEGIN</c> and <c>END</c> pairs. We also have to account for <c>CASE ... END</c>.
    /// </para>
    /// <para>
    /// 2. Record enough information for <see cref="IsCopyFromStdin"/> to recognize <c>COPY FROM STDIN</c> commands.
    /// </para>
    /// </remarks>
    private void TrackIdentifier(ReadOnlySpan<byte> identifier)
    {
        /* None of this needs to happen when we're inside parentheses */
        if (_parenDepth != 0)
            return;

        /* Reset all my state at the start of each new statement */
        if (_initIdentsCount == 0)
            Array.Clear(_initIdents, 0, _initIdents.Length);

        /* Record initial keywords if _initIdentsCount is small enough */
        RecordInitialKeyword(identifier);

        /*
         * Track BEGIN/CASE/END only when within an appropriate statement.
         */
        if (IsCreateRoutine())
        {
            if (EqualsIgnoreCase(identifier, "begin"u8))
                _beginDepth++;
            else if (EqualsIgnoreCase(identifier, "case"u8))
            {
                /*
                 * CASE also ends with END.  We only need to track this if we are
                 * already inside a BEGIN.
                 */
                if (_beginDepth >= 1)
                    _beginDepth++;
            }
            else if (EqualsIgnoreCase(identifier, "end"u8))
            {
                if (_beginDepth > 0)
                    _beginDepth--;
            }
        }
    }

    /// <summary>
    /// Set up to perform lexing of the given input line (<c>psql_scan_setup</c>)
    /// </summary>
    /// <param name="line">Text to scan. Must not be altered until after <see cref="Finish"/> is called</param>
    /// <param name="stdStrings">Whether <c>standard_conforming_strings</c> is on</param>
    public void Setup(ReadOnlyMemory<byte> line, bool stdStrings)
    {
        /* Mustn't be scanning already */
        if (_scanBuf != null || _bufferStack.Count > 0)
            throw new InvalidOperationException("Already scanning");

        /* Save standard-strings flag as well */
        _stdStrings = stdStrings;
        _scanBuf = new ScanBuffer(line, null);
    }

    /// <summary>
    /// Do lexical analysis of SQL command text (<c>psql_scan</c>)
    /// </summary>
    /// <remarks>
    /// The text previously passed to <see cref="Setup"/> is scanned, and appended
    /// (possibly with transformation) to <paramref name="queryBuf"/>.
    /// </remarks>
    public PsqlScanResult Scan(ByteBuffer queryBuf)
    {
        /* Set current output target */
        _outputBuf = queryBuf;

        /* And lex. */
        var lexresult = YyLex(SqlLexer);

        /*
         * Check termination state and return appropriate result info.
         */
        switch (lexresult)
        {
            case LexResult.EndOfInput: /* end of input */
                switch (_startState)
                {
                    case INITIAL:
                    case xqs: /* we treat this like INITIAL */
                        if (_parenDepth > 0)
                            return PsqlScanResult.Incomplete;
                        if (_beginDepth > 0)
                            return PsqlScanResult.Incomplete;
                        if (queryBuf.Length > 0)
                            return PsqlScanResult.EndOfLine;
                        /* never bother to send an empty buffer */
                        return PsqlScanResult.Incomplete;
                    default:
                        return PsqlScanResult.Incomplete;
                }
            case LexResult.Semicolon: /* semicolon */
                return PsqlScanResult.Semicolon;
            case LexResult.Backslash: /* backslash */
                return PsqlScanResult.Backslash;
            default:
                /* can't get here */
                throw new InvalidOperationException("invalid yylex result");
        }
    }

    /// <summary>
    /// Scans a query again that was sent before, to restore the state for <see cref="CountCopyFromStdin"/>
    /// </summary>
    /// <remarks>
    /// <c>psql</c> instead does this in <c>ExecQueryAndProcessResults</c>. Variables were already substituted, so aren't here
    /// </remarks>
    public void Rescan(ByteBuffer query, ByteBuffer queryBuf)
    {
        var scanner = new PsqlScanner(new PsqlScanCallbacks
        {
            GetVariable = (_, _) => null,
            EvaluateBacktick = _ => "",
            Warn = _ => { }
        }, new ConditionalStack());
        scanner.Setup(query.Memory, _stdStrings);
        scanner.Scan(new ByteBuffer());

        queryBuf.Append(query.Span);
        Reset();
        _copyStdinCount = scanner.CountCopyFromStdin();
    }

    /// <summary>
    /// Clean up after scanning a string (<c>psql_scan_finish</c>)
    /// </summary>
    /// <remarks>
    /// This flushes any unread input. Note however that this does not reset the lexer scan state;
    /// that can be done by <see cref="Reset"/>, which is an orthogonal operation.
    /// </remarks>
    public void Finish()
    {
        /* Drop any incomplete variable expansions. */
        _bufferStack.Clear();

        /* Done with the outer scan buffer, too */
        _scanBuf = null;
    }

    /// <summary>
    /// Reset lexer scanning state to start conditions (<c>psql_scan_reset</c>)
    /// </summary>
    /// <remarks>
    /// This is appropriate for executing <c>\r</c> <c>psql</c> commands (or any other time that we discard the
    /// prior contents of <c>query_buf</c>).  Do not call this between <see cref="Scan"/>
    /// calls that are scanning successive chunks of a single query string;
    /// do call it when preparing to process a new query string.
    /// </remarks>
    public void Reset()
    {
        _startState = INITIAL;
        _parenDepth = 0;
        _xcDepth = 0; /* not really necessary */
        _dolqStart = null;
        _beginDepth = 0;
        _copyStdinCount = 0;
        _initIdentsCount = 0;
        CommandSeparators.Clear();
    }

    /// <summary>
    /// Return the number of <c>COPY ... FROM STDIN</c> commands in the input string (<c>psql_scan_count_copy_from_stdin</c>)
    /// </summary>
    /// <remarks>
    /// This should be called only after we've finished parsing a complete string and are ready to send it to the backend.
    /// </remarks>
    public int CountCopyFromStdin()
    {
        if (_initIdentsCount > 0)
        {
            /* Count any COPY FROM STDIN following the last semicolon */
            if (IsCopyFromStdin())
                _copyStdinCount++;
            /* ... but do so only once */
            _initIdentsCount = 0;
        }
        return _copyStdinCount;
    }

    /// <summary>
    /// Return <c>true</c> if lexer is currently in an "inside quotes" state (<c>psql_scan_in_quote</c>)
    /// </summary>
    /// <remarks>
    /// This is pretty grotty but is needed to preserve the old behavior
    /// that mainloop.c drops blank lines not inside quotes without even echoing them.
    /// </remarks>
    public bool InQuote => _startState != INITIAL && _startState != xqs;

    /// <summary>
    /// process <c>:'VARIABLE'</c> or <c>:"VARIABLE"</c> (<c>psqlscan_escape_variable</c>)
    /// </summary>
    /// <remarks>
    /// If the variable name is found, escape its value using the appropriate
    /// quoting method and emit the value to <c>output_buf</c>.  (Since the result is
    /// surely quoted, there is never any reason to rescan it.)	If we don't
    /// find the variable or escaping fails, emit the token as-is.
    /// </remarks>
    private void EscapeVariable(PsqlScanQuoteType quote)
    {
        /* Variable lookup. */
        var value = _callbacks.GetVariable(Utf8String(YyText[2..^1]), quote);
        if (value != null)
            /* Emit the suitably-escaped value */
            _outputBuf.Append(value);
        else
            /* Emit original token as-is */
            Echo();
    }

    /// <summary>
    /// process <c>:{?VARIABLE}</c> (<c>psqlscan_test_variable</c>)
    /// </summary>
    private void TestVariable()
    {
        var value = _callbacks.GetVariable(Utf8String(YyText[3..^1]), PsqlScanQuoteType.Plain);
        _outputBuf.Append(value != null ? "TRUE" : "FALSE");
    }
}
