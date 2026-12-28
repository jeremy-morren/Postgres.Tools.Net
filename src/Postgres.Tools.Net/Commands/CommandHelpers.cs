using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;

namespace Postgres.Tools.Net.Commands;

/// <summary>
/// Marks a property of an options class that isn't an option of the tool
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
internal sealed class NotToolOptionAttribute : Attribute;

internal static class CommandHelpers
{
    /// <summary>
    /// Gets arguments from the options object, using the switch names dictionary to map property names to switch names.
    /// </summary>
    /// <param name="options">Options object</param>
    /// <param name="names">Map of property names to option names</param>
    /// <returns></returns>
    public static IEnumerable<string> GetArgs(object options, Dictionary<string, string> names)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(names);

        var properties = options.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance);
        foreach (var p in properties)
        {
            if (p.IsDefined(typeof(NotToolOptionAttribute)))
                continue;

            if (!names.TryGetValue(p.Name, out var option))
                throw new InvalidOperationException($"Option name for property {p.Name} not specified");
            
            switch (p.GetValue(options))
            {
                case null:
                    break; //Ignore null values
                case bool b:
                    //If the value is true, add the option name as a switch
                    if (b)
                        yield return option;
                    break;
                case IEnumerable values and not string:
                    // The option can be specified multiple times
                    foreach (var value in values)
                        yield return $"{option}={FormatValue(value)}";
                    break;
                case var value:
                    yield return $"{option}={FormatValue(value)}";
                    break;
            }
        }
    }

    private static string FormatValue(object? value) => value switch
    {
        string s => s,
        PgBackupSection.PreData => "pre-data",
        PgBackupSection.PostData => "post-data",
        //Pg tools take enums in lowercase
        Enum e => e.ToString().ToLowerInvariant(),
        int i => i.ToString(CultureInfo.InvariantCulture),
        TimeSpan t => ((long)t.TotalMilliseconds).ToString(CultureInfo.InvariantCulture),
        null => throw new ArgumentException("A list in the options contains null"),
        _ => throw new NotImplementedException($"Unknown property type {value.GetType()}")
    };

    /// <summary>
    /// Gets the value for a database name argument.
    /// </summary>
    /// <remarks>
    /// The tools also accept a connection string as the name, so names that look like one must be quoted.
    /// </remarks>
    public static string GetDatabaseArg(string database)
    {
        if (!database.Contains('=') && !database.StartsWith("postgres://", StringComparison.Ordinal) && !database.StartsWith("postgresql://", StringComparison.Ordinal))
            return database;
        return $"dbname='{database.Replace("\\", "\\\\").Replace("'", "\\'")}'";
    }

    /// <summary>
    /// Gets environment variables for pg tools from a connection string builder.
    /// </summary>
    /// <remarks>
    /// See https://www.postgresql.org/docs/current/libpq-envars.html#LIBPQ-ENVARS
    /// </remarks>
    /// <param name="connection">Connection</param>
    /// <param name="trustedRootCertificates">Root certificates to use if the connection string doesn't specify any</param>
    [SuppressMessage("ReSharper", "StringLiteralTypo")]
    public static Dictionary<string, string?> GetEnvVariables(ConnectionInfo connection, string? trustedRootCertificates = null)
    {
        var builder = new NpgsqlConnectionStringBuilder(connection.ConnectionString);
        var values = new (string Name, object? Value)[]
        {
            ("PGHOST", connection.Host),
            ("PGPORT", connection.Port),
            ("PGDATABASE", builder.Database),
            ("PGUSER", connection.UserName),
            ("PGPASSWORD", connection.Password),
            ("PGPASSFILE", builder.Passfile),
            ("PGCHANNELBINDING", builder.ChannelBinding.ToString().ToLowerInvariant()),
            ("PGOPTIONS", builder.Options),
            ("PGAPPNAME", builder.ApplicationName),
            ("PGSSLMODE", builder.SslMode switch
            {
                SslMode.VerifyFull => "verify-full",
                SslMode.VerifyCA => "verify-ca",
                _ => builder.SslMode.ToString().ToLowerInvariant()
            }),
            ("PGSSLCERT", builder.SslCertificate),
            ("PGSSLKEY", builder.SslKey),
            ("PGSSLROOTCERT", builder.RootCertificate ?? trustedRootCertificates),
            // Added in Npgsql 10
            ("PGGSSENCMODE", builder.TryGetValue("GSS Encryption Mode", out var gssEncryptionMode) ? gssEncryptionMode?.ToString()?.ToLowerInvariant() : null),
            ("PGKRBSRVNAME", builder.KerberosServiceName),
            ("PGCONNECT_TIMEOUT", builder.Timeout),
            ("PGCLIENTENCODING", builder.ClientEncoding),
            ("PGLOADBALANCEHOSTS", builder.LoadBalanceHosts ? "random" : "disable"),

            ("PGTZ", builder.Timezone),
        };

        return (
                from x in values
                let value = x.Value?.ToString()
                where !string.IsNullOrEmpty(value)
                select new KeyValuePair<string, string?>(x.Name, value))
            .ToDictionary(p => p.Key, string? (p) => p.Value);
    }
}