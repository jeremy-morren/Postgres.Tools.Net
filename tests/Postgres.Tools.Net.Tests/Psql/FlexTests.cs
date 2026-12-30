using System.Text;
using System.Text.RegularExpressions;
using Postgres.Tools.Net.Psql.Flex;

namespace Postgres.Tools.Net.Tests.Psql;

/// <summary>
/// Tests the parts of flex that the lexers use. <see cref="PsqlScannerTests"/> tests the lexers themselves
/// </summary>
public class FlexTests
{
    private static readonly Dictionary<string, string> Definitions = new()
    {
        ["digit"] = "[0-9]",
        ["integer"] = "{digit}+",
        ["either"] = "ab|c"
    };

    private static FlexDfa Compile(params string[] patterns)
    {
        var nfa = new FlexNfa();
        return nfa.ToDfa(patterns.Select((p, i) => (i, FlexPattern.Parse(nfa, Definitions, p))).ToList());
    }

    /// <summary>
    /// Gets the longest match at the start of the input, or <c>null</c> if there is none
    /// </summary>
    private static string? Match(string pattern, string input)
    {
        var rule = Compile(pattern).Match(Encoding.Latin1.GetBytes(input), out var length);
        rule.Should().Be(length == 0 ? FlexDfa.NoRule : 0);
        return rule == FlexDfa.NoRule ? null : input[..length];
    }

    [Theory]
    // Characters
    [InlineData("a", "ab", "a")]
    [InlineData("a", "b", null)]
    [InlineData("a", "", null)]
    [InlineData("abc", "abcd", "abc")]
    [InlineData("abc", "abd", null)]
    [InlineData(".", "\n", null)]
    [InlineData(".", "\r", "\r")]
    [InlineData(".", "\xFF", "\xFF")]
    // Strings, where operators are characters
    [InlineData("\"a*|(\"", "a*|()", "a*|(")]
    [InlineData("\"a\\\"b\"", "a\"b", "a\"b")]
    // Repetition
    [InlineData("ab*", "abbbc", "abbb")]
    [InlineData("ab*", "ac", "a")]
    [InlineData("ab+", "abbc", "abb")]
    [InlineData("ab+", "ac", null)]
    [InlineData("ab?", "abb", "ab")]
    [InlineData("ab?", "ac", "a")]
    [InlineData("a{2}", "aaa", "aa")]
    [InlineData("a{2}", "a", null)]
    [InlineData("a{1,3}", "aaaa", "aaa")]
    [InlineData("a{1,3}", "a", "a")]
    [InlineData("xa{0,2}", "xaaa", "xaa")]
    [InlineData("xa{0,2}", "x", "x")]
    [InlineData("(ab){2}", "ababab", "abab")]
    [InlineData("[ab]{2}c", "abc", "abc")]
    [InlineData("a+?b", "aab", "aab")]
    // Alternatives: the longest is used, not the first
    [InlineData("a|ab", "abc", "ab")]
    [InlineData("a|b|c", "c", "c")]
    [InlineData("(a|b)+c", "abac", "abac")]
    // Continues after the longest match, but doesn't use what follows
    [InlineData("a(bc)?", "abd", "a")]
    // Classes
    [InlineData("[a-c_]+", "ab_cd", "ab_c")]
    [InlineData("[^a-c]+", "x\nya", "x\ny")]
    [InlineData("[a-]+", "a-b", "a-")]
    [InlineData("[\\]\\-\\\\]+", "]-\\a", "]-\\")]
    [InlineData("[\\200-\\377]+", "\u0080\u00FFa", "\u0080\u00FF")]
    [InlineData("[*+?.{]+", "*+?.{a", "*+?.{")]
    // Definitions are a group
    [InlineData("{integer}", "123a", "123")]
    [InlineData("{digit}{2}", "123", "12")]
    [InlineData("x{either}", "xc", "xc")]
    [InlineData("x{either}", "c", null)]
    // Escapes
    [InlineData(@"\n\r\t\f\v\b", "\n\r\t\f\v\b", "\n\r\t\f\v\b")]
    [InlineData(@"\*\\\.", "*\\.", "*\\.")]
    [InlineData(@"\0", "\0", "\0")]
    [InlineData(@"\101", "A", "A")]
    [InlineData(@"\1011", "A1", "A1")]
    [InlineData(@"\101*", "AAb", "AA")]
    [InlineData(@"\7+", "\a\a", "\a\a")]
    [InlineData(@"\7a", "\aa", "\aa")]
    [InlineData(@"\8", "8", "8")]
    [InlineData(@"\-\~", "-~", "-~")]
    [InlineData(@"\78", "\a8", "\a8")]
    public void PatternShouldMatch(string pattern, string input, string? expected)
    {
        Match(pattern, input).Should().Be(expected);
    }

    [Theory]
    [InlineData("", "empty pattern")]
    [InlineData("a|", "empty pattern")]
    [InlineData("()", "empty pattern")]
    [InlineData("a)", "unexpected character")]
    [InlineData("(a", "unterminated group")]
    [InlineData("\"a", "unterminated string")]
    [InlineData("\"\"", "empty string")]
    [InlineData("[a", "unterminated character class")]
    [InlineData("{digit", "unterminated definition")]
    [InlineData("{missing}", "undefined definition {missing}")]
    [InlineData("a{2", "unterminated repetition")]
    [InlineData("a{0}", "invalid repetition")]
    [InlineData("a\\", "unterminated escape")]
    [InlineData("\"\\", "unterminated escape")]
    [InlineData("[\\", "unterminated escape")]
    public void InvalidPatternShouldThrow(string pattern, string error)
    {
        FluentActions.Invoking(() => Compile(pattern)).Should().Throw<FormatException>()
            .WithMessage($"Invalid flex pattern: {error} at * in {pattern}");
    }

    [Theory]
    [InlineData("\u0100")]
    [InlineData(@"\777")]
    public void CharactersThatAreNotBytesShouldThrow(string pattern)
    {
        FluentActions.Invoking(() => Compile(pattern)).Should().Throw<OverflowException>();
    }

    [Theory]
    [InlineData("select", 0, 6)]
    [InlineData("selects", 1, 7)] // The longest match
    [InlineData("sel", 1, 3)]
    [InlineData("1", 2, 1)]
    [InlineData("-", FlexDfa.NoRule, 0)]
    public void LongestAndThenFirstRuleShouldMatch(string input, int expected, int expectedLength)
    {
        Compile("select", "[a-z]+", "[a-z0-9]").Match(Encoding.ASCII.GetBytes(input), out var length).Should().Be(expected);
        length.Should().Be(expectedLength);
    }

    /// <summary>
    /// Compares random patterns with <see cref="Regex"/>, which has the same syntax for these
    /// </summary>
    [Fact]
    public void RandomPatternsShouldMatchSameAsRegex()
    {
        var random = new Random(1);
        for (var i = 0; i < 300; i++)
        {
            var pattern = CreatePattern(random, 3);
            var dfa = Compile(pattern);
            var regex = new Regex($@"\A(?:{pattern})\z", RegexOptions.CultureInvariant);
            for (var j = 0; j < 20; j++)
            {
                var input = string.Concat(Enumerable.Range(0, random.Next(8)).Select(_ => "abc"[random.Next(3)]));
                // Regex uses the first alternative rather than the longest, so test each length
                var expected = Enumerable.Range(1, input.Length).LastOrDefault(l => regex.IsMatch(input[..l]));
                dfa.Match(Encoding.ASCII.GetBytes(input), out var length);
                length.Should().Be(expected, "{0} should match {1} in the same way", pattern, input);
            }
        }
    }

    private static string CreatePattern(Random random, int depth)
    {
        if (depth == 0)
            return random.Next(5) switch { 0 => "a", 1 => "b", 2 => "[ab]", 3 => "[^a]", _ => "." };
        var left = CreatePattern(random, depth - 1);
        return random.Next(6) switch
        {
            0 => $"({left})*",
            1 => $"({left})+",
            2 => $"({left})?",
            3 => $"({left}){{1,2}}",
            4 => $"({left}|{CreatePattern(random, depth - 1)})",
            _ => left + CreatePattern(random, depth - 1)
        };
    }

    private enum Condition
    {
        Initial,
        Quoted,
        Unused
    }

    [Fact]
    public void LexerShouldUseRulesOfCondition()
    {
        var lexer = new FlexLexer<List<string>, Condition>(Definitions);
        lexer.Add(Condition.Initial, "{integer}", s => Add(s, "integer", null));
        lexer.Add([Condition.Initial, Condition.Quoted], "'", s => Add(s, "quote", 1));
        lexer.Add(Condition.Quoted, "[^']+", s => Add(s, "text", null));

        var state = new List<string>();
        lexer.Match(Condition.Initial, "12'"u8, out var length)(state).Should().BeNull();
        length.Should().Be(2);
        lexer.Match(Condition.Initial, "'12"u8, out length)(state).Should().Be(1);
        length.Should().Be(1);
        lexer.Match(Condition.Quoted, "12'"u8, out length)(state).Should().BeNull();
        length.Should().Be(2);
        lexer.Match(Condition.Quoted, "'"u8, out length)(state).Should().Be(1);
        length.Should().Be(1);
        state.Should().Equal("integer", "quote", "text", "quote");

        static int? Add(List<string> state, string name, int? result)
        {
            state.Add(name);
            return result;
        }
    }

    [Fact]
    public void LexerWithoutMatchingRuleShouldThrow()
    {
        var lexer = new FlexLexer<object, Condition>(Definitions);
        lexer.Add(Condition.Initial, "a", _ => null);
        FluentActions.Invoking(() => lexer.Match(Condition.Initial, "b"u8, out _))
            .Should().Throw<InvalidOperationException>().WithMessage("*No lexer rule matches in state Initial*");
        FluentActions.Invoking(() => lexer.Match(Condition.Unused, "a"u8, out _)).Should().Throw<KeyNotFoundException>();
    }
}
