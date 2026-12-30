using System.Diagnostics;

namespace Postgres.Tools.Net.Commands;

internal static class ShortCmdRunner
{
    /// <summary>
    /// Runs a command to completion and returns the output.
    /// </summary>
    public static string Run(string cmd, params string[] args) =>
        Run(cmd, args, new Dictionary<string, string?>(), TimeSpan.FromMinutes(1));

    /// <summary>
    /// Runs a command to completion and returns the output.
    /// </summary>
    /// <exception cref="OperationCanceledException">The command took longer than the timeout, and was stopped</exception>
    public static string Run(string cmd, string[] args, IDictionary<string, string?> envVariables, TimeSpan timeout)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(timeout.Ticks, nameof(timeout));
        var psi = new ProcessStartInfo
        {
            FileName = cmd,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        psi.AddArguments(args);
        foreach (var variable in envVariables)
            psi.Environment[variable.Key] = variable.Value; // May already be set for this process

        using var process = Process.Start(psi);
        if (process == null)
            throw new InvalidOperationException($"Failed to start process {cmd}");

        // Read both at the same time, since the process waits if the buffer of either is full
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();

        if (!process.WaitForExit((int)timeout.TotalMilliseconds))
        {
            // Timed out
            ProcessHelpers.Kill(process);
            throw new OperationCanceledException($"Process timed out. {cmd}");
        }

        if (process.ExitCode != 0)
            throw new PgToolCommandFailedException(cmd, args, process.ExitCode, error.GetAwaiter().GetResult());

        return output.GetAwaiter().GetResult();
    }
}