namespace Postgres.Tools.Net.Psql.Flex;

/// <summary>
/// The rules of a flex lexer
/// </summary>
/// <remarks>
/// As in flex, the rule with the longest match is used. For matches of the same length, the first rule is used.
/// All start conditions are exclusive: rules only apply in the start conditions that they are defined for.
/// </remarks>
/// <typeparam name="TState">Working state of the lexer</typeparam>
/// <typeparam name="TCondition">Start conditions</typeparam>
internal sealed class FlexLexer<TState, TCondition> where TCondition : struct, Enum
{
    /// <summary>
    /// Action of a rule
    /// </summary>
    /// <returns>Result to return from the lexer, or <c>null</c> to continue lexing</returns>
    public delegate int? RuleAction(TState state);

    private readonly Dictionary<string, string> _definitions;
    private readonly List<(TCondition[] Conditions, string Pattern, RuleAction Action)> _rules = [];
    private readonly Lazy<Dictionary<TCondition, FlexDfa>> _tables;

    public FlexLexer(Dictionary<string, string> definitions)
    {
        _definitions = definitions;
        _tables = new Lazy<Dictionary<TCondition, FlexDfa>>(CreateTables);
    }

    public void Add(TCondition[] conditions, string pattern, RuleAction action) => _rules.Add((conditions, pattern, action));

    public void Add(TCondition condition, string pattern, RuleAction action) => Add([condition], pattern, action);

    /// <summary>
    /// Finds the rule that matches the start of the input
    /// </summary>
    public RuleAction Match(TCondition condition, ReadOnlySpan<byte> input, out int length)
    {
        var rule = _tables.Value[condition].Match(input, out length);
        // The lexers have rules for all input ("%option nodefault")
        return rule != FlexDfa.NoRule
            ? _rules[rule].Action
            : throw new InvalidOperationException($"No lexer rule matches in state {condition}");
    }

    private Dictionary<TCondition, FlexDfa> CreateTables()
    {
        var tables = new Dictionary<TCondition, FlexDfa>();
        foreach (var condition in _rules.SelectMany(r => r.Conditions).Distinct())
        {
            var nfa = new FlexNfa();
            var fragments = _rules
                .Select((r, i) => (Rule: i, r.Conditions, r.Pattern))
                .Where(r => r.Conditions.Contains(condition))
                .Select(r => (r.Rule, FlexPattern.Parse(nfa, _definitions, r.Pattern)))
                .ToList();
            tables[condition] = nfa.ToDfa(fragments);
        }
        return tables;
    }
}
