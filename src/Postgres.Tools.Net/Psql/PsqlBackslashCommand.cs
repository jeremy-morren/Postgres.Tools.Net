using JetBrains.Annotations;
using Postgres.Tools.Net.Psql.Scanner;

namespace Postgres.Tools.Net.Psql;

/// <summary>
/// A backslash command in a script, such as <c>\connect</c>
/// </summary>
/// <remarks>
/// How arguments are parsed depends on the command, so they are only parsed when they are read.
/// Arguments that aren't read are ignored.
/// </remarks>
[PublicAPI]
public sealed class PsqlBackslashCommand
{
    private readonly PsqlScanner _scanner;

    internal PsqlBackslashCommand(PsqlScanner scanner, string name, int lineNumber, string queryBuffer)
    {
        _scanner = scanner;
        Name = name;
        LineNumber = lineNumber;
        QueryBuffer = queryBuffer;
    }

    /// <summary>
    /// Name of the command, without the backslash. Names are case-sensitive
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Line of the script that the command is on
    /// </summary>
    public int LineNumber { get; }

    /// <summary>
    /// The SQL before the command that hasn't been executed. If there isn't any, then the SQL that was last executed
    /// </summary>
    public string QueryBuffer { get; }

    /// <summary>
    /// Whether the argument that was last read was quoted, or contained a variable
    /// </summary>
    public bool IsLastArgumentQuoted { get; private set; }

    /// <summary>
    /// Reads the next argument
    /// </summary>
    /// <param name="type">How to parse the argument</param>
    /// <param name="stripSemicolon">Whether to remove semicolons from the end of the argument, if they aren't quoted</param>
    /// <returns>The argument, or <c>null</c> if there are no more arguments</returns>
    /// <exception cref="PsqlCommandException">A quote in the argument isn't terminated</exception>
    public string? ReadArgument(PsqlArgumentType type = PsqlArgumentType.Normal, bool stripSemicolon = false)
    {
        try
        {
            var result = _scanner.ScanSlashOption(type, out var quote, stripSemicolon);
            IsLastArgumentQuoted = quote != '\0';
            return result;
        }
        catch (FormatException e)
        {
            throw new PsqlCommandException($"\\{Name}: {e.Message}", e);
        }
    }

    /// <summary>
    /// Reads an argument that must be specified
    /// </summary>
    /// <param name="type">How to parse the argument</param>
    /// <param name="stripSemicolon">Whether to remove semicolons from the end of the argument, if they aren't quoted</param>
    /// <exception cref="PsqlCommandException">There are no more arguments</exception>
    public string ReadRequiredArgument(PsqlArgumentType type = PsqlArgumentType.Normal, bool stripSemicolon = false)
    {
        var result = ReadArgument(type, stripSemicolon);
        return result is { Length: > 0 } ? result : throw new PsqlCommandException($"\\{Name}: missing required argument");
    }

    /// <summary>
    /// Reads all remaining arguments
    /// </summary>
    public IReadOnlyList<string> ReadArguments()
    {
        var result = new List<string>();
        while (ReadArgument() is { } argument)
            result.Add(argument);
        return result;
    }

    /// <inheritdoc />
    public override string ToString() => $"\\{Name}";
}
