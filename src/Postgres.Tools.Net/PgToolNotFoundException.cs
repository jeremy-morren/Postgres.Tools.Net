namespace Postgres.Tools.Net;

/// <summary>
/// A PostgreSQL tool isn't installed, or none of the installed versions can be used with the server
/// </summary>
public class PgToolNotFoundException : InvalidOperationException
{
    /// <summary/>
    public PgToolNotFoundException(string message) : base(message) {}
}
