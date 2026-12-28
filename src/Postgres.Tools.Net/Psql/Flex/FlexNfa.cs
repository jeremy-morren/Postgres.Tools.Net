using System.Collections;

namespace Postgres.Tools.Net.Psql.Flex;

/// <summary>
/// A nondeterministic automaton that matches bytes
/// </summary>
internal sealed class FlexNfa
{
    /// <summary>
    /// A part of the automaton, with a single start and a single end state
    /// </summary>
    public readonly record struct Fragment(int Start, int End);

    private sealed class State
    {
        public BitArray? Match;
        public int Next = -1;
        public readonly List<int> Epsilon = [];
    }

    private readonly List<State> _states = [];

    private int AddState()
    {
        _states.Add(new State());
        return _states.Count - 1;
    }

    public Fragment Match(BitArray set)
    {
        var start = AddState();
        var end = AddState();
        _states[start].Match = set;
        _states[start].Next = end;
        return new Fragment(start, end);
    }

    public Fragment Concatenate(Fragment left, Fragment right)
    {
        _states[left.End].Epsilon.Add(right.Start);
        return new Fragment(left.Start, right.End);
    }

    public Fragment Alternate(Fragment left, Fragment right)
    {
        var start = AddState();
        var end = AddState();
        _states[start].Epsilon.AddRange([left.Start, right.Start]);
        _states[left.End].Epsilon.Add(end);
        _states[right.End].Epsilon.Add(end);
        return new Fragment(start, end);
    }

    public Fragment Optional(Fragment fragment)
    {
        var start = AddState();
        var end = AddState();
        _states[start].Epsilon.AddRange([fragment.Start, end]);
        _states[fragment.End].Epsilon.Add(end);
        return new Fragment(start, end);
    }

    public Fragment OneOrMore(Fragment fragment)
    {
        var end = AddState();
        _states[fragment.End].Epsilon.AddRange([fragment.Start, end]);
        return new Fragment(fragment.Start, end);
    }

    /// <summary>
    /// Creates a deterministic automaton that matches any of the patterns
    /// </summary>
    /// <param name="rules">Patterns, in order of precedence</param>
    public FlexDfa ToDfa(IReadOnlyList<(int Rule, Fragment Fragment)> rules)
    {
        // States that accept a rule. Earlier rules have precedence
        var accepts = new Dictionary<int, int>();
        for (var i = 0; i < rules.Count; i++)
            accepts[rules[i].Fragment.End] = i;

        var transitions = new List<int[]>();
        var accept = new List<int>();
        var ids = new Dictionary<string, int>();
        var queue = new Queue<int[]>();

        GetOrAdd(Closure(rules.Select(r => r.Fragment.Start)));
        for (var current = 0; queue.TryDequeue(out var set); current++)
        {
            var row = transitions[current];
            // Bytes that the same states match have the same transition
            var targets = new Dictionary<string, int>();
            for (var b = 0; b < 256; b++)
            {
                var next = new List<int>();
                foreach (var s in set)
                {
                    if (_states[s].Match is { } match && match[b])
                        next.Add(_states[s].Next);
                }
                if (next.Count == 0)
                {
                    row[b] = FlexDfa.Dead;
                    continue;
                }
                var key = string.Join(',', next);
                if (!targets.TryGetValue(key, out var target))
                    targets[key] = target = GetOrAdd(Closure(next));
                row[b] = target;
            }
        }

        var table = new short[transitions.Count * 256];
        for (var s = 0; s < transitions.Count; s++)
        {
            for (var b = 0; b < 256; b++)
                table[s * 256 + b] = checked((short)transitions[s][b]);
        }
        return new FlexDfa(table, accept.ToArray());

        int GetOrAdd(int[] set)
        {
            var key = string.Join(',', set);
            if (ids.TryGetValue(key, out var id))
                return id;
            ids[key] = id = transitions.Count;
            transitions.Add(new int[256]);
            var order = set.Where(accepts.ContainsKey).Select(s => accepts[s]).DefaultIfEmpty(-1).Min();
            accept.Add(order < 0 ? FlexDfa.NoRule : rules[order].Rule);
            queue.Enqueue(set);
            return id;
        }
    }

    /// <summary>
    /// Gets all states that can be reached without matching a byte
    /// </summary>
    private int[] Closure(IEnumerable<int> states)
    {
        var result = new SortedSet<int>();
        var stack = new Stack<int>(states);
        while (stack.TryPop(out var state))
        {
            if (!result.Add(state)) continue;
            foreach (var next in _states[state].Epsilon)
                stack.Push(next);
        }
        return result.ToArray();
    }
}
