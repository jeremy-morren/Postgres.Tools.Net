using JetBrains.Annotations;

namespace Postgres.Tools.Net;

/// <summary>
/// A PostgreSQL tool returned an error
/// </summary>
[PublicAPI]
public class PgToolCommandFailedException : Exception
{
    /// <summary>Path of the tool</summary>
    public string Command { get; }

    /// <summary>Arguments. Credentials are never in the arguments</summary>
    public IReadOnlyList<string> Args { get; }

    /// <summary>Exit code</summary>
    public int ExitCode { get; }

    /// <summary>The error messages of the tool</summary>
    public string? StdError { get; }

    /// <summary/>
    public PgToolCommandFailedException(string command, IReadOnlyList<string> args, int exitCode, string? stdError)
        : base(FormatMessage(command, args.ToList(), exitCode, stdError))
    {
        Command = command;
        Args = args.ToList();
        ExitCode = exitCode;
        StdError = stdError;
    }
    
    private static string FormatMessage(string command, IReadOnlyList<string> args, int exitCode, string? stdError)
    {
        var message = $"{command} {FormatArgs(args)} failed with exit code {exitCode}";
        return string.IsNullOrEmpty(stdError) ? message : $"{message}{Environment.NewLine}{stdError}";
    }

    private static string FormatArgs(IEnumerable<string> args)
    {
        args =
            from a in args
            select a.Contains(' ') || a.Contains('\"')
                ? $"\"{a.Replace("\"", "\\\"")}\""
                : a;
        return string.Join(" ", args);
    }
}