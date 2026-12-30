// Port of src/bin/psql/psqlscanslash.l of PostgreSQL 19
//
// Portions Copyright (c) 1996-2026, PostgreSQL Global Development Group
// Portions Copyright (c) 1994, Regents of the University of California
//
// See THIRD-PARTY-NOTICES.txt

// ReSharper disable StringLiteralTypo
// ReSharper disable CommentTypo

using Postgres.Tools.Net.Psql.Flex;
using static Postgres.Tools.Net.Psql.Scanner.PsqlStartCondition;

namespace Postgres.Tools.Net.Psql.Scanner;

internal sealed partial class PsqlScanner
{
    private static readonly FlexLexer<PsqlScanner, PsqlStartCondition> SlashLexer = CreateSlashLexer();

    /*
     * These variables do not need to be saved across calls.
     */
    private PsqlArgumentType _optionType;
    private char _optionQuote;
    private int _unquotedOptionChars;
    private int _backtickStartOffset;

    private static FlexLexer<PsqlScanner, PsqlStartCondition> CreateSlashLexer()
    {
        /*
         * Assorted character class definitions that should match psqlscan.l.
         */
        var lexer = new FlexLexer<PsqlScanner, PsqlStartCondition>(new Dictionary<string, string>
        {
            ["space"] = @"[ \t\n\r\f\v]",
            ["quote"] = "'",
            ["xeoctesc"] = @"[\\][0-7]{1,3}",
            ["xehexesc"] = @"[\\]x[0-9A-Fa-f]{1,2}",
            ["xqdouble"] = "{quote}{quote}",
            ["dquote"] = @"\""",
            ["variable_char"] = @"[A-Za-z\200-\377_0-9]",
            ["other"] = "."
        });

        /*
         * We don't really expect to be invoked in the INITIAL state in this
         * lexer; but if we are, just spit data to the output_buf until EOF.
         */
        Rule(INITIAL, @"{other}|\n", s => s.Echo());

        /*
         * Exclusive lexer states to handle backslash command lexing
         */

        #region xslashcmd

        /* command name ends at whitespace or backslash; eat all else */
        lexer.Add(xslashcmd, """
                             {space}|"\\"
                             """, EndArgument);
        Rule(xslashcmd, "{other}", s => s.Echo());

        #endregion

        #region xslashargstart

        /*
         * Discard any whitespace before argument, then go to xslasharg state.
         * An exception is that "|" is only special at start of argument, so we
         * check for it here.
         */
        Rule(xslashargstart, "{space}+", _ => { });
        Rule(xslashargstart, "\"|\"", s =>
        {
            if (s._optionType == PsqlArgumentType.FilePipe)
            {
                /* treat like whole-string case */
                s.Echo();
                s.Begin(xslashwholeline);
            }
            else
            {
                /* vertical bar is not special otherwise */
                s.YyLess(0);
                s.Begin(xslasharg);
            }
        });
        Rule(xslashargstart, "{other}", s =>
        {
            s.YyLess(0);
            s.Begin(xslasharg);
        });

        #endregion

        #region xslasharg

        /*
         * Default processing of text in a slash command's argument.
         *
         * Note: unquoted_option_chars counts the number of characters at the
         * end of the argument that were not subject to any form of quoting.
         * psql_scan_slash_option needs this to strip trailing semicolons safely.
         */

        /*
         * Unquoted space is end of arg; do not eat.  Likewise
         * backslash is end of command or next command, do not eat
         *
         * XXX this means we can't conveniently accept options
         * that include unquoted backslashes; therefore, option
         * processing that encourages use of backslashes is rather
         * broken.
         */
        lexer.Add(xslasharg, """
                             {space}|"\\"
                             """, EndArgument);

        Rule(xslasharg, "{quote}", s =>
        {
            s._optionQuote = '\'';
            s._unquotedOptionChars = 0;
            s.Begin(xslashquote);
        });

        Rule(xslasharg, "\"`\"", s =>
        {
            s._backtickStartOffset = s._outputBuf.Length;
            s._optionQuote = '`';
            s._unquotedOptionChars = 0;
            s.Begin(xslashbackquote);
        });

        Rule(xslasharg, "{dquote}", s =>
        {
            s.Echo();
            s._optionQuote = '"';
            s._unquotedOptionChars = 0;
            s.Begin(xslashdquote);
        });

        Rule(xslasharg, ":{variable_char}+", s =>
        {
            /* Possible psql variable substitution */
            s.SubstituteVariable();
            s._optionQuote = ':';
            s._unquotedOptionChars = 0;
        });

        Rule(xslasharg, ":'{variable_char}+'", s =>
        {
            s.EscapeVariable(PsqlScanQuoteType.SqlLiteral);
            s._optionQuote = ':';
            s._unquotedOptionChars = 0;
        });

        Rule(xslasharg, @":\""{variable_char}+\""", s =>
        {
            s.EscapeVariable(PsqlScanQuoteType.SqlIdentifier);
            s._optionQuote = ':';
            s._unquotedOptionChars = 0;
        });

        Rule(xslasharg, @":\{\?{variable_char}+\}", s => s.TestVariable());

        /* Throw back everything but the colon */
        Rule(xslasharg, ":'{variable_char}*", EchoColon);
        Rule(xslasharg, @":\""{variable_char}*", EchoColon);
        Rule(xslasharg, @":\{\?{variable_char}*", EchoColon);
        Rule(xslasharg, @":\{", EchoColon);

        Rule(xslasharg, "{other}", s =>
        {
            s._unquotedOptionChars++;
            s.Echo();
        });

        #endregion

        #region xslashquote

        /*
         * single-quoted text: copy literally except for '' and backslash
         * sequences
         */
        Rule(xslashquote, "{quote}", s => s.Begin(xslasharg));

        Rule(xslashquote, "{xqdouble}", s => s._outputBuf.Append('\''));

        Rule(xslashquote, """
                          "\\n"
                          """, s => s._outputBuf.Append('\n'));
        Rule(xslashquote, """
                          "\\t"
                          """, s => s._outputBuf.Append('\t'));
        Rule(xslashquote, """
                          "\\b"
                          """, s => s._outputBuf.Append('\b'));
        Rule(xslashquote, """
                          "\\r"
                          """, s => s._outputBuf.Append('\r'));
        Rule(xslashquote, """
                          "\\f"
                          """, s => s._outputBuf.Append('\f'));

        /* octal case */
        Rule(xslashquote, "{xeoctesc}", s => s._outputBuf.Append(unchecked((byte)Convert.ToInt32(Utf8String(s.YyText[1..]), 8))));
        /* hex case */
        Rule(xslashquote, "{xehexesc}", s => s._outputBuf.Append(Convert.ToByte(Utf8String(s.YyText[2..]), 16)));

        Rule(xslashquote, """
                          "\\".
                          """, s => s._outputBuf.Append(s.YyText[1]));

        Rule(xslashquote, @"{other}|\n", s => s.Echo());

        #endregion

        #region xslashbackquote

        /*
         * backticked text: copy everything until next backquote (expanding
         * variable references, but doing nought else), then evaluate.
         */
        Rule(xslashbackquote, "\"`\"", s =>
        {
            /* In an inactive \if branch, don't evaluate the command */
            if (s._conditionalStack.IsActive)
                s.EvaluateBacktick();
            s.Begin(xslasharg);
        });

        Rule(xslashbackquote, ":{variable_char}+", s => s.SubstituteVariable());
        Rule(xslashbackquote, ":'{variable_char}+'", s => s.EscapeVariable(PsqlScanQuoteType.ShellArgument));

        Rule(xslashbackquote, ":'{variable_char}*", s =>
        {
            /* Throw back everything but the colon */
            s.YyLess(1);
            s.Echo();
        });

        Rule(xslashbackquote, @"{other}|\n", s => s.Echo());

        #endregion

        #region xslashdquote

        /* double-quoted text: copy verbatim, including the double quotes */
        Rule(xslashdquote, "{dquote}", s =>
        {
            s.Echo();
            s.Begin(xslasharg);
        });

        Rule(xslashdquote, @"{other}|\n", s => s.Echo());

        #endregion

        #region xslashwholeline

        /* copy everything until end of input line */
        /* but suppress leading whitespace */
        Rule(xslashwholeline, "{space}+", s =>
        {
            if (s._outputBuf.Length > 0)
                s.Echo();
        });

        Rule(xslashwholeline, "{other}", s => s.Echo());

        #endregion

        #region xslashend

        /* at end of command, eat a double backslash, but not anything else */
        lexer.Add(xslashend, """
                             "\\\\"
                             """, s =>
        {
            s._startState = s._yyStart;
            return LexResult.Ok;
        });

        lexer.Add(xslashend, @"{other}|\n", EndArgument);

        #endregion

        return lexer;

        void Rule(PsqlStartCondition condition, string pattern, Action<PsqlScanner> action) =>
            lexer.Add(condition, pattern, s =>
            {
                action(s);
                return null;
            });

        static int? EndArgument(PsqlScanner s)
        {
            s.YyLess(0);
            s._startState = s._yyStart;
            return LexResult.Ok;
        }

        static void EchoColon(PsqlScanner s)
        {
            s.YyLess(1);
            s._unquotedOptionChars++;
            s.Echo();
        }
    }

    private readonly ConditionalStack _conditionalStack = conditionalStack;

    /// <summary>
    /// Emits the value of the variable in the token, or the token if the variable doesn't exist
    /// </summary>
    /// <remarks>
    /// The variable value is just emitted without any
    /// further examination.  This is consistent with the
    /// pre-8.0 code behavior, if not with the way that
    /// variables are handled outside backslash commands.
    /// Note that we needn't guard against recursion here.
    /// </remarks>
    private void SubstituteVariable()
    {
        var value = _callbacks.GetVariable(Utf8String(YyText[1..]), PsqlScanQuoteType.Plain);
        if (value != null)
            _outputBuf.Append(value);
        else
            Echo();
    }

    /// <summary>
    /// Scan the command name of a <c>psql</c> backslash command (<c>psql_scan_slash_command</c>)
    /// </summary>
    /// <remarks>
    /// This should be called after <see cref="Scan"/> returns <see cref="PsqlScanResult.Backslash"/>.
    /// It is assumed that the input has been consumed through the leading backslash.
    /// </remarks>
    public string ScanSlashCommand()
    {
        /* Build a local buffer that we'll return the data of */
        var mybuf = new ByteBuffer();

        /* Set current output target */
        _outputBuf = mybuf;

        /* Set lexer start state */
        _startState = xslashcmd;

        /* And lex. */
        YyLex(SlashLexer);

        /* There are no possible syntax errors in this lex state... */

        /*
         * In case the caller returns to using the regular SQL lexer, reselect the
         * appropriate initial state.
         */
        _startState = INITIAL;

        return mybuf.ToString();
    }

    /// <summary>
    /// Parse off the next argument for a backslash command (<c>psql_scan_slash_option</c>)
    /// </summary>
    /// <param name="type">
    /// What processing, if any, to perform on the option string;
    /// for example, if it's a SQL identifier, we want to downcase any unquoted letters
    /// </param>
    /// <param name="quote">0 if no quoting was found, else the last quote symbol used in the argument</param>
    /// <param name="semicolon">
    /// If <c>true</c>, unquoted trailing semicolon(s) that would otherwise be taken as part of the option string will be stripped
    /// </param>
    /// <returns>The argument, or <c>null</c> if there are no more arguments</returns>
    /// <exception cref="FormatException">
    /// The argument has unmatched quotes. <c>psql</c> logs an error, and then handles it as if there was no argument
    /// </exception>
    public string? ScanSlashOption(PsqlArgumentType type, out char quote, bool semicolon)
    {
        /* Build a local buffer that we'll return the data of */
        var mybuf = new ByteBuffer();

        /* Set up variables that will be used by yylex */
        _optionType = type;
        _optionQuote = '\0';
        _unquotedOptionChars = 0;

        /* Set current output target */
        _outputBuf = mybuf;

        /* Set lexer start state */
        _startState = type == PsqlArgumentType.WholeLine ? xslashwholeline : xslashargstart;

        /* And lex. */
        YyLex(SlashLexer);

        /* Save final state for a moment... */
        var finalState = _startState;

        /*
         * In case the caller returns to using the regular SQL lexer, reselect the
         * appropriate initial state.
         */
        _startState = INITIAL;

        quote = _optionQuote;

        switch (finalState)
        {
            case xslashargstart:
                /* empty arg */
                break;
            case xslasharg:
                /* Strip any unquoted trailing semicolons if requested */
                if (semicolon)
                {
                    while (_unquotedOptionChars-- > 0 && mybuf.Length > 0 && mybuf[mybuf.Length - 1] == ';')
                        mybuf.Length--;
                }

                /*
                 * If SQL identifier processing was requested, then we strip out
                 * excess double quotes and optionally downcase unquoted letters.
                 */
                if (type is PsqlArgumentType.SqlIdentifier or PsqlArgumentType.SqlIdentifierKeepCase)
                    mybuf = DequoteDowncaseIdentifier(mybuf, type != PsqlArgumentType.SqlIdentifierKeepCase);
                break;
            case xslashquote:
            case xslashbackquote:
            case xslashdquote:
                /* must have hit EOL inside quotes */
                throw new FormatException("unterminated quoted string");
            case xslashwholeline:
                /*
                 * In whole-line mode, we interpret semicolon = true as stripping
                 * trailing whitespace as well as semicolons; this gives the
                 * nearest equivalent to what semicolon = true does in normal
                 * mode.  Note there's no concept of quoting in this mode.
                 */
                if (semicolon)
                {
                    while (mybuf.Length > 0 && mybuf[mybuf.Length - 1] is (byte)';' or (byte)' ' or (>= (byte)'\t' and <= (byte)'\r'))
                        mybuf.Length--;
                }
                break;
            default:
                /* can't get here */
                throw new InvalidOperationException("invalid YY_START");
        }

        /*
         * An unquoted empty argument isn't possible unless we are at end of
         * command.  Return NULL instead.
         */
        if (mybuf.Length == 0 && quote == '\0')
            return null;

        /* Else return the completed string. */
        return mybuf.ToString();
    }

    /// <summary>
    /// Eat up any unused <c>\\</c> to complete a backslash command (<c>psql_scan_slash_command_end</c>)
    /// </summary>
    public void ScanSlashCommandEnd()
    {
        /* Set current output target */
        _outputBuf = new ByteBuffer(); /* we won't output anything */

        /* Set lexer start state */
        _startState = xslashend;

        /* And lex. */
        YyLex(SlashLexer);

        /* There are no possible errors in this lex state... */

        /*
         * We expect the caller to return to using the regular SQL lexer, so
         * reselect the appropriate initial state.
         */
        _startState = INITIAL;
    }

    /// <summary>
    /// Save current lexer state (<c>psql_scan_get_lex_state</c>)
    /// </summary>
    public PsqlScanStateSave GetLexState() =>
        new(_parenDepth, _beginDepth, _copyStdinCount, _initIdentsCount, _initIdents.ToArray());

    /// <summary>
    /// Restore lexer state to what it was when saved (<c>psql_scan_set_lex_state</c>)
    /// </summary>
    public void SetLexState(PsqlScanStateSave state)
    {
        _parenDepth = state.ParenDepth;
        _beginDepth = state.BeginDepth;
        _copyStdinCount = state.CopyStdinCount;
        _initIdentsCount = state.InitIdentsCount;
        state.InitIdents.CopyTo(_initIdents, 0);
    }

    /// <summary>
    /// De-quote and optionally downcase a SQL identifier (<c>dequote_downcase_identifier</c>)
    /// </summary>
    /// <remarks>
    /// Note that a string like FOO"BAR"BAZ will be converted to fooBARbaz;
    /// this is somewhat inconsistent with the SQL spec, which would have us
    /// parse it as several identifiers.  But for <c>psql</c>'s purposes, we want a
    /// string like "foo"."bar" to be treated as one option, so there's little
    /// choice; this routine doesn't get to change the token boundaries.
    /// </remarks>
    private static ByteBuffer DequoteDowncaseIdentifier(ByteBuffer str, bool downcase)
    {
        var result = new ByteBuffer();
        var inquotes = false;
        var span = str.Span;
        for (var cp = 0; cp < span.Length; cp++)
        {
            if (span[cp] == '"')
            {
                if (inquotes && cp + 1 < span.Length && span[cp + 1] == '"')
                {
                    /* Keep the first quote, remove the second */
                    result.Append(span[cp++]);
                }
                else
                    inquotes = !inquotes;
                /* Collapse out quote at *cp */
            }
            else
            {
                result.Append(downcase && !inquotes && char.IsAsciiLetterUpper((char)span[cp])
                    ? (byte)(span[cp] | 0x20)
                    : span[cp]);
            }
        }
        return result;
    }

    /// <summary>
    /// Evaluate a backticked substring of a slash command's argument (<c>evaluate_backtick</c>)
    /// </summary>
    /// <remarks>
    /// The portion of <c>output_buf</c> starting at <c>backtick_start_offset</c> is evaluated
    /// as a shell command and then replaced by the command's output.
    /// </remarks>
    private void EvaluateBacktick()
    {
        var cmd = Utf8String(_outputBuf.Span[_backtickStartOffset..]);
        var output = _callbacks.EvaluateBacktick(cmd);

        /* Now done with cmd, delete it from output_buf */
        _outputBuf.Length = _backtickStartOffset;

        /* strip any trailing newline (but only one) */
        if (output.EndsWith('\n'))
            output = output[..^1];
        _outputBuf.Append(output);
    }
}
