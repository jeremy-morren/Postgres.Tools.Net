namespace Postgres.Tools.Net.Tests;

public class PgBackupCompressionOptionsTests
{
    [Theory]
    [InlineData(PgBackupCompression.None, null, "0")]
    [InlineData(PgBackupCompression.Gzip, null, "gzip")]
    [InlineData(PgBackupCompression.Gzip, 5, "5")] // Also supported by versions before 16
    [InlineData(PgBackupCompression.Gzip, 0, "gzip:0")] // Would disable compression without the method
    [InlineData(PgBackupCompression.Lz4, null, "lz4")]
    [InlineData(PgBackupCompression.Lz4, 12, "lz4:12")]
    [InlineData(PgBackupCompression.Zstd, null, "zstd")]
    [InlineData(PgBackupCompression.Zstd, 3, "zstd:3")]
    [InlineData(PgBackupCompression.Zstd, -5, "zstd:-5")]
    public void Format(PgBackupCompression format, int? level, string expected)
    {
        var result = PgBackupCompressionOptions.Format(format, level);
        result.ToString().Should().Be(expected);
        result.CompressionFormat.Should().Be(format);
        result.Level.Should().Be(level);
        result.Options.Should().BeNull();
        result.RawValue.Should().BeNull();

        PgBackupCompressionOptions.Format(format, level, new Dictionary<string, string>()).ToString().Should().Be(expected);
    }

    [Fact]
    public void FormatWithOptions()
    {
        var result = PgBackupCompressionOptions.Format(PgBackupCompression.Zstd, 3, new Dictionary<string, string> { ["long"] = "on" });
        result.ToString().Should().Be("zstd:level=3,long=on");
        result.Level.Should().Be(3);
        result.Options.Should().Be("long=on");

        GetValue(PgBackupCompression.Zstd, null, ("long", "")).Should().Be("zstd:long");
        GetValue(PgBackupCompression.Zstd, null, ("long", "1"), ("workers", "2")).Should().Be("zstd:long=1,workers=2");
        GetValue(PgBackupCompression.Gzip, null, ("level", "9")).Should().Be("gzip:level=9");
    }

    [Fact]
    public void InvalidFormat()
    {
        Validate(PgBackupCompression.None, 1);
        Validate(PgBackupCompression.None, null, ("long", "on"));
        Validate(PgBackupCompression.Zstd, 3, ("level", "4"));
        Validate(PgBackupCompression.Zstd, null, ("", "on"));
        Validate(PgBackupCompression.Zstd, null, ("long,workers", "1"));
        Validate(PgBackupCompression.Zstd, null, ("long=on", ""));
        Validate(PgBackupCompression.Zstd, null, ("long", "on,workers=1"));
        Validate((PgBackupCompression)100, null);
        return;

        static void Validate(PgBackupCompression format, int? level, params (string, string)[] options) =>
            FluentActions.Invoking(() => GetValue(format, level, options)).Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Raw()
    {
        var result = PgBackupCompressionOptions.Raw("any string");
        result.ToString().Should().Be("any string");
        result.RawValue.Should().Be("any string");
        result.CompressionFormat.Should().BeNull();
        result.Level.Should().BeNull();
        result.Options.Should().BeNull();

        FluentActions.Invoking(() => PgBackupCompressionOptions.Raw("")).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => PgBackupCompressionOptions.Raw(null!)).Should().Throw<ArgumentException>();
    }

    private static string GetValue(PgBackupCompression format, int? level, params (string Name, string Value)[] options) =>
        PgBackupCompressionOptions.Format(format, level, options.ToDictionary(o => o.Name, o => o.Value)).ToString();
}
