namespace Postgres.Tools.Net.Tools;

internal enum PgOperatingSystem
{
    Windows,
    Linux,
    MacOS,
    Other
}

/// <summary>
/// The parts of the platform that finding the PostgreSQL tools depends on, so that all platforms can be tested on any platform
/// </summary>
internal interface IPgToolPlatform
{
    PgOperatingSystem OperatingSystem { get; }

    string? GetEnvironmentVariable(string name);

    bool FileExists(string path);

    bool DirectoryExists(string path);

    /// <summary>
    /// Gets the names of the subdirectories. Is empty if the directory doesn't exist, or isn't accessible
    /// </summary>
    IReadOnlyList<string> GetDirectoryNames(string path);

    /// <summary>
    /// Gets the file that a symbolic link points to, or the same path if it isn't a link
    /// </summary>
    string ResolveLink(string path);

    /// <summary>
    /// Runs the tool with <c>--version</c>
    /// </summary>
    string GetVersionOutput(string path);
}
