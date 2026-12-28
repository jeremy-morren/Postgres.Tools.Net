using System.Text;
using Postgres.Tools.Net.Psql.Scanner;

namespace Postgres.Tools.Net.Tests.Psql;

/// <summary>
/// Tests of the scanner on its own. <see cref="PsqlComparisonTests"/> compares it with psql
/// </summary>
public class PsqlScannerTests
{
    /// <summary>
    /// Scripts that are a single command, which has something that could be confused with the end of it
    /// </summary>
    [Theory]
    [InlineData("SELECT 'a;b';")]
    [InlineData("SELECT 'it''s;';")]
    [InlineData("SELECT 'backslash\\';")]
    [InlineData("SELECT E'\\';';")]
    [InlineData("SELECT U&'\\0041;' UESCAPE '!';")]
    [InlineData("SELECT \"a;\"\"b\";")]
    [InlineData("SELECT $$a;b$$;")]
    [InlineData("SELECT $a$ $b$ ; $$ $a$;")]
    [InlineData("SELECT $1;")]
    [InlineData("SELECT a$b$c;")]
    [InlineData("SELECT /* ; /* ; */ ' */ 1;")]
    [InlineData("SELECT (1; 2);")]
    [InlineData("SELECT 1::text, a[1:2], b[:c], 'x' ':y';")]
    [InlineData("CREATE FUNCTION f() RETURNS int BEGIN ATOMIC SELECT 1; SELECT CASE WHEN true THEN 1 END; END;")]
    [InlineData("CREATE OR REPLACE PROCEDURE f() BEGIN ATOMIC SELECT 1; END;")]
    [InlineData("SELECT 'line 1;\nline 2;\n';")]
    [InlineData("SELECT $$\n\\q\n$$;")]
    [InlineData("SELECT 'ünï;', \"日本;\", 日本;")]
    public void SingleCommand(string script) => Scan(script).Should().Equal(script);

    [Theory]
    [InlineData("SELECT 1; SELECT 2;", "SELECT 1;|SELECT 2;")]
    [InlineData("-- comment;\nSELECT 1; -- comment;\nSELECT 2", "SELECT 1;|SELECT 2")]
    [InlineData("SELECT 1 -- a;\n + 1;", "SELECT 1 -- a;\n + 1;")]
    [InlineData("BEGIN; SELECT 1; END;", "BEGIN;|SELECT 1;|END;")]
    [InlineData("SELECT 1\\; SELECT 2;", "SELECT 1; SELECT 2;")]
    [InlineData("SELECT 1 \\g\nSELECT 2;", "SELECT 1 |\\g|SELECT 2;")]
    [InlineData("SELECT :a, :'a', :\"a\", :{?a}, :{?none}, :none, 'x:a', ::a;", "SELECT v, 'v', \"v\", TRUE, FALSE, :none, 'x:a', ::a;")]
    public void Commands(string script, string expected) => string.Join('|', Scan(script)).Should().Be(expected);

    [Theory]
    [InlineData("COPY t FROM stdin;", 1)]
    [InlineData("copy t (a, b) from STDIN WITH (FORMAT csv);", 1)]
    [InlineData("COPY t FROM 'file';", 0)]
    [InlineData("COPY t TO stdout;", 0)]
    [InlineData("SELECT 'copy t from stdin';", 0)]
    [InlineData("COPY t FROM stdin\\; COPY u FROM stdin;", 2)]
    public void CountCopyFromStdin(string script, int expected)
    {
        var scanner = CreateScanner();
        scanner.Setup(Encoding.UTF8.GetBytes(script), true);
        scanner.Scan(new ByteBuffer()).Should().Be(PsqlScanResult.Semicolon);
        scanner.CountCopyFromStdin().Should().Be(expected);
    }

    [Fact]
    public void NonStandardStrings()
    {
        const string script = "SELECT 'a\\';b'; SELECT 2;";
        Scan(script, true).Should().HaveCount(2).And.HaveElementAt(0, "SELECT 'a\\';");
        Scan(script, false).Should().Equal("SELECT 'a\\';b';", "SELECT 2;");
    }

    /// <summary>
    /// Every byte must be matched by a rule, in any state
    /// </summary>
    [Fact]
    public void RandomInputShouldNotBeLost()
    {
        var random = new Random(1);
        string[] parts = ["'", "\"", "$$", "$a$", "/*", "*/", "--", ";", "\\", "(", ")", "E'", "U&'", "x'", "b'", "n'", " ", "k", "1", "1.5e", "0x", "+", "-", "日", "\t", "::", ":", "[", "."];
        for (var i = 0; i < 20000; i++)
        {
            var script = "k" + string.Concat(Enumerable.Range(0, random.Next(20)).Select(_ => parts[random.Next(parts.Length)]));
            var scanner = CreateScanner();
            var output = new ByteBuffer();
            scanner.Setup(Encoding.UTF8.GetBytes(script), true);
            PsqlScanResult result;
            // The backslash of a command isn't in the output, and neither is the one of \;
            while ((result = scanner.Scan(output)) is PsqlScanResult.Semicolon or PsqlScanResult.Backslash) {}
            Normalize(output.ToString()).Should().Be(Normalize(script), "the script is {0}", script);
        }
    }

    private static string Normalize(string text) => text.Replace(" ", "").Replace("\\", "");

    private static PsqlScanner CreateScanner() => new(
        new PsqlScanCallbacks
        {
            GetVariable = (name, quote) => name != "a" ? null : quote switch
            {
                PsqlScanQuoteType.SqlLiteral => "'v'",
                PsqlScanQuoteType.SqlIdentifier => "\"v\"",
                _ => "v"
            },
            EvaluateBacktick = _ => throw new InvalidOperationException(),
            Warn = _ => {}
        },
        new ConditionalStack());

    /// <summary>
    /// Gets the commands of a script, in the same way as the interpreter
    /// </summary>
    private static List<string> Scan(string script, bool standardStrings = true)
    {
        var scanner = CreateScanner();
        var result = new List<string>();
        var buffer = new ByteBuffer();
        foreach (var line in script.Split('\n'))
        {
            if (buffer.Length > 0) buffer.Append('\n');
            scanner.Setup(Encoding.UTF8.GetBytes(line), standardStrings);
            while (true)
            {
                var scan = scanner.Scan(buffer);
                if (scan is PsqlScanResult.Semicolon or PsqlScanResult.Backslash)
                {
                    result.Add(buffer.ToString());
                    buffer.Clear();
                    scanner.Reset();
                }
                if (scan == PsqlScanResult.Backslash)
                {
                    result.Add($"\\{scanner.ScanSlashCommand()}");
                    scanner.ScanSlashCommandEnd();
                }
                if (scan is PsqlScanResult.Incomplete or PsqlScanResult.EndOfLine)
                    break;
            }
            scanner.Finish();
        }
        if (buffer.Length > 0) result.Add(buffer.ToString());
        return result;
    }
}
