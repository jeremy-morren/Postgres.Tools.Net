using System.Text.RegularExpressions;

namespace Postgres.Tools.Net.Tests;

/// <summary>
/// Each property of the options must be passed to the tool. <see cref="OptionsTests"/> executes the tools with them
/// </summary>
public class OptionsArgsTests
{
    /// <summary>
    /// Properties that specify which tool to use, so aren't arguments
    /// </summary>
    private static readonly string[] NotArguments = [nameof(PgBackupOptions.InstallLocation), nameof(PgBackupOptions.ToolSelection)];

    /// <summary>
    /// Properties with a different name than the option
    /// </summary>
    private static readonly Dictionary<string, string> OtherNames = new()
    {
        [nameof(PgBackupOptions.FileName)] = "--file",
        [nameof(PgBackupOptions.Compression)] = "--compress",
        [nameof(PgBackupOptions.IncludeBlobs)] = "--blobs",
        [nameof(PgBackupOptions.ExcludeBlobs)] = "--no-blobs",
        [nameof(PgBackupOptions.UseIfExists)] = "--if-exists",
        [nameof(PgBackupOptions.TablesAndChildren)] = "--table-and-children",
        [nameof(PgBackupOptions.ExcludeTablesAndChildren)] = "--exclude-table-and-children",
        [nameof(PgRestoreOptions.Database)] = "--dbname",
        [nameof(PgRestoreOptions.Indexes)] = "--index"
    };

    public static TheoryData<string> BackupProperties => new(GetProperties(typeof(PgBackupOptions)));

    public static TheoryData<string> RestoreProperties => new(GetProperties(typeof(PgRestoreOptions)));

    internal static IEnumerable<string> GetProperties(Type options) =>
        options.GetProperties().Select(p => p.Name).Except(NotArguments);

    /// <summary>
    /// If this fails for a new property, then add it to <see cref="PgBackupOptions.ArgMap"/>
    /// </summary>
    [Theory]
    [MemberData(nameof(BackupProperties))]
    public void BackupPropertyShouldBeArgument(string name)
    {
        var options = new PgBackupOptions();
        var expected = SetValue(options, name);
        options.GetArgs().Should().Equal(expected);
    }

    /// <summary>
    /// If this fails for a new property, then add it to <see cref="PgRestoreOptions.ArgMap"/>
    /// </summary>
    [Theory]
    [MemberData(nameof(RestoreProperties))]
    public void RestorePropertyShouldBeArgument(string name)
    {
        var options = new PgRestoreOptions();
        var expected = SetValue(options, name);
        options.GetArgs().Should().Equal(expected);
    }

    /// <summary>
    /// Sets a property, and returns the arguments that it should have
    /// </summary>
    private static string[] SetValue(object options, string name)
    {
        var property = options.GetType().GetProperty(name)!;
        var type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
        var (value, expected) = type switch
        {
            _ when type == typeof(bool) => ((object)true, new[] { "" }),
            _ when type == typeof(string) => ("a b", ["=a b"]),
            _ when type == typeof(int) => (-2, ["=-2"]),
            _ when type == typeof(TimeSpan) => (TimeSpan.FromSeconds(1.5), ["=1500"]),
            _ when type == typeof(PgBackupCompressionOptions) => (PgBackupCompressionOptions.Raw("a b"), ["=a b"]),
            _ when type == typeof(PgEncoding) => (PgEncoding.Iso88595, ["=ISO_8859_5"]),
            _ when type == typeof(PgRestrictKey) => (new PgRestrictKey("aB1"), ["=aB1"]),
            _ when type == typeof(PgBackupFormat) => (PgBackupFormat.Directory, ["=directory"]),
#pragma warning disable CA1416 // The tool isn't started
            _ when type == typeof(PgSyncMethod) => (PgSyncMethod.SyncFs, ["=syncfs"]),
#pragma warning restore CA1416
            _ when type == typeof(IReadOnlyList<string>) => (new[] { "a", "b c" }, ["=a", "=b c"]),
            _ when type == typeof(IReadOnlyList<PgBackupSection>) =>
                (new[] { PgBackupSection.PreData, PgBackupSection.Data, PgBackupSection.PostData }, ["=pre-data", "=data", "=post-data"]),
            _ => throw new InvalidOperationException($"The test has no value for {name}")
        };
        property.SetValue(options, value);

        if (!OtherNames.TryGetValue(name, out var option))
        {
            // The names of lists are plural, because the option can be specified multiple times
            var singular = type == typeof(IReadOnlyList<string>) || type == typeof(IReadOnlyList<PgBackupSection>) ? name.TrimEnd('s') : name;
            option = WordRegex.Replace(singular, m => $"-{m.Value.ToLowerInvariant()}").Insert(0, "-");
        }
        return expected.Select(e => option + e).ToArray();
    }

    private static readonly Regex WordRegex = new("[A-Z]");

    [Fact]
    public void EachArgumentShouldHaveProperty()
    {
        PgBackupOptions.ArgMap.Should().HaveCount(BackupProperties.Count);
        PgRestoreOptions.ArgMap.Should().HaveCount(RestoreProperties.Count);
    }

    [Fact]
    public void DefaultsShouldNotBeArguments()
    {
        new PgBackupOptions().GetArgs().Should().BeEmpty();
        new PgRestoreOptions().GetArgs().Should().BeEmpty();
    }

    [Fact]
    public void ToolSettingsShouldNotBeArguments()
    {
        new PgBackupOptions { InstallLocation = "a", ToolSelection = PgToolSelection.Newest }.GetArgs().Should().BeEmpty();
        new PgRestoreOptions { InstallLocation = "a", ToolSelection = PgToolSelection.Newest }.GetArgs().Should().BeEmpty();
    }

    [Theory]
    [InlineData(PgBackupFormat.Plain, "--format=plain")]
    [InlineData(PgBackupFormat.Custom, "--format=custom")]
    [InlineData(PgBackupFormat.Directory, "--format=directory")]
    [InlineData(PgBackupFormat.Tar, "--format=tar")]
    public void Formats(PgBackupFormat format, string expected)
    {
        new PgBackupOptions { Format = format }.GetArgs().Should().Equal(expected);
        new PgRestoreOptions { Format = format }.GetArgs().Should().Equal(expected);
    }

    [Fact]
    public void MultipleOptions()
    {
        new PgBackupOptions { Tables = ["a", "b"], NoComments = true, Jobs = 4 }.GetArgs()
            .Should().BeEquivalentTo("--table=a", "--table=b", "--no-comments", "--jobs=4");
    }

    [Theory]
    [InlineData("")]
    [InlineData("a b")]
    [InlineData("a-b")]
    [InlineData("é")]
    public void InvalidRestrictKey(string value)
    {
        FluentActions.Invoking(() => new PgRestrictKey(value)).Should().Throw<ArgumentException>();
    }

    [Fact]
    public void InvalidEncoding()
    {
        var options = new PgBackupOptions { Encoding = (PgEncoding)(-1) };
        options.Invoking(o => o.GetArgs().ToList()).Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void NullInListShouldThrow()
    {
        var options = new PgBackupOptions { Tables = ["a", null!] };
        options.Invoking(o => o.GetArgs().ToList()).Should().Throw<ArgumentException>();
    }
}
