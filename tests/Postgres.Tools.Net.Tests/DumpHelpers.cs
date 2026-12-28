using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace Postgres.Tools.Net.Tests;

public static partial class DumpHelpers
{
    /// <summary>
    /// Dumps everything in a database as a script, to compare databases
    /// </summary>
    public static async Task<string> DumpAsync(TestServer server, string database, PgBackupOptions? options = null)
    {
        options ??= new PgBackupOptions();
        options.Format = PgBackupFormat.Plain;
        options.ToolSelection = PgToolSelection.PreferMatchingVersion;
        using var stream = new MemoryStream();
        await PgBackup.BackupAsync(server.MasterConnString, options, database, stream);
        return ReadScript(stream.ToArray());
    }

    /// <summary>
    /// Reads a script, decompressing it if it is compressed, without the <c>\restrict</c> commands
    /// </summary>
    /// <remarks>
    /// The key of the <c>\restrict</c> commands is random
    /// </remarks>
    public static string ReadScript(byte[] script)
    {
        using var input = new MemoryStream(script);
        using Stream stream = script is [0x1f, 0x8b, ..] ? new GZipStream(input, CompressionMode.Decompress) : input;
        using var reader = new StreamReader(stream, new UTF8Encoding(false, true));
        return RestrictRegex().Replace(reader.ReadToEnd(), "");
    }

    /// <summary>
    /// Sorts the rows in the data of tables, since a restore doesn't always keep their physical order
    /// </summary>
    private static List<string> SortRows(string script)
    {
        var result = new List<string>();
        var start = -1;
        foreach (var line in script.Split('\n'))
        {
            if (start >= 0 && line == "\\.")
            {
                result.Sort(start, result.Count - start, StringComparer.Ordinal);
                start = -1;
            }
            result.Add(line);
            if (line.StartsWith("COPY ") && line.EndsWith(" FROM stdin;"))
                start = result.Count;
        }
        return result;
    }

    /// <summary>
    /// Compares scripts. The message for large strings would otherwise be too large
    /// </summary>
    public static void ShouldBeSameScript(this string actual, string expected)
    {
        if (actual == expected) return;

        var actualLines = SortRows(actual);
        var expectedLines = SortRows(expected);
        if (actualLines.SequenceEqual(expectedLines)) return;

        var index = 0;
        while (index < actualLines.Count && index < expectedLines.Count && actualLines[index] == expectedLines[index])
            index++;
        Assert.Fail($"Scripts differ at line {index + 1} (of {expectedLines.Count} expected, {actualLines.Count} actual)\n" +
                    $"Expected:\n{GetContext(expectedLines)}\n\nActual:\n{GetContext(actualLines)}");
        return;

        string GetContext(List<string> lines) =>
            string.Join('\n', lines.Skip(Math.Max(0, index - 3)).Take(7).Select(l => l.Length > 200 ? l[..200] + "..." : l));
    }

    [GeneratedRegex(@"^\\(un)?restrict .*(\r?\n)?", RegexOptions.Multiline)]
    private static partial Regex RestrictRegex();
}
