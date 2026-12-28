// ReSharper disable StringLiteralTypo
// ReSharper disable CommentTypo

using System.Text.RegularExpressions;
using JetBrains.Annotations;
using Postgres.Tools.Net.Tools;

namespace Postgres.Tools.Net;

/// <summary>
/// Finds the PostgreSQL tools on the system.
/// </summary>
/// <remarks>
/// <para>
/// By default, the tools are searched for in the installation directories of the platform, and in <c>PATH</c>.
/// For example, <c>PostgreSQL\*\bin</c> in Program Files on Windows, <c>/usr/lib/postgresql/*/bin</c> on Debian,
/// and <c>/opt/homebrew/opt/postgresql@*/bin</c> on macOS.
/// </para>
/// <para>
/// The tools support servers of an older major version, but not of a newer one.
/// See <see cref="PgToolSelection"/> for which version is used.
/// </para>
/// </remarks>
[PublicAPI]
public static class PgToolFinder
{
    /// <summary>
    /// Finds all instances of the PostgreSQL tool with the specified name.
    /// </summary>
    /// <param name="toolName">Postgres tool name</param>
    /// <param name="installLocation">
    /// Directory to search, including subdirectories, instead of the default directories of the platform.
    /// It can contain multiple versions.
    /// </param>
    /// <exception cref="PgToolNotFoundException">The tool was not found</exception>
    public static IReadOnlyList<string> FindPgTool(string toolName, string? installLocation = null) =>
        FindPgTool(PgToolPlatform.Instance, toolName, installLocation);

    /// <summary>
    /// Finds the version of the PostgreSQL tool with the specified name to use for a server version.
    /// </summary>
    /// <remarks>
    /// Only the major version matters. If there are multiple minor versions of it, then the latest is used
    /// </remarks>
    /// <param name="toolName">Postgres tool name</param>
    /// <param name="version">Server version</param>
    /// <param name="installLocation">
    /// Directory to search, including subdirectories, instead of the default directories of the platform.
    /// It can contain multiple versions.
    /// </param>
    /// <param name="selection">Which version to use</param>
    /// <exception cref="PgToolNotFoundException">No version that can be used was found</exception>
    public static string FindPgTool(
        string toolName,
        Version version,
        string? installLocation = null,
        PgToolSelection selection = PgToolSelection.MatchVersion) =>
        FindPgTool(PgToolPlatform.Instance, toolName, version, installLocation, selection);

    /// <summary>
    /// Gets the version of a PostgreSQL tool
    /// </summary>
    public static Version GetToolVersion(string tool) => GetToolVersion(PgToolPlatform.Instance, tool);

    #region Implementation

    /// <summary>
    /// Limits how deep to search an install location, since it could have links that are circular
    /// </summary>
    private const int MaxDepth = 5;

    internal static IReadOnlyList<string> FindPgTool(IPgToolPlatform platform, string toolName, string? installLocation = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(toolName);

        var directories = GetSearchDirectories(platform, installLocation);
        var result = FindPgTool(platform, toolName, directories);
        if (result.Count > 0)
            return result;

        var searched = installLocation == null ? PgInstallLocations.GetPatterns(platform).Append("PATH") : [installLocation];
        throw new PgToolNotFoundException(
            $"Could not find the PostgreSQL tool '{toolName}'. Searched: {string.Join(", ", searched)}. " +
            "If it is installed, specify the install location");
    }

    private static List<string> FindPgTool(IPgToolPlatform platform, string toolName, IEnumerable<string> directories)
    {
        var separator = PgInstallLocations.GetSeparator(platform);
        var fileName = platform.OperatingSystem == PgOperatingSystem.Windows ? $"{toolName}.exe" : toolName;
        return directories
            .Select(d => d.EndsWith(separator) ? d + fileName : d + separator + fileName)
            .Where(platform.FileExists)
            .Select(f => (File: f, Target: platform.ResolveLink(f)))
            .Where(f => !IsPgWrapper(platform, f.Target))
            // The bin directories of the system often have links to the installation directory
            .DistinctBy(f => f.Target, PgInstallLocations.GetPathComparer(platform))
            .Select(f => f.File)
            .ToList();
    }

    internal static string FindPgTool(
        IPgToolPlatform platform,
        string toolName,
        Version version,
        string? installLocation = null,
        PgToolSelection selection = PgToolSelection.MatchVersion)
    {
        ArgumentNullException.ThrowIfNull(version);

        var tools = new List<(string File, Version Version)>();
        var errors = new List<string>();
        foreach (var file in FindPgTool(platform, toolName, installLocation))
        {
            try
            {
                tools.Add((file, GetToolVersion(platform, file)));
            }
            catch (Exception e)
            {
                // e.g. a library is missing. Another version could still work
                errors.Add($"{file} ({e.Message.Trim()})");
            }
        }

        var supported = tools
            .Where(t => t.Version.Major >= version.Major)
            .OrderBy(t => t.Version.Major)
            .ThenByDescending(t => t.Version)
            .ToList();
        var result = selection switch
        {
            PgToolSelection.MatchVersion => supported.FirstOrDefault(t => t.Version.Major == version.Major),
            PgToolSelection.PreferMatchingVersion => supported.FirstOrDefault(),
            PgToolSelection.Newest => supported.OrderByDescending(t => t.Version).FirstOrDefault(),
            _ => throw new ArgumentOutOfRangeException(nameof(selection), selection, null)
        };
        if (result.File != null)
            return result.File;

        var required = selection == PgToolSelection.MatchVersion ? $"{version.Major}" : $"{version.Major} or later";
        throw new PgToolNotFoundException(
            $"Could not find the PostgreSQL tool '{toolName}' for version {version}, which requires version {required}. " +
            $"Found versions: {string.Join(", ", tools.Select(f => $"{f.Version} ({f.File})").DefaultIfEmpty("none"))}" +
            (errors.Count > 0 ? $". Failed to run: {string.Join(", ", errors)}" : "") +
            (supported.Count > 0 ? $". To use a newer version, specify {nameof(PgToolSelection)}.{nameof(PgToolSelection.PreferMatchingVersion)}" : ""));
    }

    /// <summary>
    /// Gets directory paths to search for the tools.
    /// </summary>
    private static IEnumerable<string> GetSearchDirectories(IPgToolPlatform platform, string? installLocation)
    {
        if (installLocation == null)
            return PgInstallLocations.GetDefault(platform);

        if (!platform.DirectoryExists(installLocation))
            throw new PgToolNotFoundException($"The PostgreSQL install location '{installLocation}' does not exist");
        return GetDirectories(installLocation, 0);

        IEnumerable<string> GetDirectories(string directory, int depth)
        {
            var separator = PgInstallLocations.GetSeparator(platform);
            yield return directory;
            if (depth == MaxDepth)
                yield break;
            foreach (var name in platform.GetDirectoryNames(directory).Order(StringComparer.Ordinal))
            {
                foreach (var result in GetDirectories(directory.EndsWith(separator) ? directory + name : directory + separator + name, depth + 1))
                    yield return result;
            }
        }
    }

    /// <summary>
    /// Whether the file is <c>pg_wrapper</c> of Debian, which runs a version of its own choice.
    /// </summary>
    /// <remarks>
    /// The version it chooses depends on the server that it connects to, so may not be the one it reports with <c>--version</c>.
    /// The tools themselves are in <c>/usr/lib/postgresql</c>.
    /// </remarks>
    private static bool IsPgWrapper(IPgToolPlatform platform, string file) =>
        platform.OperatingSystem == PgOperatingSystem.Linux && file.EndsWith("/pg_wrapper", StringComparison.Ordinal);

    internal static Version GetToolVersion(IPgToolPlatform platform, string tool)
    {
        var version = platform.GetVersionOutput(tool).TrimEnd();
        return ParseVersion(PgToolVersionRegex.Match(version).Value)
               ?? throw new InvalidOperationException($"Invalid --version output '{version}' for tool '{tool}'");
    }

    /// <summary>
    /// Parses the version of a tool or server, such as <c>18.7</c>, <c>19beta1</c>, or <c>18.7 (Debian 18.7-1.pgdg120+1)</c>
    /// </summary>
    internal static Version? ParseVersion(string? version)
    {
        var match = NumericVersionRegex.Match(version ?? "");
        if (!match.Success)
            return null;
        // Pre-release versions only have a major version
        return Version.TryParse(match.Value.Contains('.') ? match.Value : $"{match.Value}.0", out var result) ? result : null;
    }

    private static readonly Regex NumericVersionRegex = new(@"^\d+(\.\d+){0,3}", RegexOptions.CultureInvariant | RegexOptions.Compiled);

    internal static readonly Regex PgToolVersionRegex = new(@"(?<=^\w+ \(PostgreSQL\) )\d[\w\.]*(?= |$)", RegexOptions.CultureInvariant | RegexOptions.Compiled);

    #endregion
}
