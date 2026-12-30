namespace Postgres.Tools.Net.Psql.Scanner;

/// <summary>
/// Possible states of a single level of <c>\if</c> block (<c>ifState</c>)
/// </summary>
internal enum IfState
{
    /// <summary>not currently in an <c>\if</c> block</summary>
    None,
    /// <summary>currently in an <c>\if</c> or <c>\elif</c> that is true and all parent branches (if any) are true</summary>
    True,
    /// <summary>currently in an <c>\if</c> or <c>\elif</c> that is false but no true branch has yet been seen, and all parent branches (if any) are true</summary>
    False,
    /// <summary>currently in an <c>\elif</c> that follows a true branch, or the whole <c>\if</c> is a child of a false parent branch</summary>
    Ignored,
    /// <summary>currently in an <c>\else</c> that is true and all parent branches (if any) are true</summary>
    ElseTrue,
    /// <summary>currently in an <c>\else</c> that is false or ignored</summary>
    ElseFalse
}

/// <summary>
/// A stack of automaton states to handle nested conditionals (<c>src/fe_utils/conditional.c</c>)
/// </summary>
internal sealed class ConditionalStack
{
    private sealed class Element
    {
        public required IfState State;
        public int QueryLength = -1;
        public PsqlScanStateSave? LexState;
    }

    private readonly Stack<Element> _stack = new();

    /// <summary>True if there are no active <c>\if</c>-blocks</summary>
    public bool IsEmpty => _stack.Count == 0;

    /// <summary>Create a new conditional branch</summary>
    public void Push(IfState state) => _stack.Push(new Element { State = state });

    /// <summary>Destroy the topmost conditional branch. Returns <c>false</c> if there was no branch to end</summary>
    public bool Pop() => _stack.TryPop(out _);

    /// <summary>Fetch the current state of the top of the stack</summary>
    public IfState Peek() => _stack.TryPeek(out var top) ? top.State : IfState.None;

    /// <summary>Change the state of the topmost branch</summary>
    public void Poke(IfState state) => _stack.Peek().State = state;

    /// <summary>
    /// True if we should execute commands normally; that is, the current conditional branch is active, or there is no open <c>\if</c> block
    /// </summary>
    public bool IsActive => Peek() is IfState.None or IfState.True or IfState.ElseTrue;

    /// <summary>Save current query state in the topmost stack entry</summary>
    public void SaveQueryState(int queryLength, PsqlScanStateSave lexState)
    {
        _stack.Peek().QueryLength = queryLength;
        _stack.Peek().LexState = lexState;
    }

    /// <summary>Fetch last-recorded query state from the topmost stack entry</summary>
    public (int QueryLength, PsqlScanStateSave LexState) GetQueryState() => (_stack.Peek().QueryLength, _stack.Peek().LexState!);
}
