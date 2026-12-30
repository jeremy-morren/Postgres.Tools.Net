using System.ComponentModel;
using System.Diagnostics;
#if NETSTANDARD2_0
using System.Text;
#endif

namespace Postgres.Tools.Net.Internal;

internal static class ProcessHelpers
{
    /// <summary>
    /// Adds arguments, so that the program receives them exactly
    /// </summary>
    public static void AddArguments(this ProcessStartInfo psi, IEnumerable<string> args)
    {
#if !NETSTANDARD2_0
        foreach (var arg in args)
            psi.ArgumentList.Add(arg);
#else
        psi.Arguments = QuoteArguments(args);
#endif
    }

    public static void Kill(Process process)
    {
        try
        {
#if NET
            process.Kill(entireProcessTree: true);
#else
            process.Kill();
#endif
        }
        catch (InvalidOperationException)
        {
            // Already exited
        }
        catch (Win32Exception)
        {
            // Is exiting
        }
    }

#if NETSTANDARD2_0
    /// <summary>
    /// Quotes arguments. All platforms parse them in the same way as Windows programs do
    /// </summary>
    internal static string QuoteArguments(IEnumerable<string> args)
    {
        var result = new StringBuilder();
        foreach (var arg in args)
        {
            if (result.Length > 0)
                result.Append(' ');
            if (arg.Length > 0 && !arg.Any(c => char.IsWhiteSpace(c) || c == '"'))
            {
                result.Append(arg);
                continue;
            }

            result.Append('"');
            var backslashes = 0;
            foreach (var c in arg)
            {
                // Backslashes are only an escape character before a quote
                if (c == '"')
                    result.Append('\\', backslashes + 1);
                backslashes = c == '\\' ? backslashes + 1 : 0;
                result.Append(c);
            }
            result.Append('\\', backslashes).Append('"');
        }
        return result.ToString();
    }
#endif
}
