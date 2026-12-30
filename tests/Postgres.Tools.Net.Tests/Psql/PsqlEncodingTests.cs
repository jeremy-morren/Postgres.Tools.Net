using System.Text;
using Postgres.Tools.Net.Internal;
using Postgres.Tools.Net.Psql;

namespace Postgres.Tools.Net.Tests.Psql;

public class PsqlEncodingTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>
{
    private readonly TestDatabase _database = fixture.Database;

    static PsqlEncodingTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    /// <summary>
    /// pg_dump writes the script in the encoding, and sets client_encoding. In SJIS, BIG5, GBK and others, the second byte
    /// of a character can be a backslash (e.g. 表) or another ASCII character
    /// </summary>
    [Theory]
    [InlineData(PgEncoding.Latin1, "Ünïcödé ¼")]
    [InlineData(PgEncoding.Latin2, "Příliš žluťoučký")]
    [InlineData(PgEncoding.Win1252, "€ “quotes” œ")]
    [InlineData(PgEncoding.Win1251, "Привет")]
    [InlineData(PgEncoding.Koi8R, "Привет")]
    [InlineData(PgEncoding.Sjis, "表示ソース十")]
    [InlineData(PgEncoding.EucJp, "表示ソース十")]
    [InlineData(PgEncoding.EucKr, "안녕하세요")]
    [InlineData(PgEncoding.Big5, "許功蓋")]
    [InlineData(PgEncoding.Gbk, "誠刓")]
    [InlineData(PgEncoding.Gb18030, "誠刓😀")]
    [InlineData(PgEncoding.Uhc, "똠방각하")]
    [InlineData(PgEncoding.Utf8, "表 😀 é")]
    public async Task DumpWithEncoding(PgEncoding encoding, string text)
    {
        await using var source = await TestServer.Latest.CreateDatabaseAsync();
        await source.ExecuteAsync(
            $"""
             CREATE TABLE "{text}" (value text DEFAULT '{text}');
             INSERT INTO "{text}" VALUES ('{text}'), (E'{text}\\{text}\n{text}');
             COMMENT ON TABLE "{text}" IS '{text}';
             """);
        foreach (var columnInserts in new[] { true, false })
        {
            using var file = new TempFile();
            await PgBackup.BackupAsync(
                source.ConnString,
                new PgBackupOptions { Format = PgBackupFormat.Plain, Encoding = encoding, ColumnInserts = columnInserts, FileName = file.Path });
            if (encoding != PgEncoding.Utf8)
                FluentActions.Invoking(() => new UTF8Encoding(false, true).GetString(File.ReadAllBytes(file.Path))).Should().Throw<DecoderFallbackException>();

            using var stream = File.OpenRead(file.Path);
            await using var target = await TestServer.Latest.CreateDatabaseAsync();
            await PsqlRestore.RestoreAsync(target.ConnString, stream);
            (await DumpHelpers.DumpAsync(TestServer.Latest, target.Name))
                .ShouldBeSameScript(await DumpHelpers.DumpAsync(TestServer.Latest, source.Name));
        }
    }

    [Fact]
    public async Task EncodingOption()
    {
        var script = Encoding.Latin1.GetBytes("CREATE TABLE encoding_option AS SELECT 'é' AS a;\nCOPY encoding_option FROM stdin;\nü\n\\.\n");
        await PsqlRestore.RestoreAsync(_database.ConnString, new MemoryStream(script), new PsqlRestoreOptions { Encoding = PgEncoding.Latin1 });
        (await _database.QueryAsync<string>("SELECT string_agg(a, ',' ORDER BY a) FROM encoding_option")).Should().Be("é,ü");
    }

    [Fact]
    public async Task ChangeEncodingInScript()
    {
        var script = (byte[])
        [
            .. Encoding.UTF8.GetBytes("CREATE TABLE change (a text);\nINSERT INTO change VALUES ('1é');\n\\encoding LATIN1\n"),
            .. Encoding.Latin1.GetBytes("INSERT INTO change VALUES ('2é');\nSET NAMES 'SJIS';\n"),
            .. Encoding.GetEncoding(932).GetBytes("INSERT INTO change VALUES ('3表');\nRESET client_encoding;\n"),
            .. Encoding.UTF8.GetBytes("INSERT INTO change VALUES ('4é');\n")
        ];
        await PsqlRestore.RestoreAsync(_database.ConnString, new MemoryStream(script));
        (await _database.QueryAsync<string>("SELECT string_agg(a, ',' ORDER BY a) FROM change")).Should().Be("1é,2é,3表,4é");
    }

    /// <summary>
    /// The data has its own encoding
    /// </summary>
    [Fact]
    public async Task CopyWithEncoding()
    {
        var script = (byte[])
        [
            .. "CREATE TABLE copy_encoding (a text);\nCOPY copy_encoding FROM stdin WITH (ENCODING 'LATIN1');\n"u8,
            .. Encoding.Latin1.GetBytes("é\n\\.\n"),
            .. Encoding.UTF8.GetBytes("INSERT INTO copy_encoding VALUES ('ü');\n")
        ];
        await PsqlRestore.RestoreAsync(_database.ConnString, new MemoryStream(script));
        (await _database.QueryAsync<string>("SELECT string_agg(a, ',' ORDER BY a) FROM copy_encoding")).Should().Be("é,ü");
    }

    [Fact]
    public async Task ByteOrderMark()
    {
        var script = (byte[])[0xEF, 0xBB, 0xBF, .. "SELECT 1;"u8];
        (await PsqlRestore.RestoreAsync(_database.ConnString, new MemoryStream(script))).StatementCount.Should().Be(1);
    }

    /// <summary>
    /// Text must never be silently replaced
    /// </summary>
    [Theory]
    [InlineData("CREATE TABLE invalid_1 AS SELECT 'é' AS a;")]
    [InlineData("CREATE TABLE invalid_2 (a text);\nCOPY invalid_2 FROM stdin;\né\n\\.\n")]
    public async Task InvalidText(string script)
    {
        await FluentActions.Awaiting(() => PsqlRestore.RestoreAsync(_database.ConnString, new MemoryStream(Encoding.Latin1.GetBytes(script))))
            .Should().ThrowAsync<PsqlScriptException>();
    }

    [Fact]
    public async Task NotSupportedEncoding()
    {
        await FluentActions.Awaiting(() => PsqlRestore.RestoreAsync(
                _database.ConnString, new MemoryStream("SELECT 1;"u8.ToArray()), new PsqlRestoreOptions { Encoding = PgEncoding.EucTw }))
            .Should().ThrowAsync<NotSupportedException>().WithMessage("*EUC_TW*");
    }

    [Theory]
    [InlineData("EUC_TW")]
    [InlineData("invalid")]
    public void NotSupportedEncodingName(string name)
    {
        FluentActions.Invoking(() => PsqlEncodings.Get(name)).Should().Throw<NotSupportedException>().WithMessage($"*{name}*");
    }

    /// <summary>
    /// The enum must have every encoding of the server
    /// </summary>
    [Fact]
    public async Task EncodingNames()
    {
        var names = await _database.QueryAsync<string>(
            "SELECT string_agg(pg_encoding_to_char(i), ',') FROM generate_series(0, 100) i WHERE pg_encoding_to_char(i) <> ''");
        AllEncodings.Select(e => e.ToPgName()).Except(["MULE_INTERNAL"])
            .Should().BeEquivalentTo(names.Split(',').Except(["MULE_INTERNAL"]));
    }

    /// <summary>
    /// The documentation of <see cref="PsqlRestoreOptions.Encoding"/> lists the encodings that aren't supported
    /// </summary>
    [Fact]
    public void SupportedEncodings()
    {
        PgEncoding[] notSupported =
        [
            PgEncoding.EucTw, PgEncoding.EucJis2004, PgEncoding.ShiftJis2004, PgEncoding.MuleInternal,
            PgEncoding.Latin6, PgEncoding.Latin8, PgEncoding.Latin10
        ];
        foreach (var encoding in AllEncodings.Except(notSupported))
            PsqlEncodings.Get(encoding.ToPgName()).Name.Should().Be(encoding.ToPgName());
        foreach (var encoding in notSupported)
            FluentActions.Invoking(() => PsqlEncodings.Get(encoding.ToPgName())).Should().Throw<NotSupportedException>();
    }

    private static IEnumerable<PgEncoding> AllEncodings => Enum.GetValues(typeof(PgEncoding)).Cast<PgEncoding>();
}
