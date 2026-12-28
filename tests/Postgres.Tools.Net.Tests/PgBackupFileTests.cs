using System.Text;

namespace Postgres.Tools.Net.Tests;

public class PgBackupFileTests
{
    [Fact]
    public void Text()
    {
        var info = PgBackupFile.GetInfo("--\n-- PostgreSQL database dump\n"u8);
        info.IsText.Should().BeTrue();
        info.Format.Should().Be(PgBackupFormat.Plain);
        info.Compression.Should().Be(PgBackupCompression.None);
        info.ToolVersion.Should().BeNull();

        PgBackupFile.GetInfo([]).IsText.Should().BeTrue();
        PgBackupFile.GetInfo([0xe9, 0xe8]).IsText.Should().BeTrue("the encoding doesn't have to be UTF-8");
        PgBackupFile.GetInfo(Encoding.Unicode.GetBytes("SELECT 1")).IsText.Should().BeFalse("PostgreSQL doesn't support UTF-16");
        PgBackupFile.GetInfo("PGDM"u8).IsText.Should().BeTrue();
        PgBackupFile.GetInfo("SELECT 'PGDMP'"u8).IsText.Should().BeTrue();
    }

    [Fact]
    public void OnlyMagic()
    {
        var info = PgBackupFile.GetInfo("PGDMP"u8);
        info.IsText.Should().BeFalse();
        info.Format.Should().Be(PgBackupFormat.Custom);
        info.ServerVersion.Should().BeNull();
    }

    [Theory]
    [InlineData(new byte[] { 0x1f, 0x8b, 8 }, PgBackupCompression.Gzip)]
    [InlineData(new byte[] { 4, 0x22, 0x4d, 0x18 }, PgBackupCompression.Lz4)]
    [InlineData(new byte[] { 0x28, 0xb5, 0x2f, 0xfd }, PgBackupCompression.Zstd)]
    public void CompressedText(byte[] header, PgBackupCompression expected)
    {
        var info = PgBackupFile.GetInfo(header);
        info.IsText.Should().BeTrue();
        info.Compression.Should().Be(expected);
    }

    [Theory]
    [InlineData("Backup.bin", PgBackupFormat.Custom)]
    [InlineData("Backup.tar", PgBackupFormat.Tar)]
    public async Task Archive(string name, PgBackupFormat format)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "TestFiles", name);
        var content = await File.ReadAllBytesAsync(path);
        Validate(PgBackupFile.GetInfo(content));
        Validate(await PgBackupFile.GetInfoAsync(path));

        using var seekable = new MemoryStream(content);
        seekable.Position = 0;
        Validate(await PgBackupFile.GetInfoAsync(seekable));
        seekable.Position.Should().Be(0);

        // All of the content must be in the returned stream
        var source = new NonSeekableStream(new MemoryStream(content), 7);
        await FluentActions.Awaiting(() => PgBackupFile.GetInfoAsync(source)).Should().ThrowAsync<ArgumentException>();
        var (info, stream) = await PgBackupFile.PeekAsync(source);
        Validate(info);
        using var copy = new MemoryStream();
        await stream.CopyToAsync(copy);
        copy.ToArray().Should().Equal(content);
        await stream.DisposeAsync();
        source.IsDisposed.Should().BeTrue();
        return;

        void Validate(PgBackupInfo value)
        {
            value.Format.Should().Be(format);
            value.IsText.Should().BeFalse();
            value.ServerVersion!.Major.Should().BeInRange(10, 18);
            value.ToolVersion!.Major.Should().BeInRange(10, 18);
        }
    }

    [Fact]
    public async Task DirectoryThatIsNotBackup()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            (await PgBackupFile.GetInfoAsync(directory.FullName)).Format.Should().BeNull();
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "toc.dat.gz"), "");
            (await PgBackupFile.GetInfoAsync(directory.FullName)).Format.Should().Be(PgBackupFormat.Directory);
        }
        finally
        {
            directory.Delete(true);
        }
    }
}
