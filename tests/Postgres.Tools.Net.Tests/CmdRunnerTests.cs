using System.ComponentModel;
using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using Postgres.Tools.Net.Commands;
using Postgres.Tools.Net.Internal;

namespace Postgres.Tools.Net.Tests;

public class CmdRunnerTests
{
    [Fact]
    public void RunShortCommand()
    {
        var result = ShortCmdRunner.Run(Psql, "--version");
        result.Should().StartWith("psql");
    }
    
    [Fact]
    public async Task RunLongCommand()
    {
        using var ms = new MemoryStream();
        await LongCmdRunner.RunAsync(Psql, ["--version"], [], null, ms, default);

        var output = Encoding.UTF8.GetString(ms.ToArray());
        output.Should().Be(ShortCmdRunner.Run(Psql, "--version"));
    }
    
    [Fact]
    public async Task RunLongCommandWithInput()
    {
        var ct = new CancellationTokenSource(TimeSpan.FromSeconds(5)).Token;
        var input = Guid.NewGuid().ToByteArray();
        using var stdIn = new MemoryStream(input);
        using var stdOut = new MemoryStream();
        await LongCmdRunner.RunAsync(Gzip, ["--stdout"], [], stdIn, stdOut, ct);
        DecompressGzip(stdOut.ToArray()).Should().Equal(input);
    }
    
    /// <summary>
    /// A command can succeed without reading all of its input, e.g. pg_restore with a tar archive
    /// </summary>
    [Fact]
    public async Task InputNotFullyRead()
    {
        using var stdIn = new MemoryStream(new byte[10_000_000]);
        var output = await LongCmdRunner.RunAsync(Psql, ["--version"], [], stdIn, default);
        output.Should().StartWith("psql");
    }

    [Fact]
    public async Task FailReadingInput()
    {
        using var stdIn = new FailingStream();
        await FluentActions.Awaiting(() => LongCmdRunner.RunAsync(Gzip, ["--stdout"], [], stdIn, default))
            .Should().ThrowAsync<IOException>().WithMessage("Connection lost");
    }

    private sealed class FailingStream : MemoryStream
    {
#if NETCOREAPP
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            throw new IOException("Connection lost");
#endif

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            throw new IOException("Connection lost");
    }

    [Fact]
    public void FailShortCommand()
    {
        var ex = Assert.Throws<PgToolCommandFailedException>(() => ShortCmdRunner.Run(Psql, "--non-existing-option"));
        ex.Command.Should().Be(Psql);
        ex.Args.Should().BeEquivalentTo("--non-existing-option");
        ex.ExitCode.Should().NotBe(0);
        ex.StdError.Should().NotBeNullOrEmpty();
        ex.Message.Should().Contain(ex.StdError);
    }

    [Fact]
    public async Task FailLongCommand()
    {
        using var ms = new MemoryStream();
        var ex = await Assert.ThrowsAsync<PgToolCommandFailedException>(() =>
            LongCmdRunner.RunAsync(Psql, ["--non-existing-option"], [], null, ms, default));
        
        ex.Command.Should().Be(Psql);
        ex.Args.Should().BeEquivalentTo("--non-existing-option");
        ex.ExitCode.Should().NotBe(0);
        ex.StdError.Should().NotBeNullOrEmpty();
        ex.Message.Should().Contain(ex.StdError);
        
        var shortEx = Assert.Throws<PgToolCommandFailedException>(() => ShortCmdRunner.Run(Psql, "--non-existing-option"));
        ex.Message.Should().Be(shortEx.Message);
    }

    [Fact]
    public async Task FailLongCommandWithStdIn()
    {
        // Should fail with a command exception, not a stream write exception
        using var stdIn = new MemoryStream(Guid.NewGuid().ToByteArray());
        using var stdOut = new MemoryStream();
        await Assert.ThrowsAsync<PgToolCommandFailedException>(() =>
            LongCmdRunner.RunAsync(Psql, ["--non-existing-option"], [], stdIn, stdOut, default));
    }
    
    [Fact]
    public async Task RunShell()
    {
        var (shell, args) = Shell("echo HelloWorld", "echo HelloWorld");
        var expected = $"HelloWorld{Environment.NewLine}";
        ShortCmdRunner.Run(shell, args).Should().Be(expected);
        (await LongCmdRunner.RunAsync(shell, args, [], null, default)).Should().Be(expected);
    }

    /// <summary>
    /// The command waits if the buffer of either output is full, so both must be read at the same time
    /// </summary>
    [Fact]
    public async Task MuchOutputAndErrors()
    {
        var content = new string('a', 500_000);
        using var file = TempFile.Create(content);
        var (shell, args) = GetCommand(0);
        ShortCmdRunner.Run(shell, args).Should().Be(content);
        (await LongCmdRunner.RunAsync(shell, args, [], null, default)).Should().Be(content);

        (shell, args) = GetCommand(3);
        var ex = Assert.Throws<PgToolCommandFailedException>(() => ShortCmdRunner.Run(shell, args));
        ex.ExitCode.Should().Be(3);
        ex.StdError.Should().Be(content);

        ex = await Assert.ThrowsAsync<PgToolCommandFailedException>(() => LongCmdRunner.RunAsync(shell, args, [], null, default));
        ex.ExitCode.Should().Be(3);
        ex.StdError.Should().Be(content);
        return;

        (string, string[]) GetCommand(int exitCode) => OperatingSystem.IsWindows()
            ? ("cmd.exe", ["/Q", "/D", "/C", "type", file.Path, "&", "type", file.Path, ">&2", "&", "exit", $"{exitCode}"])
            : ("/bin/sh", ["-c", $"cat \"$0\"; cat \"$0\" >&2; exit {exitCode}", file.Path]);
    }

    [Fact]
    public async Task ShortCommandShouldTimeOut()
    {
        // PowerShell usually starts within a second, but can take much longer, so that it is stopped before or just after it writes its ID
        foreach (var seconds in new[] { 2, 8, 30 })
        {
            using var file = new TempFile();
            var (command, args) = Wait(file);
            var run = Task.Run(() => ShortCmdRunner.Run(command, args, new Dictionary<string, string?>(), TimeSpan.FromSeconds(seconds)));

            using var process = await GetProcessAsync(file, run);
            (await FluentActions.Awaiting(() => run).Should().ThrowAsync<OperationCanceledException>())
                .WithMessage($"Process timed out. {command}");
            if (process == null)
                continue;
            await ShouldExitAsync(process);
            return;
        }
        Assert.Fail("The process didn't start in time");
    }

    [Fact]
    public async Task CancelLongCommand()
    {
        using var file = new TempFile();
        var (command, args) = Wait(file);
        using var cts = new CancellationTokenSource();
        var run = LongCmdRunner.RunAsync(command, args, [], null, cts.Token);

        using var process = await GetProcessAsync(file, run);
        process.Should().NotBeNull();
        run.IsCompleted.Should().BeFalse();
        await cts.CancelAsync();
        // The command itself takes a minute
        await FluentActions.Awaiting(() => run.WaitAsync(TimeSpan.FromSeconds(10))).Should().ThrowAsync<OperationCanceledException>();
        await ShouldExitAsync(process!);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void InvalidTimeout(int seconds) =>
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            ShortCmdRunner.Run(Psql, ["--version"], new Dictionary<string, string?>(), TimeSpan.FromSeconds(seconds)));

    [Fact]
    public async Task CommandDoesNotExist()
    {
        var command = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        Assert.Throws<Win32Exception>(() => ShortCmdRunner.Run(command));
        await Assert.ThrowsAsync<Win32Exception>(() => LongCmdRunner.RunAsync(command, [], [], null, default));
    }

    /// <summary>
    /// The command would otherwise wait forever for its output to be read
    /// </summary>
    [Fact]
    public async Task FailWritingOutput()
    {
        var (shell, args) = Shell("for /L %i in (0,0,1) do @echo y", "exec yes");
        using var stdOut = new MemoryStream(new byte[100]); // Can't grow
        await FluentActions.Awaiting(() => LongCmdRunner.RunAsync(shell, args, [], null, stdOut, default).WaitAsync(TimeSpan.FromSeconds(30)))
            .Should().ThrowAsync<NotSupportedException>();
    }

    private static (string Command, string[] Args) Shell(string windows, string unix) => OperatingSystem.IsWindows()
        ? ("cmd.exe", ["/Q", "/D", "/C", windows])
        : ("/bin/sh", ["-c", unix]);

    /// <summary>
    /// Gets a command that writes its process ID to a file, and then waits. It is a single process
    /// </summary>
    private static (string Command, string[] Args) Wait(TempFile file) => OperatingSystem.IsWindows()
        ? ("powershell.exe", ["-NoProfile", "-NonInteractive", "-Command", $"[IO.File]::WriteAllText('{file.Path}', \"$PID;\"); Start-Sleep 60"])
        : ("/bin/sh", ["-c", $"echo \"$$;\" > '{file.Path}'; exec sleep 60"]);

    /// <summary>
    /// Waits until the process has written its ID. Returns <c>null</c> if the command ends before that, or before the process is opened
    /// </summary>
    private static async Task<Process?> GetProcessAsync(TempFile file, Task run)
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (true)
        {
            using (var stream = new FileStream(file.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                using var reader = new StreamReader(stream);
                var text = await reader.ReadToEndAsync(cts.Token);
                if (text.Contains(';'))
                {
                    try
                    {
                        return Process.GetProcessById(int.Parse(text.Split(';')[0]));
                    }
                    catch (ArgumentException)
                    {
                        return null; // Not running anymore
                    }
                }
            }
            if (run.IsCompleted)
                return null;
            await Task.Delay(20, cts.Token);
        }
    }

    private static async Task ShouldExitAsync(Process process)
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await process.WaitForExitAsync(cts.Token);
    }

    private static readonly string Psql = PgToolFinder.FindPgTool("psql")[0];

    /// <summary>
    /// The options of gzip are different on macOS
    /// </summary>
    private static string Gzip
    {
        get
        {
            if (OperatingSystem.IsWindows())
                //Use gzip.exe from git for Windows
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                    "Git", "usr", "bin", "gzip.exe");

            return "/usr/bin/gzip";
        }
    }

    private static byte[] DecompressGzip(byte[] input)
    {
        using var ms = new MemoryStream(input);
        using var gzip = new GZipStream(ms, CompressionMode.Decompress);
        
        using var output = new MemoryStream();
        gzip.CopyTo(output);
        return output.ToArray();
    }
}
