using Postgres.Tools.Net.Commands;

namespace Postgres.Tools.Net.Tools;

/// <summary>
/// The platform that this process is running on
/// </summary>
internal sealed class PgToolPlatform : IPgToolPlatform
{
    public static readonly PgToolPlatform Instance = new();

    private PgToolPlatform() {}

    public PgOperatingSystem OperatingSystem { get; } =
        System.OperatingSystem.IsWindows() ? PgOperatingSystem.Windows : 
        System.OperatingSystem.IsLinux() ? PgOperatingSystem.Linux : 
        System.OperatingSystem.IsMacOS() ? PgOperatingSystem.MacOS : 
        PgOperatingSystem.Other;

    public string? GetEnvironmentVariable(string name) => Environment.GetEnvironmentVariable(name);

    public bool FileExists(string path) => File.Exists(path);

    public bool DirectoryExists(string path) => Directory.Exists(path);

    public IReadOnlyList<string> GetDirectoryNames(string path)
    {
        try
        {
            return Directory.EnumerateDirectories(path).Select(d => Path.GetFileName(d)).ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    public string ResolveLink(string path)
    {
#if NET
        try
        {
            return File.ResolveLinkTarget(path, returnFinalTarget: true)?.FullName ?? path;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return path;
        }
#else
        return path; // Not supported by this framework
#endif
    }

    public string GetVersionOutput(string path) => ShortCmdRunner.Run(path, "--version");
}
