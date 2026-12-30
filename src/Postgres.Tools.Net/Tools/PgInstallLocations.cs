// ReSharper disable StringLiteralTypo
// ReSharper disable CommentTypo

namespace Postgres.Tools.Net.Tools;

/// <summary>
/// The directories that the tools are installed in, for each platform
/// </summary>
internal static class PgInstallLocations
{
    /// <summary>
    /// Gets the default directories that exist
    /// </summary>
    public static IReadOnlyList<string> GetDefault(IPgToolPlatform platform) =>
        GetPatterns(platform)
            .SelectMany(p => Expand(platform, p))
            .Concat(GetPathDirectories(platform))
            .Distinct(GetPathComparer(platform))
            .ToList();

    /// <summary>
    /// Gets the default directories, where <c>*</c> is any part of a directory name
    /// </summary>
    public static IReadOnlyList<string> GetPatterns(IPgToolPlatform platform)
    {
        switch (platform.OperatingSystem)
        {
            case PgOperatingSystem.Windows:
            {
                // ProgramFiles is the x86 directory if this process is x86
                var patterns = new[] { "ProgramW6432", "ProgramFiles", "ProgramFiles(x86)" }
                    .Select(platform.GetEnvironmentVariable)
                    .Where(d => !string.IsNullOrEmpty(d))
                    // EnterpriseDB installer (which winget and chocolatey also use)
                    .Select(d => $@"{d}\PostgreSQL\*\bin")
                    .ToList();

                var scoop = platform.GetEnvironmentVariable("SCOOP");
                if (string.IsNullOrEmpty(scoop) && platform.GetEnvironmentVariable("USERPROFILE") is { Length: > 0 } profile)
                    scoop = $@"{profile}\scoop";
                if (!string.IsNullOrEmpty(scoop))
                    patterns.Add($@"{scoop}\apps\postgresql*\current\bin");
                return patterns.Distinct().ToList();
            }

            case PgOperatingSystem.Linux:
                return
                [
                    "/usr/lib/postgresql/*/bin", // Debian and Ubuntu
                    "/usr/pgsql-*/bin", // Red Hat and SUSE, from the PostgreSQL repository
                    "/usr/libexec/postgresql*", // Alpine
                    "/usr/lib/postgresql*/bin", // SUSE
                    "/usr/lib64/postgresql*/bin", // Gentoo
                    "/opt/PostgreSQL/*/bin", // EnterpriseDB installer
                    "/usr/edb/as*/bin", // EnterpriseDB Advanced Server
                    "/home/linuxbrew/.linuxbrew/opt/postgresql@*/bin", // Homebrew
                    "/home/linuxbrew/.linuxbrew/opt/libpq/bin",
                    "/run/current-system/sw/bin", // NixOS
                    "/usr/local/pgsql/bin", // Default when built from source
                    "/usr/local/bin", // Docker image that uses Alpine
                    "/usr/bin"
                ];

            case PgOperatingSystem.MacOS:
                return
                [
                    "/opt/homebrew/opt/postgresql@*/bin", // Homebrew on ARM
                    "/opt/homebrew/opt/libpq/bin",
                    "/usr/local/opt/postgresql@*/bin", // Homebrew on Intel
                    "/usr/local/opt/libpq/bin",
                    "/Applications/Postgres.app/Contents/Versions/*/bin",
                    "/Library/PostgreSQL/*/bin", // EnterpriseDB installer
                    "/opt/local/lib/postgresql*/bin", // MacPorts
                    "/usr/local/pgsql/bin", // Default when built from source
                    "/opt/homebrew/bin",
                    "/usr/local/bin"
                ];

            default:
                return
                [
                    "/usr/local/pgsql/bin",
                    "/usr/local/bin", // FreeBSD and OpenBSD
                    "/usr/pkg/bin", // NetBSD
                    "/usr/bin"
                ];
        }
    }

    /// <summary>
    /// Finds the directories that match a pattern
    /// </summary>
    private static IEnumerable<string> Expand(IPgToolPlatform platform, string pattern)
    {
        var separator = GetSeparator(platform);
        var parts = pattern.Split(separator);
        IEnumerable<string> directories = [parts[0]];
        foreach (var part in parts.Skip(1))
        {
            directories = part.Contains('*')
                ? directories.SelectMany(d => platform.GetDirectoryNames(d + separator)
                    .Where(n => IsMatch(n, part))
                    .Select(n => $"{d}{separator}{n}"))
                : directories.Select(d => $"{d}{separator}{part}");
        }
        return directories.Where(platform.DirectoryExists);

        // None of the patterns has more than one wildcard in a name
        static bool IsMatch(string name, string pattern)
        {
            var star = pattern.IndexOf('*');
            var suffix = pattern[(star + 1)..];
            return name.Length >= pattern.Length - 1 
                   && name.StartsWith(pattern[..star], StringComparison.Ordinal)
                   && name.EndsWith(suffix, StringComparison.Ordinal);
        }
    }

    private static IEnumerable<string> GetPathDirectories(IPgToolPlatform platform)
    {
        var windows = platform.OperatingSystem == PgOperatingSystem.Windows;
        return (platform.GetEnvironmentVariable("PATH") ?? "")
            .Split(windows ? ';' : ':', StringSplitOptions.RemoveEmptyEntries)
            .Select(d => d.Trim().Trim('"'))
            .Select(d => d.Length > 1 ? d.TrimEnd(GetSeparator(platform)) : d)
            .Where(platform.DirectoryExists);
    }

    public static char GetSeparator(IPgToolPlatform platform) => platform.OperatingSystem == PgOperatingSystem.Windows ? '\\' : '/';

    public static StringComparer GetPathComparer(IPgToolPlatform platform) =>
        platform.OperatingSystem == PgOperatingSystem.Windows ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
}
