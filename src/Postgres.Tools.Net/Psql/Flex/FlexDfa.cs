namespace Postgres.Tools.Net.Psql.Flex;

/// <summary>
/// A deterministic automaton that finds the rule with the longest match, like the tables that flex generates
/// </summary>
/// <param name="transitions">Next state, for each state and byte</param>
/// <param name="accept">Rule that each state accepts</param>
internal sealed class FlexDfa(short[] transitions, int[] accept)
{
    public const int Dead = -1;
    public const int NoRule = -1;

    /// <summary>
    /// Finds the rule with the longest match at the start of the input. For matches of the same length, the first rule is used
    /// </summary>
    /// <param name="input">Input</param>
    /// <param name="length">Length of the match</param>
    /// <returns>The rule, or <see cref="NoRule"/> if none match</returns>
    public int Match(ReadOnlySpan<byte> input, out int length)
    {
        var state = 0;
        var rule = NoRule;
        length = 0;
        for (var i = 0; i < input.Length; i++)
        {
            state = transitions[(state << 8) | input[i]];
            if (state == Dead)
                break;
            if (accept[state] == NoRule)
                continue;
            rule = accept[state];
            length = i + 1;
        }
        return rule;
    }
}
