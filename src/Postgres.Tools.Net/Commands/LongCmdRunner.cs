using System.Diagnostics;
using System.Text;

namespace Postgres.Tools.Net.Commands;

internal static class LongCmdRunner
{
    /// <summary>
    /// Runs a command with arguments and returns <c>stdout</c> as string, optionally providing standard input
    /// </summary>
    public static async Task<string> RunAsync(
        string cmd,
        IEnumerable<string> args,
        Dictionary<string, string?> envVars,
        Stream? stdIn,
        CancellationToken stopToken)
    {
        using var stdOut = new MemoryStream();
        await RunAsync(cmd, args, envVars, stdIn, stdOut, stopToken).ConfigureAwait(false);
        return Encoding.UTF8.GetString(stdOut.GetBuffer(), 0, (int)stdOut.Length);
    }

    /// <summary>
    /// Runs a command with arguments, optionally providing standard input and capturing standard output.
    /// </summary>
    public static async Task RunAsync(
        string cmd,
        IEnumerable<string> args,
        Dictionary<string,string?> envVars,
        Stream? stdIn,
        Stream? stdOut,
        CancellationToken stopToken)
    {
        args = args.ToList();
        var psi = new ProcessStartInfo
        {
            FileName = cmd,
            RedirectStandardError = true,
            RedirectStandardOutput = stdOut != null,
            RedirectStandardInput = stdIn != null,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        psi.AddArguments(args);
        foreach (var variable in envVars)
            psi.Environment[variable.Key] = variable.Value; // May already be set for this process

        using var process = new Process();
        process.StartInfo = psi;

        var started = false;
        try
        {
            process.EnableRaisingEvents = true;
            
            if (!process.Start())
                throw new InvalidOperationException($"Failed to start process {cmd}");
            started = true;
            // Before .NET 7, reading the output can't be cancelled, and only ends when the process does
            using var cancellation = stopToken.Register(() => ProcessHelpers.Kill(process));

            var writeStdInTask = stdIn != null ? WriteStdIn(process, stdIn, stopToken) : Task.CompletedTask;
            var readStdOutTask = stdOut != null ? ReadStdOut(process, stdOut, stopToken) : Task.CompletedTask;
            var readErrorTask = process.StandardError.ReadToEndAsync(stopToken);
            
            // Wait for the process to exit, and for the streams to be fully read
            // Don't wait on stdin, because the command can exit before it reads everything
            await Task.WhenAll(process.WaitForExitAsync(stopToken), readStdOutTask, readErrorTask).ConfigureAwait(false);

            if (process.ExitCode != 0)
            {
                // It may have been killed before the wait was cancelled
                stopToken.ThrowIfCancellationRequested();

                // The command also fails if the input can't be read, and then that is the cause
                if (writeStdInTask.IsFaulted)
                    await writeStdInTask.ConfigureAwait(false);

                var stdErr = readErrorTask.Result;
                throw new PgToolCommandFailedException(cmd, args.ToList(), process.ExitCode, stdErr);
            }
            // If we succeeded, wait on the (now certainly completed) stdin write task
            await writeStdInTask.ConfigureAwait(false);
        }
        catch
        {
            // Cancelled, or a stream failed. Don't leave the process running
            if (started && !process.HasExited)
                ProcessHelpers.Kill(process);
            throw;
        }
    }

    private static async Task WriteStdIn(Process process, Stream stdIn, CancellationToken ct)
    {
        try
        {
            var buffer = new byte[81920];
            int count;
            while ((count = await stdIn.ReadAsync(buffer.AsMemory(), ct).ConfigureAwait(false)) > 0)
            {
                try
                {
                    await process.StandardInput.BaseStream.WriteAsync(buffer.AsMemory(0, count), ct).ConfigureAwait(false);
                    await process.StandardInput.BaseStream.FlushAsync(ct).ConfigureAwait(false);
                }
                catch (IOException)
                {
                    // The command doesn't read any more. Its exit code has whether it failed: pg_restore succeeds
                    // without reading the padding at the end of a tar archive
                    return;
                }
            }
        }
        finally
        {
            // Also if reading failed, since the command would otherwise wait for more
            try
            {
                process.StandardInput.BaseStream.Close();
            }
            catch (IOException)
            {
                // The command already closed it
            }
        }
    }

    private static async Task ReadStdOut(Process process, Stream stdOut, CancellationToken ct)
    {
        try
        {
            await process.StandardOutput.BaseStream.CopyToAsync(stdOut, ct).ConfigureAwait(false);
        }
        catch
        {
            // Nothing reads the output anymore, so the command would wait forever
            ProcessHelpers.Kill(process);
            throw;
        }
    }
}
