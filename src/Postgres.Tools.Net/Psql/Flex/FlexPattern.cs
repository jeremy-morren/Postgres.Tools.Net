using System.Globalization;
using System.Collections;
using System.Text;

namespace Postgres.Tools.Net.Psql.Flex;

/// <summary>
/// Parses a flex pattern into a nondeterministic automaton.
/// </summary>
/// <remarks>
/// Supports the parts of the flex pattern syntax that the PostgreSQL lexers use, so that their patterns can be copied verbatim.
/// Patterns match bytes, not characters. Trailing context, anchors and start conditions within patterns are not supported.
/// </remarks>
internal sealed class FlexPattern
{
    private readonly FlexNfa _nfa;
    private readonly IReadOnlyDictionary<string, string> _definitions;
    private readonly string _pattern;
    private int _pos;

    private FlexPattern(FlexNfa nfa, IReadOnlyDictionary<string, string> definitions, string pattern)
    {
        _nfa = nfa;
        _definitions = definitions;
        _pattern = pattern;
    }

    /// <summary>
    /// Adds a pattern to an automaton
    /// </summary>
    public static FlexNfa.Fragment Parse(FlexNfa nfa, IReadOnlyDictionary<string, string> definitions, string pattern)
    {
        var parser = new FlexPattern(nfa, definitions, pattern);
        var result = parser.ParseAlternation();
        if (parser._pos != pattern.Length)
            throw parser.Error("unexpected character");
        return result;
    }

    // a|b
    private FlexNfa.Fragment ParseAlternation()
    {
        var result = ParseConcatenation();
        while (TryRead('|'))
            result = _nfa.Alternate(result, ParseConcatenation());
        return result;
    }

    // ab
    private FlexNfa.Fragment ParseConcatenation()
    {
        FlexNfa.Fragment? result = null;
        while (_pos < _pattern.Length && _pattern[_pos] is not ('|' or ')'))
        {
            var next = ParseRepetition();
            result = result == null ? next : _nfa.Concatenate(result.Value, next);
        }
        return result ?? throw Error("empty pattern");
    }

    // a* a+ a? a{1,3}
    private FlexNfa.Fragment ParseRepetition()
    {
        var start = _pos;
        var result = ParseAtom();
        while (_pos < _pattern.Length)
        {
            if (TryRead('*'))
                result = _nfa.Optional(_nfa.OneOrMore(result));
            else if (TryRead('+'))
                result = _nfa.OneOrMore(result);
            else if (TryRead('?'))
                result = _nfa.Optional(result);
            else if (_pattern[_pos] == '{' && _pos + 1 < _pattern.Length && char.IsAsciiDigit(_pattern[_pos + 1]))
                result = ParseCount(start, result);
            else
                break;
        }
        return result;
    }

    // {4} {1,3}
    private FlexNfa.Fragment ParseCount(int atomStart, FlexNfa.Fragment first)
    {
        var atom = _pattern[atomStart.._pos];
        var end = _pattern.IndexOf('}', _pos);
        if (end < 0) throw Error("unterminated repetition");
        var counts = _pattern[(_pos + 1)..end].Split(',');
        _pos = end + 1;

        var min = int.Parse(counts[0], CultureInfo.InvariantCulture);
        var max = int.Parse(counts[^1], CultureInfo.InvariantCulture);

        FlexNfa.Fragment? result = null;
        for (var i = 0; i < max; i++)
        {
            var next = i == 0 ? first : Parse(_nfa, _definitions, atom);
            if (i >= min)
                next = _nfa.Optional(next);
            result = result == null ? next : _nfa.Concatenate(result.Value, next);
        }
        return result ?? throw Error("invalid repetition");
    }

    private FlexNfa.Fragment ParseAtom()
    {
        var c = _pattern[_pos++];
        switch (c)
        {
            case '(':
            {
                var result = ParseAlternation();
                if (!TryRead(')')) throw Error("unterminated group");
                return result;
            }
            case '{':
            {
                var end = _pattern.IndexOf('}', _pos);
                if (end < 0) throw Error("unterminated definition");
                var name = _pattern[_pos..end];
                _pos = end + 1;
                if (!_definitions.TryGetValue(name, out var definition))
                    throw Error($"undefined definition {{{name}}}");
                return Parse(_nfa, _definitions, definition);
            }
            case '"':
            {
                FlexNfa.Fragment? result = null;
                while (!TryRead('"'))
                {
                    if (_pos >= _pattern.Length) throw Error("unterminated string");
                    var next = _nfa.Match(Single(ReadChar()));
                    result = result == null ? next : _nfa.Concatenate(result.Value, next);
                }
                return result ?? throw Error("empty string");
            }
            case '[':
                return _nfa.Match(ParseClass());
            case '.':
            {
                // Any byte except a newline
                var set = new BitArray(256, true) { ['\n'] = false };
                return _nfa.Match(set);
            }
            default:
                _pos--;
                return _nfa.Match(Single(ReadChar()));
        }
    }

    // [a-z\200-\377_] [^']
    private BitArray ParseClass()
    {
        var set = new BitArray(256);
        var negate = TryRead('^');
        while (!TryRead(']'))
        {
            if (_pos >= _pattern.Length) throw Error("unterminated character class");
            var from = ReadChar();
            var to = from;
            if (_pos + 1 < _pattern.Length && _pattern[_pos] == '-' && _pattern[_pos + 1] != ']')
            {
                _pos++;
                to = ReadChar();
            }
            for (int i = from; i <= to; i++)
                set[i] = true;
        }
        return negate ? set.Not() : set;
    }

    /// <summary>
    /// Reads a possibly escaped character
    /// </summary>
    private byte ReadChar()
    {
        var c = _pattern[_pos++];
        if (c != '\\')
            return checked((byte)c);

        if (_pos >= _pattern.Length) throw Error("unterminated escape");
        c = _pattern[_pos++];
        switch (c)
        {
            case 'n': return (byte)'\n';
            case 'r': return (byte)'\r';
            case 't': return (byte)'\t';
            case 'f': return (byte)'\f';
            case 'v': return (byte)'\v';
            case 'b': return (byte)'\b';
            case >= '0' and <= '7':
            {
                var value = c - '0';
                for (var i = 0; i < 2 && _pos < _pattern.Length && _pattern[_pos] is >= '0' and <= '7'; i++)
                    value = value * 8 + (_pattern[_pos++] - '0');
                return checked((byte)value);
            }
            default: return checked((byte)c);
        }
    }

    private bool TryRead(char c)
    {
        if (_pos >= _pattern.Length || _pattern[_pos] != c)
            return false;
        _pos++;
        return true;
    }

    private static BitArray Single(byte value) => new(256) { [value] = true };

    private FormatException Error(string message) =>
        new(new StringBuilder("Invalid flex pattern: ").Append(message).Append(" at ").Append(_pos).Append(" in ").Append(_pattern).ToString());
}
