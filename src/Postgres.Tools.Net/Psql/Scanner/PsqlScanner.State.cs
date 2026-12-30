using Postgres.Tools.Net.Psql.Flex;

namespace Postgres.Tools.Net.Psql.Scanner;

/// <summary>
/// Lexer for <c>psql</c> scripts. Finds the end of SQL commands, and backslash commands
/// </summary>
/// <remarks>
/// <para>
/// This is a port of the <c>psql</c> lexers of PostgreSQL 19 (<c>src/fe_utils/psqlscan.l</c> and <c>src/bin/psql/psqlscanslash.l</c>).
/// The definitions, patterns, and order of the rules are the same, so that changes in PostgreSQL can be applied here.
/// </para>
/// <para>
/// The input must be UTF-8, so the handling of client encodings where bytes of a multibyte character can look like ASCII
/// (<c>safe_encoding</c>) isn't ported. <c>psql_scan_get_location</c> isn't either, since <c>psql</c> doesn't use it.
/// </para>
/// </remarks>
internal sealed partial class PsqlScanner(PsqlScanCallbacks callbacks, ConditionalStack conditionalStack)
{
    /// <summary>
    /// A buffer to scan: a line, or the value of a variable
    /// </summary>
    private sealed class ScanBuffer(ReadOnlyMemory<byte> data, string? variableName)
    {
        public readonly ReadOnlyMemory<byte> Data = data;

        /// <summary>name of variable providing data, or <c>NULL</c></summary>
        public readonly string? VariableName = variableName;

        public int Position;
    }

    /// <summary>current output buffer</summary>
    private ByteBuffer _outputBuf = new();

    /// <summary>stack of variable expansion buffers</summary>
    private readonly Stack<ScanBuffer> _bufferStack = new();

    /// <summary>outer-level input buffer</summary>
    private ScanBuffer? _scanBuf;

    /// <summary>are string literals standard?</summary>
    private bool _stdStrings;

    // All this state lives across successive input lines, until explicitly reset by Reset().
    // _startState is adopted by YyLex() on entry, and updated with its finishing state on exit.

    /// <summary>YyLex's starting/finishing state</summary>
    private PsqlStartCondition _startState = PsqlStartCondition.INITIAL;

    /// <summary>start cond. before end quote</summary>
    private PsqlStartCondition _stateBeforeStrStop;

    /// <summary>depth of nesting in parentheses</summary>
    private int _parenDepth;

    /// <summary>depth of nesting in slash-star comments</summary>
    private int _xcDepth;

    /// <summary>current <c>$foo$</c> quote start string</summary>
    private byte[]? _dolqStart;

    // State used to track boundaries of BEGIN ... END blocks in function definitions, so that semicolons do not
    // send query too early. We also use this state to detect and count COPY FROM STDIN commands.

    /// <summary>depth of begin/end pairs</summary>
    private int _beginDepth;

    /// <summary>number of <c>COPY FROM STDIN</c> commands</summary>
    private int _copyStdinCount;

    /// <summary># identifiers since start of statement</summary>
    private int _initIdentsCount;

    /// <summary>records the first few identifiers</summary>
    private readonly byte[] _initIdents = new byte[8];

    /// <summary>
    /// Positions in the output after each <c>\;</c> that separates commands
    /// </summary>
    /// <remarks>
    /// Not in PostgreSQL. <c>psql</c> sends the commands in a single query, but Npgsql requires them to be separate
    /// </remarks>
    public List<int> CommandSeparators { get; } = [];

    #region Flex

    /// <summary>Current start condition (<c>YY_START</c>)</summary>
    private PsqlStartCondition _yyStart;

    /// <summary>Buffer that contains the current token</summary>
    private ScanBuffer _yyBuffer = null!;

    private int _yyTextStart;
    private int _yyLeng;

    /// <summary>Text of the current token (<c>yytext</c>)</summary>
    private ReadOnlySpan<byte> YyText => _yyBuffer.Data.Span.Slice(_yyTextStart, _yyLeng);

    /// <summary>
    /// Shortens the token, so that the rest is scanned again (<c>yyless</c>)
    /// </summary>
    private void YyLess(int length)
    {
        _yyLeng = length;
        _yyBuffer.Position = _yyTextStart + length;
    }

    private void Begin(PsqlStartCondition condition) => _yyStart = condition;

    private void Echo() => _outputBuf.Append(YyText);

    private int YyLex(FlexLexer<PsqlScanner, PsqlStartCondition> lexer)
    {
        _yyStart = _startState;
        while (true)
        {
            // Variable expansions are read before the rest of the line
            _yyBuffer = _bufferStack.TryPeek(out var top)
                ? top
                : _scanBuf ?? throw new InvalidOperationException("Must be scanning");

            var remaining = _yyBuffer.Data.Span[_yyBuffer.Position..];
            if (remaining.IsEmpty)
            {
                // <<EOF>>
                if (_bufferStack.Count == 0)
                {
                    _startState = _yyStart;
                    return LexResult.EndOfInput;
                }

                // We were expanding a variable, so pop the inclusion stack and keep lexing
                _bufferStack.Pop();
                continue;
            }

            var action = lexer.Match(_yyStart, remaining, out _yyLeng);
            _yyTextStart = _yyBuffer.Position;
            _yyBuffer.Position += _yyLeng;
            if (action(this) is { } result)
                return result;
        }
    }

    /// <summary>
    /// Return values of the lexers (<c>LEXRES</c>)
    /// </summary>
    private static class LexResult
    {
        /// <summary>end of input</summary>
        public const int EndOfInput = 0;
        /// <summary>command-terminating semicolon found</summary>
        public const int Semicolon = 1;
        /// <summary>backslash command start</summary>
        public const int Backslash = 2;
        /// <summary>OK completion of backslash argument</summary>
        public const int Ok = 3;
    }

    #endregion
}
