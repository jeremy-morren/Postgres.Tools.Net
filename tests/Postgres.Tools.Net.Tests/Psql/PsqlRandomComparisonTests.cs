using System.Text;
using Postgres.Tools.Net.Commands;
using Postgres.Tools.Net.Psql;

namespace Postgres.Tools.Net.Tests.Psql;

/// <summary>
/// Compares random scripts with the real <c>psql</c>. They have names, literals and data that look like commands,
/// which must never be executed if psql doesn't execute them
/// </summary>
public class PsqlRandomComparisonTests
{
    private const int ScriptsPerBatch = 15;

    /// <summary>
    /// Different seeds can be tested by setting <c>PG_RANDOM_SEED</c>
    /// </summary>
    private static readonly int FirstSeed = int.Parse(Environment.GetEnvironmentVariable("PG_RANDOM_SEED") ?? "1000");

    private static readonly string[] Parts =
    [
        "'", "''", "\"", "\"\"", "$$", "$a$", "$a", "$1", "/*", "*/", "--", "\n--", "\n", "\r", "\r\n", ";", ";\n", "\\;", "\\:", "(", ")", "[", "]",
        "E'", "e'\\''", "\\'", "U&'", "U&\"", "x'", "b'", "n'", "N''", " ", "\t", "\v", "\f", "::", ":", ":x", ":'x'", ":\"x\"", ":{?x}", ":{", ":=",
        "begin", " BEGIN ATOMIC ", " end ", "END;", " case ", "CREATE FUNCTION f() ", "create or replace procedure p ", "select 1", " copy ", "from", "stdin",
        "..", "1..2", "1e", "1e+", "0x", "0xg", "1_0", ".5", "+", "-", "+-", "=-", "@-", "~", "/", "*", "%", "UESCAPE '!'",
        "日", "é", "\u00a0", "\u2028", "\ufeff", "\u0085", "😀", "\\.", "\n\\.\n",
        "\n\\echo 'a\n", "\n\\echo a;b \\\\ select 2;\n", "\n\\if false\n", "\n\\if true\n", "\n\\else\n", "\n\\endif\n", "\n\\restrict k\n",
        "\n\\unrestrict k\n", "\n\\unrestrict wrong\n", "\n\\! echo a\n", "\n\\r\n", "\n\\p\n", "\n\\g\n", "\n\\set x 'a''b\\\\c'\n", "\n\\x\n"
    ];

    private static readonly string[] Lines =
    [
        "\\\\.", "\\\\.\r", "\\. ", " \\.", "\\.\\.", "\\N", "\\", "\\\\", "\r\\.", "a\r", "", "';DROP TABLE x;", "\\! a", "\\restrict k", "$$", "/*",
        "日本", "\t", "COPY x FROM stdin;", "\\.x", "a\\.", "\u2028\\."
    ];

    public static TheoryData<int> Batches => new(Enumerable.Range(0, 6));

    [Theory]
    [MemberData(nameof(Batches))]
    public async Task ShouldSendSameAsPsql(int batch)
    {
        for (var i = 0; i < ScriptsPerBatch; i++)
        {
            var seed = FirstSeed + batch * ScriptsPerBatch + i;
            var script = CreateScript(new Random(seed));
            try
            {
                await PsqlComparisonTests.CompareAsync(script, PsqlCommandResult.Unknown);
            }
            catch (PsqlScriptException e) when (e.InnerException is PsqlNotSupportedException)
            {
                // Nothing after it is executed
            }
            catch (PgToolCommandFailedException e) when (e.Message.Contains("unexpected COPY_IN"))
            {
                // psql disconnects if it doesn't expect COPY
            }
            catch (Exception e)
            {
                throw new InvalidOperationException($"The script of seed {seed} is different: {e.Message}\n{script}", e);
            }
        }
    }

    private static string CreateScript(Random random)
    {
        var script = new StringBuilder("SELECT 0;\n");
        for (var i = 0; i < 12; i++)
        {
            var text = string.Concat(Enumerable.Range(0, random.Next(1, 6)).Select(_ => Parts[random.Next(Parts.Length)]));
            var identifier = $"\"{text.Replace("\"", "\"\"")}\"";
            switch (random.Next(3))
            {
                case 0: // Quoted in the same way as pg_dump
                    script.Append($"CREATE TABLE {identifier} (a text DEFAULT '{text.Replace("'", "''")}');\n");
                    script.Append($"COMMENT ON TABLE a IS E'{text.Replace("\\", "\\\\").Replace("'", "''")}';\nDO $body${text}$body$;\n");
                    break;
                case 1:
                    script.Append($"COPY public.{identifier} (a, {identifier}) FROM stdin;\n");
                    if (random.Next(4) == 0)
                        script.Append('z', random.Next(65400, 65600)).Append('\n'); // The size of the buffer
                    for (var line = random.Next(6); line > 0; line--)
                        script.Append(Lines[random.Next(Lines.Length)]).Append('\n');
                    script.Append("\\.\n\nSELECT 'after copy';\n");
                    break;
                default: // Could be in any state after this
                    script.Append(text);
                    break;
            }
        }
        // At the end of the script, psql also sends whitespace
        return script.Append(";\n").ToString();
    }
}
