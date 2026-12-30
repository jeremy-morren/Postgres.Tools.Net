using Postgres.Tools.Net.Commands;

namespace Postgres.Tools.Net;

/// <summary>
/// Options for <c>pg_restore</c> tool
/// </summary>
/// <remarks>
/// See <see href="https://www.postgresql.org/docs/current/app-pgrestore.html">app-pgrestore.html</see>
/// </remarks>
public class PgRestoreOptions
{
    /// <summary>
    /// Directory to search for <c>pg_restore</c>, including subdirectories. Defaults to the installation directories of the platform
    /// </summary>
    /// <remarks>
    /// If it has multiple versions, then <see cref="ToolSelection"/> specifies which is used
    /// </remarks>
    public string? InstallLocation { get; set; }

    /// <summary>
    /// Which version of <c>pg_restore</c> to use. By default, it must be the same major version as the server
    /// </summary>
    public PgToolSelection ToolSelection { get; set; }

    /// <summary>
    /// Connect to this database (<c>--dbname</c> option)
    /// </summary>
    public string? Database { get; set; }
    
    /// <summary>
    /// Backup file format (should be determined automatically) (<c>--format</c> option)
    /// </summary>
    public PgBackupFormat? Format { get; set; }
    
    /// <summary>
    /// Restore only the data, not the schema or statistics (<c>--data-only</c> switch)
    /// </summary>
    /// <remarks>
    /// Restore only the data, not the schema (data definitions) or statistics.
    /// Table data, large objects, and sequence values are restored, if present in the archive.
    /// </remarks>
    public bool DataOnly { get; set; }

    /// <summary>
    /// Disable triggers and foreign keys while restoring data (<c>--disable-triggers</c> switch). Only used with <see cref="DataOnly"/>
    /// </summary>
    /// <remarks>
    /// Without this, tables can be restored before those that their foreign keys reference, which fails.
    /// The restore must be done by a superuser
    /// </remarks>
    public bool DisableTriggers { get; set; }
    
    /// <summary>
    /// Clean (drop) database objects before recreating them (<c>--clean</c> switch)
    /// </summary>
    /// <remarks>
    /// Before restoring database objects, issue commands to <c>DROP</c> all the objects that will be restored. This option is useful for overwriting an existing database.
    /// If any of the objects do not exist in the destination database, ignorable error messages will be reported, unless <see cref="IfExists"/> is also specified.
    /// </remarks>
    public bool Clean { get; set; }
    
    /// <summary>
    /// Use <c>IF EXISTS</c> when dropping objects (<c>--if-exists</c> switch)
    /// </summary>
    /// <remarks>
    /// Use <c>DROP ... IF EXISTS</c> commands to drop objects if <see cref="Clean"/> is specified.
    /// This suppresses “does not exist” errors that might otherwise be reported.
    /// This option is not valid unless <see cref="Clean"/> is specified.
    /// </remarks>
    public bool IfExists { get; set; }
    
    /// <summary>
    /// Create the target database (<c>--create</c> switch)
    /// </summary>
    /// <remarks>
    /// <para>
    /// Create the database before restoring into it.
    /// If <see cref="Clean"/> is also specified, drop and recreate the target database before connecting to it.
    /// </para>
    /// <para>
    /// With <see cref="Create"/>, <c>pg_restore</c> also restores the database's comment if any, and any configuration variable settings that are specific to this database, that is,
    /// any <c>ALTER DATABASE ... SET ...</c> and <c>ALTER ROLE ... IN DATABASE ... SET ...</c> commands that mention this database.
    /// Access privileges for the database itself are also restored, unless <see cref="NoPrivileges"/> is specified.
    /// </para>
    /// <para>
    /// When this option is used, the database in <see cref="Database"/> is used only to issue the initial
    /// <c>DROP DATABASE</c> and <c>CREATE DATABASE</c> commands. All data is restored into the database name that appears in the archive.
    /// </para>
    /// </remarks>
    public bool Create { get; set; }
    
    /// <summary>
    /// Exit on error, default is to continue (<c>--exit-on-error</c> switch)
    /// </summary>
    /// <remarks>
    /// Exit if an error is encountered while sending SQL commands to the database.
    /// The default is to continue and to display a count of errors at the end of the restoration.
    /// </remarks>
    public bool ExitOnError { get; set; }
    
    /// <summary>
    /// Only restore these indexes (<c>--index</c> option)
    /// </summary>
    public IReadOnlyList<string> Indexes { get; set; } = [];
    
    /// <summary>
    /// Only restore objects in these schemas (<c>--schema</c> option)
    /// </summary>
    public IReadOnlyList<string> Schemas { get; set; } = [];
    
    /// <summary>
    /// Do not restore objects in these schemas (<c>--exclude-schema</c> option)
    /// </summary>
    public IReadOnlyList<string> ExcludeSchemas { get; set; } = [];
    
    /// <summary>
    /// Only restore these tables, views, materialized views, sequences, and foreign tables (<c>--table</c> option)
    /// </summary>
    /// <remarks>
    /// Doesn't include objects that belong to them, such as indexes
    /// </remarks>
    public IReadOnlyList<string> Tables { get; set; } = [];
    
    /// <summary>
    /// Only restore these triggers (<c>--trigger</c> option)
    /// </summary>
    public IReadOnlyList<string> Triggers { get; set; } = [];
    
    /// <summary>
    /// Only restore these functions (<c>--function</c> option)
    /// </summary>
    /// <remarks>
    /// Include the types of the arguments exactly as in <see cref="List"/>, e.g. <c>add(integer, integer)</c>
    /// </remarks>
    public IReadOnlyList<string> Functions { get; set; } = [];
    
    /// <summary>
    /// Skip restoration of object ownership (<c>--no-owner</c> switch)
    /// </summary>
    public bool NoOwner { get; set; }
    
    /// <summary>
    /// Skip restoration of access privileges (<c>GRANT</c>/<c>REVOKE</c>) (<c>--no-privileges</c> switch)
    /// </summary>
    public bool NoPrivileges { get; set; }
    
    /// <summary>
    /// Restore as a single transaction (<c>--single-transaction</c> switch)
    /// </summary>
    /// <remarks>
    /// Implies <see cref="ExitOnError"/>
    /// </remarks>
    public bool SingleTransaction { get; set; }
    
    /// <summary>
    /// Use this many parallel jobs to restore (<c>--jobs</c> option)
    /// </summary>
    /// <remarks>
    /// Requires <see cref="PgBackupFormat.Custom"/> or <see cref="PgBackupFormat.Directory"/>, and a file or directory rather than a stream.
    /// Cannot be used with <see cref="SingleTransaction"/>
    /// </remarks>
    public int? Jobs { get; set; }
    
    /// <summary>
    /// Verbose mode (<c>--verbose</c> switch)
    /// </summary>
    public bool Verbose { get; set; }

    /// <summary>
    /// Write a script to this file, instead of restoring to a database (<c>--file</c> option)
    /// </summary>
    /// <remarks>
    /// Converts an archive to a plain-text dump, which <see cref="Psql.PsqlRestore"/> can restore.
    /// The connection is only used to select the version of <c>pg_restore</c>
    /// </remarks>
    public string? FileName { get; set; }

    /// <summary>
    /// Get the table of contents of the archive, instead of restoring it (<c>--list</c> switch)
    /// </summary>
    /// <remarks>
    /// The restore methods return it. Edit it, and use it with <see cref="UseList"/>.
    /// The connection is only used to select the version of <c>pg_restore</c>
    /// </remarks>
    public bool List { get; set; }

    /// <summary>
    /// Do not restore the data of tables that could not be created, e.g. because they already exist (<c>--no-data-for-failed-tables</c> switch)
    /// </summary>
    public bool NoDataForFailedTables { get; set; }

    /// <summary>
    /// Restore only the schema, not the data or statistics (<c>--schema-only</c> switch)
    /// </summary>
    public bool SchemaOnly { get; set; }

    /// <summary>
    /// Superuser to use for disabling triggers. Only used with <see cref="DisableTriggers"/> (<c>--superuser</c> option)
    /// </summary>
    public string? Superuser { get; set; }

    /// <summary>
    /// Restore as multiple transactions, which each have up to this many objects (<c>--transaction-size</c> option)
    /// </summary>
    /// <remarks>
    /// Implies <see cref="ExitOnError"/>.
    /// Requires <c>pg_restore</c> 17 or later
    /// </remarks>
    public int? TransactionSize { get; set; }

    /// <summary>
    /// File with the table of contents, to select which objects to restore and in which order (<c>--use-list</c> option)
    /// </summary>
    /// <remarks>
    /// See <see cref="List"/>
    /// </remarks>
    public string? UseList { get; set; }

    /// <summary>
    /// Enable row security while restoring data (<c>--enable-row-security</c> switch)
    /// </summary>
    /// <remarks>
    /// By default, row security is turned off, and it fails if the user cannot bypass it.
    /// The backup must use <see cref="PgBackupOptions.Inserts"/>, because <c>COPY FROM</c> does not support row security.
    /// The restore fails if the policies do not allow the user to insert a row
    /// </remarks>
    public bool EnableRowSecurity { get; set; }

    /// <summary>
    /// File with patterns of the objects to include or exclude (<c>--filter</c> option)
    /// </summary>
    /// <remarks>
    /// Requires <c>pg_restore</c> 17 or later
    /// </remarks>
    public string? Filter { get; set; }

    /// <summary>
    /// Do not restore comments (<c>--no-comments</c> switch)
    /// </summary>
    public bool NoComments { get; set; }

    /// <summary>
    /// Do not restore data (<c>--no-data</c> switch)
    /// </summary>
    /// <remarks>
    /// Requires <c>pg_restore</c> 18 or later
    /// </remarks>
    public bool NoData { get; set; }

    /// <summary>
    /// Do not restore row security policies (<c>--no-policies</c> switch)
    /// </summary>
    /// <remarks>
    /// Requires <c>pg_restore</c> 18 or later
    /// </remarks>
    public bool NoPolicies { get; set; }

    /// <summary>
    /// Do not restore publications (<c>--no-publications</c> switch)
    /// </summary>
    public bool NoPublications { get; set; }

    /// <summary>
    /// Do not restore the schema (data definitions) (<c>--no-schema</c> switch)
    /// </summary>
    /// <remarks>
    /// Requires <c>pg_restore</c> 18 or later
    /// </remarks>
    public bool NoSchema { get; set; }

    /// <summary>
    /// Do not restore security labels (<c>--no-security-labels</c> switch)
    /// </summary>
    public bool NoSecurityLabels { get; set; }

    /// <summary>
    /// Do not restore statistics (<c>--no-statistics</c> switch)
    /// </summary>
    /// <remarks>
    /// Requires <c>pg_restore</c> 18 or later
    /// </remarks>
    public bool NoStatistics { get; set; }

    /// <summary>
    /// Do not restore subscriptions (<c>--no-subscriptions</c> switch)
    /// </summary>
    public bool NoSubscriptions { get; set; }

    /// <summary>
    /// Do not restore table access methods, so that the default is used (<c>--no-table-access-method</c> switch)
    /// </summary>
    /// <remarks>
    /// Requires <c>pg_restore</c> 15 or later
    /// </remarks>
    public bool NoTableAccessMethod { get; set; }

    /// <summary>
    /// Do not restore tablespaces, so that the default is used (<c>--no-tablespaces</c> switch)
    /// </summary>
    public bool NoTablespaces { get; set; }

    /// <summary>
    /// Key for the <c>\restrict</c> command in plain-text output. By default, it is random (<c>--restrict-key</c> option)
    /// </summary>
    /// <remarks>
    /// Only useful if the output must be the same each time. It must only have letters and digits.
    /// Not recommended for other purposes, because a malicious server that knows the key could add commands that <c>psql</c> then executes.
    /// Requires <see cref="FileName"/>
    /// </remarks>
    public string? RestrictKey { get; set; }

    /// <summary>
    /// Role to use for the restore (<c>SET ROLE</c>) (<c>--role</c> option)
    /// </summary>
    /// <remarks>
    /// For when the user of the connection does not have the required privileges, but can switch to a role that does
    /// </remarks>
    public string? Role { get; set; }

    /// <summary>
    /// Only restore these sections. By default, all are restored (<c>--section</c> option)
    /// </summary>
    public IReadOnlyList<PgBackupSection> Sections { get; set; } = [];

    /// <summary>
    /// Restore the statistics of the planner (<c>--statistics</c> switch)
    /// </summary>
    /// <remarks>
    /// The backup must include them, see <see cref="PgBackupOptions.Statistics"/>.
    /// Requires <c>pg_restore</c> 18 or later.
    /// This is the default
    /// </remarks>
    public bool Statistics { get; set; }

    /// <summary>
    /// Restore only the statistics, not the schema or data (<c>--statistics-only</c> switch)
    /// </summary>
    /// <remarks>
    /// Requires <c>pg_restore</c> 18 or later
    /// </remarks>
    public bool StatisticsOnly { get; set; }

    /// <summary>
    /// Fail if one of <see cref="Schemas"/> or <see cref="Tables"/> does not match anything (<c>--strict-names</c> switch)
    /// </summary>
    public bool StrictNames { get; set; }

    /// <summary>
    /// Use <c>SET SESSION AUTHORIZATION</c> commands instead of <c>ALTER OWNER</c> to set ownership (<c>--use-set-session-authorization</c> switch)
    /// </summary>
    public bool UseSetSessionAuthorization { get; set; }

    #region Get args

    /// <summary>
    /// Gets the arguments of <c>pg_restore</c> for the options that are set
    /// </summary>
    internal IEnumerable<string> GetArgs() =>
        ArgMap.SelectMany(a => CommandHelpers.GetArgs(a.Key, a.Value(this)));

    /// <summary>
    /// The options of <c>pg_restore</c>, and where to get their values
    /// </summary>
    internal static readonly Dictionary<string, Func<PgRestoreOptions, object?>> ArgMap = new()
    {
        { "--dbname", o => o.Database },
        { "--format", o => o.Format },
        { "--data-only", o => o.DataOnly },
        { "--disable-triggers", o => o.DisableTriggers },
        { "--clean", o => o.Clean },
        { "--create", o => o.Create },
        { "--if-exists", o => o.IfExists },
        { "--exit-on-error", o => o.ExitOnError },
        { "--index", o => o.Indexes },
        { "--schema", o => o.Schemas },
        { "--exclude-schema", o => o.ExcludeSchemas },
        { "--table", o => o.Tables },
        { "--trigger", o => o.Triggers },
        { "--function", o => o.Functions },
        { "--no-owner", o => o.NoOwner },
        { "--no-privileges", o => o.NoPrivileges },
        { "--single-transaction", o => o.SingleTransaction },
        { "--jobs", o => o.Jobs },
        { "--verbose", o => o.Verbose },
        { "--file", o => o.FileName },
        { "--list", o => o.List },
        { "--no-data-for-failed-tables", o => o.NoDataForFailedTables },
        { "--schema-only", o => o.SchemaOnly },
        { "--superuser", o => o.Superuser },
        { "--transaction-size", o => o.TransactionSize },
        { "--use-list", o => o.UseList },
        { "--enable-row-security", o => o.EnableRowSecurity },
        { "--filter", o => o.Filter },
        { "--no-comments", o => o.NoComments },
        { "--no-data", o => o.NoData },
        { "--no-policies", o => o.NoPolicies },
        { "--no-publications", o => o.NoPublications },
        { "--no-schema", o => o.NoSchema },
        { "--no-security-labels", o => o.NoSecurityLabels },
        { "--no-statistics", o => o.NoStatistics },
        { "--no-subscriptions", o => o.NoSubscriptions },
        { "--no-table-access-method", o => o.NoTableAccessMethod },
        { "--no-tablespaces", o => o.NoTablespaces },
        { "--restrict-key", o => o.RestrictKey },
        { "--role", o => o.Role },
        { "--section", o => o.Sections },
        { "--statistics", o => o.Statistics },
        { "--statistics-only", o => o.StatisticsOnly },
        { "--strict-names", o => o.StrictNames },
        { "--use-set-session-authorization", o => o.UseSetSessionAuthorization },
    };

    #endregion
}
