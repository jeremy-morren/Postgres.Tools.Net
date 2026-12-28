using System.IO.Compression;
using System.Text;
using Postgres.Tools.Net.Commands;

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
        await using var stdIn = new FailingStream();
        await FluentActions.Awaiting(() => LongCmdRunner.RunAsync(Gzip, ["--stdout"], [], stdIn, default))
            .Should().ThrowAsync<IOException>().WithMessage("Connection lost");
    }

    private sealed class FailingStream : MemoryStream
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            throw new IOException("Connection lost");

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
    
    /// <summary>
    /// The options of gzip are different on macOS
    /// </summary>
    private static readonly string Psql = PgToolFinder.FindPgTool("psql")[0];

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