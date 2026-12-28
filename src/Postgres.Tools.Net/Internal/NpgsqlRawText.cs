namespace Postgres.Tools.Net.Internal;

/// <summary>
/// Creates commands for a single statement, that send its text as it is
/// </summary>
/// <remarks>
/// <para>
/// Npgsql splits the text of commands at semicolons, and throws for some statements that contain them,
/// such as <c>CREATE FUNCTION ... BEGIN ATOMIC SELECT 1; END;</c>. It doesn't do that for:
/// </para>
/// <list type="bullet">
/// <item>Batch commands without parameters, since Npgsql 10</item>
/// <item>Commands with positional parameters, in all versions. The server ignores parameters that aren't used, if they have a type</item>
/// </list>
/// </remarks>
internal static class NpgsqlRawText
{
    private static readonly bool ParsesBatchCommands = typeof(NpgsqlConnection).Assembly.GetName().Version!.Major < 10;

    public static NpgsqlBatchCommand CreateBatchCommand(string statement)
    {
        var command = new NpgsqlBatchCommand(statement);
        if (ParsesBatchCommands && HasInnerSemicolon(statement))
            command.Parameters.Add(CreateUnusedParameter());
        return command;
    }

    public static NpgsqlCommand CreateCommand(NpgsqlConnection connection, string statement)
    {
        var command = connection.CreateCommand();
        command.CommandText = statement;
        if (HasInnerSemicolon(statement))
            command.Parameters.Add(CreateUnusedParameter());
        return command;
    }

    /// <summary>
    /// Also true if it is in a literal or comment, which makes no difference
    /// </summary>
    private static bool HasInnerSemicolon(string statement)
    {
        var index = statement.IndexOf(';');
        return index >= 0 && index < statement.TrimEnd().Length - 1;
    }

    private static NpgsqlParameter CreateUnusedParameter() => new NpgsqlParameter<int> { TypedValue = 0 };
}
