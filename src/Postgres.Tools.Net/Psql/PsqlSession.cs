using System.Globalization;
using System.Text;
using JetBrains.Annotations;

namespace Postgres.Tools.Net.Psql;

/// <summary>
/// The state of a script that is being executed (<c>PsqlSettings</c> in PostgreSQL)
/// </summary>
[PublicAPI]
public sealed class PsqlSession
{
    internal PsqlSession(NpgsqlConnection connection, PsqlRestoreOptions options)
    {
        Connection = connection;
        Options = options;
        SetEncoding(options.Encoding);
        if (options.SingleTransaction)
            TransactionEncoding = EncodingName;
        Variables[PsqlVariables.OnErrorStopName] = options.OnErrorStop ? "on" : "off";
        // The version of psql that this is a port of
        Variables["VERSION"] = "PostgreSQL 19.0";
        Variables["VERSION_NAME"] = "19.0";
        Variables["VERSION_NUM"] = "190000";
        Variables["LAST_ERROR_MESSAGE"] = "";
        Variables["LAST_ERROR_SQLSTATE"] = "00000";
        Variables["LASTOID"] = "0"; // Always 0 since version 12, except after \lo_import
        UpdateConnectionVariables();
        foreach (var (name, value) in options.Variables)
            Variables[name] = value;
    }

    /// <summary>
    /// The connection to use. It is open
    /// </summary>
    public NpgsqlConnection Connection { get; }

    /// <summary>
    /// Options
    /// </summary>
    public PsqlRestoreOptions Options { get; }

    /// <summary>
    /// Variables of the script
    /// </summary>
    public PsqlVariables Variables { get; } = new();

    /// <summary>
    /// PostgreSQL name of the encoding of the script
    /// </summary>
    /// <remarks>
    /// This isn't the <c>client_encoding</c> of the connection, which is always UTF-8 because Npgsql requires that.
    /// Scripts are converted when they are read
    /// </remarks>
    public string EncodingName { get; private set; } = null!;

    /// <summary>
    /// Encoding of the script, or <c>null</c> if it is UTF-8
    /// </summary>
    internal Encoding? Encoding { get; private set; }

    /// <summary>
    /// The value of <see cref="EncodingName"/> when the current transaction started, or <c>null</c> if the script didn't start one
    /// </summary>
    internal string? TransactionEncoding { get; set; }

    /// <summary>
    /// Sets the encoding of the rest of the script, from the next line
    /// </summary>
    /// <param name="name">PostgreSQL name</param>
    public void SetEncoding(string name)
    {
        (EncodingName, Encoding) = PsqlEncodings.Get(name);
        Variables["ENCODING"] = EncodingName;
    }

    /// <summary>
    /// Executes another script, as <c>\i</c> does. It shares the variables of this script
    /// </summary>
    /// <param name="script">Script</param>
    /// <param name="name">Name of the script, for error messages</param>
    /// <param name="cancellationToken"></param>
    public async Task ExecuteScriptAsync(Stream script, string name, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(script);
        ArgumentException.ThrowIfNullOrEmpty(name);

        var previous = Interpreter;
        Interpreter = new PsqlInterpreter(this, script, name);
        try
        {
            await Interpreter.RunAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            Interpreter = previous;
        }
    }

    /// <summary>
    /// Executes <c>COPY FROM STDIN</c> with the data that follows the current command in the script, as <c>\copy FROM STDIN</c> does
    /// </summary>
    /// <param name="statement">The <c>COPY</c> statement</param>
    /// <param name="cancellationToken"></param>
    public Task CopyInlineDataAsync(string statement, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(statement);
        return Interpreter?.CopyInAsync(statement, cancellationToken)
               ?? throw new InvalidOperationException("Data can only be copied while executing a command");
    }

    /// <summary>
    /// The script that is currently being executed
    /// </summary>
    internal PsqlInterpreter? Interpreter { get; set; }

    internal int StatementCount { get; set; }

    internal List<PsqlScriptError> Errors { get; } = [];

    /// <summary>
    /// In "restricted" mode (which <c>\restrict</c> enters), the only allowable backslash command is <c>\unrestrict</c>
    /// </summary>
    /// <remarks>
    /// pg_dump uses this so that names in a malicious database can't inject backslash commands
    /// </remarks>
    internal string? RestrictKey { get; set; }

    /// <summary>
    /// Whether string literals are standard (<c>standard_strings</c>)
    /// </summary>
    internal bool StandardStrings => GetServerParameter("standard_conforming_strings") != "off";

    internal string? GetServerParameter(string name) => Connection.PostgresParameters.GetValueOrDefault(name);

    /// <summary>
    /// Sets the variables that psql sets when it connects to a database (<c>SyncVariables</c>)
    /// </summary>
    internal void UpdateConnectionVariables()
    {
        var version = Connection.PostgreSqlVersion;
        Variables["DBNAME"] = Connection.Database;
        Variables["USER"] = Connection.UserName;
        Variables["HOST"] = Connection.Host;
        Variables["PORT"] = Connection.Port.ToString(CultureInfo.InvariantCulture);
        Variables["SERVER_VERSION_NAME"] = Connection.ServerVersion;
        Variables["SERVER_VERSION_NUM"] = (version.Major >= 10
            ? version.Major * 10000 + version.Minor
            : version.Major * 10000 + version.Minor * 100 + Math.Max(0, version.Build)).ToString(CultureInfo.InvariantCulture);
    }
}
