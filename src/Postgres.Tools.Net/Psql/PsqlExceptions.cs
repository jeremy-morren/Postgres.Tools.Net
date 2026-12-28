using JetBrains.Annotations;

namespace Postgres.Tools.Net.Psql;

/// <summary>
/// A backslash command failed. Like an SQL error, the script continues if <see cref="PsqlRestoreOptions.OnErrorStop"/> is <c>false</c>
/// </summary>
[PublicAPI]
public class PsqlCommandException : Exception
{
    /// <summary/>
    public PsqlCommandException(string message, Exception? innerException = null) : base(message, innerException) {}
}

/// <summary>
/// A script uses a feature of <c>psql</c> that isn't implemented. The script is always stopped
/// </summary>
/// <remarks>
/// To support the feature, implement it with a <see cref="IPsqlCommandHandler"/>
/// </remarks>
[PublicAPI]
public class PsqlNotSupportedException : NotSupportedException
{
    /// <summary/>
    public PsqlNotSupportedException(string message) : base(message) {}
}

/// <summary>
/// A script was stopped because of an error
/// </summary>
[PublicAPI]
public class PsqlScriptException : Exception
{
    internal PsqlScriptException(PsqlScriptError error)
        : base($"{error.Source}:{error.LineNumber}: {error.Exception.Message}", error.Exception)
    {
        Error = error;
    }

    /// <summary>
    /// The error, and where in the script it occurred
    /// </summary>
    public PsqlScriptError Error { get; }
}
