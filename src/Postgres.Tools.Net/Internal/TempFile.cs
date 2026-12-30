namespace Postgres.Tools.Net.Internal;

/// <summary>
/// A temporary file, which is deleted when this is disposed
/// </summary>
internal sealed class TempFile : IDisposable
{
    /// <summary>
    /// Path of the file. It exists, and is empty
    /// </summary>
    public string Path { get; } = System.IO.Path.GetTempFileName();

    /// <summary>
    /// Creates a file with text, as UTF-8 without a byte order mark
    /// </summary>
    public static TempFile Create(string text)
    {
        var file = new TempFile();
        try
        {
            File.WriteAllText(file.Path, text);
            return file;
        }
        catch
        {
            file.Dispose();
            throw;
        }
    }

    public void Dispose() => File.Delete(Path);
}
