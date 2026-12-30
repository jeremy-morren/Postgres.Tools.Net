using Postgres.Tools.Net.Tools;

namespace Postgres.Tools.Net.Tests;

/// <summary>
/// Tests finding the tools on all platforms, with a file system that isn't real
/// </summary>
public class PgToolPlatformTests
{
    /// <summary>
    /// Default installations: where the tool is, and its version
    /// </summary>
    public static TheoryData<string, string, string> Installations => new()
    {
        { "Windows", @"C:\Program Files\PostgreSQL\18\bin\pg_dump.exe", "18.7" },
        { "Windows", @"C:\Program Files (x86)\PostgreSQL\10\bin\pg_dump.exe", "10.23" },
        { "Windows", @"C:\Users\user\scoop\apps\postgresql\current\bin\pg_dump.exe", "18.7" },
        { "Windows", @"C:\Users\user\scoop\apps\postgresql16\current\bin\pg_dump.exe", "16.3" },
        { "Windows", @"D:\tools\pg\pg_dump.exe", "17.1" }, // PATH
        { "Linux", "/usr/lib/postgresql/16/bin/pg_dump", "16.6" }, // Debian, Ubuntu
        { "Linux", "/usr/pgsql-17/bin/pg_dump", "17.2" }, // Red Hat, Fedora, Rocky, Amazon
        { "Linux", "/usr/libexec/postgresql17/pg_dump", "17.2" }, // Alpine
        { "Linux", "/usr/lib/postgresql17/bin/pg_dump", "17.2" }, // SUSE
        { "Linux", "/usr/lib64/postgresql-17/bin/pg_dump", "17.2" }, // Gentoo
        { "Linux", "/opt/PostgreSQL/15/bin/pg_dump", "15.1" }, // EnterpriseDB
        { "Linux", "/usr/edb/as16/bin/pg_dump", "16.1" }, // EnterpriseDB Advanced Server
        { "Linux", "/home/linuxbrew/.linuxbrew/opt/postgresql@16/bin/pg_dump", "16.1" }, // Homebrew
        { "Linux", "/run/current-system/sw/bin/pg_dump", "16.1" }, // NixOS
        { "Linux", "/usr/local/bin/pg_dump", "18.0" }, // postgres:alpine image
        { "Linux", "/usr/bin/pg_dump", "18.0" }, // Arch, Fedora
        { "Linux", "/custom/bin/pg_dump", "18.0" }, // PATH
        { "MacOS", "/opt/homebrew/opt/postgresql@17/bin/pg_dump", "17.4" }, // Homebrew
        { "MacOS", "/opt/homebrew/opt/libpq/bin/pg_dump", "18.0" },
        { "MacOS", "/usr/local/opt/postgresql@14/bin/pg_dump", "14.1" }, // Homebrew on Intel
        { "MacOS", "/Applications/Postgres.app/Contents/Versions/16/bin/pg_dump", "16.4" },
        { "MacOS", "/Library/PostgreSQL/15/bin/pg_dump", "15.1" }, // EnterpriseDB
        { "MacOS", "/opt/local/lib/postgresql16/bin/pg_dump", "16.4" }, // MacPorts
        { "MacOS", "/custom/bin/pg_dump", "18.0" }, // PATH
        { "Other", "/usr/local/bin/pg_dump", "16.4" }, // FreeBSD
        { "Other", "/usr/pkg/bin/pg_dump", "16.4" }, // NetBSD
        { "Other", "/custom/bin/pg_dump", "16.4" } // PATH
    };

    [Theory]
    [MemberData(nameof(Installations))]
    public void FindDefault(string os, string file, string version)
    {
        var platform = new FakePlatform(os).Add(file, version);

        PgToolFinder.FindPgTool(platform, "pg_dump").Should().Equal(file);
        PgToolFinder.FindPgTool(platform, "pg_dump", Version.Parse(version)).Should().Be(file);
        PgToolFinder.GetToolVersion(platform, file).Should().Be(Version.Parse(version));
        FluentActions.Invoking(() => PgToolFinder.FindPgTool(platform, "psql")).Should().Throw<PgToolNotFoundException>();
    }

    [Theory]
    [InlineData("Windows")]
    [InlineData("Linux")]
    [InlineData("MacOS")]
    [InlineData("Other")]
    public void NothingInstalled(string os)
    {
        FluentActions.Invoking(() => PgToolFinder.FindPgTool(new FakePlatform(os), "pg_dump"))
            .Should().Throw<PgToolNotFoundException>().WithMessage("*'pg_dump'*Searched: *PATH*");
    }

    [Theory]
    [InlineData("14.2", "/usr/lib/postgresql/14", "/usr/lib/postgresql/14")]
    [InlineData("14.99", "/usr/lib/postgresql/14", "/usr/lib/postgresql/14")] // The minor version doesn't matter
    [InlineData("13.1", null, "/usr/lib/postgresql/14")] // The next newer version
    [InlineData("9.6", null, "/usr/lib/postgresql/14")]
    [InlineData("15.0", null, "/usr/lib/postgresql/16")]
    [InlineData("16.1", "/usr/lib/postgresql/16", "/usr/lib/postgresql/16")]
    [InlineData("17.0", null, "/opt/PostgreSQL/18")]
    [InlineData("18.0", "/opt/PostgreSQL/18", "/opt/PostgreSQL/18")] // The latest minor version
    [InlineData("19.0", null, null)] // Newer than all
    public void SelectVersion(string server, string? match, string? prefer)
    {
        var platform = new FakePlatform("Linux")
            .Add("/usr/lib/postgresql/14/bin/pg_dump", "14.5")
            .Add("/usr/lib/postgresql/16/bin/pg_dump", "16.6")
            .Add("/usr/lib/postgresql/18/bin/pg_dump", "18.1")
            .Add("/opt/PostgreSQL/18/bin/pg_dump", "18.10")
            .Add("/usr/local/bin/pg_dump", null); // Can't run
        var version = Version.Parse(server);

        Check(PgToolSelection.ExactVersion, match);
        Check(PgToolSelection.PreferMatchingVersion, prefer);
        Check(PgToolSelection.Newest, prefer == null ? null : "/opt/PostgreSQL/18");
        default(PgToolSelection).Should().Be(PgToolSelection.ExactVersion);
        return;

        void Check(PgToolSelection selection, string? expected)
        {
            var find = () => PgToolFinder.FindPgTool(platform, "pg_dump", version, null, selection);
            if (expected != null)
            {
                find().Should().Be($"{expected}/bin/pg_dump");
                return;
            }
            var required = selection == PgToolSelection.ExactVersion ? $"{version.Major}. " : $"{version.Major} or later. ";
            var message = find.Should().Throw<PgToolNotFoundException>().WithMessage(
                $"*{server}*requires version {required}*14.5 (/usr/lib/postgresql/14/bin/pg_dump)*18.10*Failed to run: /usr/local/bin/pg_dump (library missing)*").Which.Message;
            // Only suggests this if it would help
            message.Contains("PgToolSelection.PreferMatchingVersion").Should().Be(prefer != null);
        }
    }

    [Fact]
    public void PreReleaseVersion()
    {
        var platform = new FakePlatform("Linux").Add("/usr/lib/postgresql/19/bin/pg_dump", "19beta1");
        PgToolFinder.FindPgTool(platform, "pg_dump", new Version(18, 1), null, PgToolSelection.PreferMatchingVersion).Should().Be("/usr/lib/postgresql/19/bin/pg_dump");
    }

    [Fact]
    public void WrapperAndLinks()
    {
        var platform = new FakePlatform("Linux")
            .Add("/usr/lib/postgresql/16/bin/pg_dump", "16.6")
            .Add("/usr/bin/pg_dump", "16.6")
            .Link("/usr/bin/pg_dump", "/usr/share/postgresql-common/pg_wrapper")
            .Add("/usr/local/bin/pg_dump", "16.6")
            .Link("/usr/local/bin/pg_dump", "/usr/lib/postgresql/16/bin/pg_dump");
        PgToolFinder.FindPgTool(platform, "pg_dump").Should().Equal("/usr/lib/postgresql/16/bin/pg_dump");
    }

    /// <summary>
    /// The bin directory, the directory of a version, and the parent of all versions are accepted
    /// </summary>
    [Theory]
    [InlineData("Windows", @"D:\pg", @"D:\pg\16\bin\pg_dump.exe")]
    [InlineData("Windows", @"D:\pg\", @"D:\pg\16\bin\pg_dump.exe")]
    [InlineData("Windows", @"D:\pg\16", @"D:\pg\16\bin\pg_dump.exe")]
    [InlineData("Windows", @"D:\pg\16\bin", @"D:\pg\16\bin\pg_dump.exe")]
    [InlineData("Linux", "/custom", "/custom/16/bin/pg_dump")]
    [InlineData("Linux", "/custom/16/", "/custom/16/bin/pg_dump")]
    [InlineData("Linux", "/custom/16/bin", "/custom/16/bin/pg_dump")]
    [InlineData("MacOS", "/custom/16", "/custom/16/bin/pg_dump")]
    public void InstallLocation(string os, string location, string expected)
    {
        var platform = new FakePlatform(os)
            .Add(expected, "16.1")
            .Add(expected.Replace("16", "15"), "15.1")
            // Default locations must not be used
            .Add(os == "Windows" ? @"C:\Program Files\PostgreSQL\16\bin\pg_dump.exe" : "/usr/local/bin/pg_dump", "16.9");
        PgToolFinder.FindPgTool(platform, "pg_dump", new Version(16, 0), location).Should().Be(expected);
        PgToolFinder.FindPgTool(platform, "pg_dump", location).Should().NotContain(f => f.Contains("Program Files") || f.Contains("local"));

        FluentActions.Invoking(() => PgToolFinder.FindPgTool(platform, "pg_dump", location + "missing"))
            .Should().Throw<PgToolNotFoundException>().WithMessage("*does not exist*");
    }

    private sealed class FakePlatform : IPgToolPlatform
    {
        private readonly Dictionary<string, string?> _files;
        private readonly Dictionary<string, string> _links = new();
        private readonly bool _windows;

        public FakePlatform(string os)
        {
            OperatingSystem = Enum.Parse<PgOperatingSystem>(os);
            _windows = OperatingSystem == PgOperatingSystem.Windows;
            _files = new Dictionary<string, string?>(PgInstallLocations.GetPathComparer(this));
        }

        public FakePlatform Add(string file, string? version)
        {
            _files.Add(file, version);
            return this;
        }

        public FakePlatform Link(string file, string target)
        {
            _links.Add(file, target);
            return this;
        }

        public PgOperatingSystem OperatingSystem { get; }

        public string? GetEnvironmentVariable(string name) => (_windows, name) switch
        {
            (true, "ProgramFiles") => @"C:\Program Files",
            (true, "ProgramW6432") => @"C:\Program Files",
            (true, "ProgramFiles(x86)") => @"C:\Program Files (x86)",
            (true, "USERPROFILE") => @"C:\Users\user",
            (true, "PATH") => @"C:\Windows\system32;;""D:\tools\pg\"";D:\missing",
            (false, "PATH") => "/usr/local/bin:/usr/bin::/custom/bin/:/missing",
            _ => null
        };

        private char Separator => _windows ? '\\' : '/';

        public bool FileExists(string path) => _files.ContainsKey(path);

        public bool DirectoryExists(string path) => _files.Keys.Any(f => IsIn(f, path));

        public IReadOnlyList<string> GetDirectoryNames(string path) =>
            _files.Keys.Where(f => IsIn(f, path))
                .Select(f => f[(path.TrimEnd(Separator).Length + 1)..].Split(Separator))
                .Where(p => p.Length > 1)
                .Select(p => p[0])
                .Distinct()
                .ToList();

        private bool IsIn(string file, string directory) =>
            file.StartsWith(directory.TrimEnd(Separator) + Separator, _windows ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

        public string ResolveLink(string path) => _links.TryGetValue(path, out var target) ? target : path;

        public string GetVersionOutput(string path) => _files[path] is { } version
            ? $"pg_dump (PostgreSQL) {version}{(_windows ? "\r\n" : " (Debian)\n")}"
            : throw new InvalidOperationException("library missing");
    }
}
