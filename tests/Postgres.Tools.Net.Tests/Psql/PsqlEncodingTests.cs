using System.Text;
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
    [InlineData("LATIN1", "Ünïcödé ¼")]
    [InlineData("LATIN2", "Příliš žluťoučký")]
    [InlineData("WIN1252", "€ “quotes” œ")]
    [InlineData("WIN1251", "Привет")]
    [InlineData("KOI8R", "Привет")]
    [InlineData("SJIS", "表示ソース十")]
    [InlineData("EUC_JP", "表示ソース十")]
    [InlineData("EUC_KR", "안녕하세요")]
    [InlineData("BIG5", "許功蓋")]
    [InlineData("GBK", "誠刓")]
    [InlineData("GB18030", "誠刓😀")]
    [InlineData("UHC", "똠방각하")]
    [InlineData("UTF8", "表 😀 é")]
    public async Task DumpWithEncoding(string encoding, string text)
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
            using var stream = new MemoryStream();
            await PgBackup.BackupAsync(
                source.ConnString,
                new PgBackupOptions { Format = PgBackupFormat.Plain, Encoding = encoding, ColumnInserts = columnInserts },
                stream);
            if (encoding != "UTF8")
                FluentActions.Invoking(() => new UTF8Encoding(false, true).GetString(stream.ToArray())).Should().Throw<DecoderFallbackException>();

            stream.Position = 0;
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
        await PsqlRestore.RestoreAsync(_database.ConnString, new MemoryStream(script), new PsqlRestoreOptions { Encoding = "LATIN1" });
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

    [Theory]
    [InlineData("EUC_TW")]
    [InlineData("invalid")]
    public async Task NotSupportedEncoding(string encoding)
    {
        await FluentActions.Awaiting(() => PsqlRestore.RestoreAsync(
                _database.ConnString, new MemoryStream("SELECT 1;"u8.ToArray()), new PsqlRestoreOptions { Encoding = encoding }))
            .Should().ThrowAsync<NotSupportedException>().WithMessage($"*{encoding}*");
    }
}
