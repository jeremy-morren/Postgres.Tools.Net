using System.Text;

namespace Postgres.Tools.Net.Commands;

/// <summary>
/// Settings for a PostgreSQL tool to connect with. Has temporary files that the tool requires until it exits
/// </summary>
internal sealed class ToolConnection : IDisposable
{
    private const string ServiceName = "postgres_tools_net";

    private readonly TrustedRootCertificatesFile? _rootCertificates;
    private readonly string? _serviceFile;

    /// <summary>
    /// Environment variables
    /// </summary>
    public Dictionary<string, string?> Environment { get; }

    /// <summary>
    /// Value of the <c>--dbname</c> argument
    /// </summary>
    public string DatabaseArg { get; }

    public ToolConnection(ConnectionInfo connection, string database)
    {
        _rootCertificates = TrustedRootCertificatesFile.Create(connection.ConnectionString);
        try
        {
            Environment = CommandHelpers.GetEnvVariables(connection, _rootCertificates?.Path);
            if (!RequiresServiceFile([connection.UserName, connection.Password, database]))
            {
                DatabaseArg = CommandHelpers.GetDatabaseArg(database);
                return;
            }

            ValidateServiceValue("database name", database);
            ValidateServiceValue("user name", connection.UserName);
            ValidateServiceValue("password", connection.Password);

            _serviceFile = Path.GetTempFileName();
            File.WriteAllText(
                _serviceFile,
                $"[{ServiceName}]\ndbname={database}\nuser={connection.UserName}\n" +
                (connection.Password != null ? $"password={connection.Password}\n" : ""),
                new UTF8Encoding(false));
            Environment["PGSERVICEFILE"] = _serviceFile;
            DatabaseArg = $"service={ServiceName}";
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    /// <summary>
    /// On Windows, the tools read arguments and environment variables in the code page of the system, which can't represent all characters.
    /// They read files as bytes, so UTF-8 can be used there
    /// </summary>
    private static bool RequiresServiceFile(IEnumerable<string?> values) =>
        Path.DirectorySeparatorChar == '\\' && values.Any(v => v?.Any(c => c > 127) == true);

    /// <summary>
    /// The file has no syntax to escape values. A newline would start another setting (such as the host to connect to),
    /// and whitespace at the end is ignored, so another database could be used
    /// </summary>
    private static void ValidateServiceValue(string description, string? value)
    {
        if (value != null && (value.IndexOfAny(['\n', '\r', '\0']) >= 0 || (value.Length > 0 && char.IsWhiteSpace(value[^1]))))
            throw new NotSupportedException(
                $"On Windows, a {description} can't contain a newline or end with whitespace, if there are characters that aren't ASCII");
    }

    public void Dispose()
    {
        _rootCertificates?.Dispose();
        if (_serviceFile != null)
            File.Delete(_serviceFile);
    }
}
