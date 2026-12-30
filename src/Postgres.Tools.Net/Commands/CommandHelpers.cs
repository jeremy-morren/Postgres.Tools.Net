using System.Collections;
using System.Globalization;

namespace Postgres.Tools.Net.Commands;

internal static class CommandHelpers
{
    /// <summary>
    /// Gets the arguments for an option of a tool. There are none if it isn't set, and multiple if the value is a list
    /// </summary>
    /// <param name="option">Name, such as <c>--file</c></param>
    /// <param name="value">Value. For a switch, whether to add it</param>
    public static IEnumerable<string> GetArgs(string option, object? value) => value switch
    {
        null or false => [],
        true => [option],
        IEnumerable values and not string => values.Cast<object?>().Select(v => $"{option}={FormatValue(v)}"),
        _ => [$"{option}={FormatValue(value)}"]
    };

    private static string FormatValue(object? value) => value switch
    {
        string s => s,
        PgBackupSection.PreData => "pre-data",
        PgBackupSection.PostData => "post-data",
        PgEncoding e => e.ToPgName(),
        //Pg tools take enums in lowercase
        Enum e => e.ToString().ToLowerInvariant(),
        int i => i.ToString(CultureInfo.InvariantCulture),
        PgBackupCompressionOptions c => c.ToString(),
        PgRestrictKey k => k.ToString(),
        TimeSpan t => ((long)t.TotalMilliseconds).ToString(CultureInfo.InvariantCulture),
        null => throw new ArgumentException("A list in the options contains null"),
        _ => throw new NotImplementedException($"Unknown property type {value.GetType()}")
    };

    /// <summary>
    /// Gets the value for a database name argument.
    /// </summary>
    /// <remarks>
    /// The tools also accept a connection string as the name, so names that look like one must be quoted.
    /// </remarks>
    public static string GetDatabaseArg(string database)
    {
        if (!database.Contains('=') && 
            !database.StartsWith("postgres://", StringComparison.Ordinal) && 
            !database.StartsWith("postgresql://", StringComparison.Ordinal))
            return database;
        return $"dbname='{database.Replace("\\", "\\\\").Replace("'", "\\'")}'";
    }
}
