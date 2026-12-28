using JetBrains.Annotations;
using Postgres.Tools.Net.Commands;

namespace Postgres.Tools.Net;

/// <summary>
/// Options for <c>pg_dump</c> tool
/// </summary>
/// <remarks>
/// See https://www.postgresql.org/docs/current/app-pgdump.html
/// </remarks>
[PublicAPI]
public class PgBackupOptions
{
    /// <summary>
    /// Directory to search for <c>pg_dump</c>, including subdirectories. Defaults to the installation directories of the platform
    /// </summary>
    /// <remarks>
    /// If it has multiple versions, then <see cref="ToolSelection"/> specifies which is used
    /// </remarks>
    [NotToolOption]
    public string? InstallLocation { get; set; }

    /// <summary>
    /// Which version of <c>pg_dump</c> to use. By default, it must be the same major version as the server
    /// </summary>
    [NotToolOption]
    public PgToolSelection ToolSelection { get; set; }

    /// <summary>
    /// Output file or directory name (<c>--file</c> option)
    /// </summary>
    public string? FileName { get; set; }
    
    /// <summary>
    /// Output file format (<c>--format</c> option)
    /// </summary>
    public PgBackupFormat? Format { get; set; }
    
    /// <summary>
    /// Compression method and/or compression level for compressed formats (<c>--compress</c> option). Format: <c>level</c> or <c>method:[detail]</c>
    /// </summary>
    /// <remarks>
    /// <para>
    /// Specify the compression method and/or the compression level to use. The compression method can be set to <c>gzip</c>, <c>lz4</c>, <c>zstd</c>, or none for no compression.
    /// A compression detail string can optionally be specified. If the detail string is an integer, it specifies the compression level.
    /// Otherwise, it should be a comma-separated list of items, each of the form <c>keyword</c> or <c>keyword=value</c>.
    /// Currently, the supported keywords are <c>level</c> and <c>long</c>.
    /// </para>
    /// <para>
    /// If no compression level is specified (<see cref="string.Empty"/>), the default compression level will be used.
    /// If only a level is specified without mentioning an algorithm,
    ///<c>gzip</c> compression will be used if the level is greater than <c>0</c>, and no compression will be used if the level is <c>0</c>.
    /// </para>
    /// <para>
    /// For the custom and directory archive formats, this specifies compression of individual table-data segments,
    /// and the default is to compress using gzip at a moderate level.
    /// For <see cref="PgBackupFormat.Plain"/> output, setting a nonzero compression level causes the entire output file to be compressed,
    /// as though it had been fed through <c>gzip</c>, <c>lz4</c>, <c>zstd</c>; but the default is not to compress.
    /// With <c>zstd</c> compression, long mode may improve the compression ratio, at the cost of increased memory use.
    /// </para>
    /// <para>
    /// The <see cref="PgBackupFormat.Tar"/> archive format currently does not support compression at all.
    /// </para>
    /// </remarks>
    public string? Compression { get; set; }
    
    /// <summary>
    /// Dump only the data, not the schema (<c>--data-only</c> switch)
    /// </summary>
    /// <remarks>
    /// Dump only the data, not the schema (data definitions). Table data, large objects, and sequence values are dumped.
    /// </remarks>
    public bool DataOnly { get; set; }

    /// <summary>
    /// Disable triggers and foreign keys while restoring data (<c>--disable-triggers</c> switch). Only used with <see cref="DataOnly"/>
    /// </summary>
    /// <remarks>
    /// Only for plain-text dumps. For other formats, use the same option of <see cref="PgRestoreOptions"/>.
    /// The restore must be done by a superuser
    /// </remarks>
    public bool DisableTriggers { get; set; }
    
    /// <summary>
    /// Include large objects in dump (<c>--blobs</c> switch)
    /// </summary>
    public bool IncludeBlobs { get; set; }
    
    /// <summary>
    /// Exclude large objects in dump (<c>--no-blobs</c> switch)
    /// </summary>
    public bool ExcludeBlobs { get; set; }
    
    /// <summary>
    /// Clean (drop) database objects before recreating them (<c>--clean</c> switch)
    /// </summary>
    /// <remarks>
    /// <para>
    /// Output commands to DROP all the dumped database objects prior to outputting the commands for creating them.
    /// This option is useful when the restore is to overwrite an existing database.
    /// If any of the objects do not exist in the destination database, ignorable error messages will be reported during restore,
    /// unless <see cref="UseIfExists"/> is <c>true</c>.
    /// </para>
    /// <para>
    /// This option is ignored when <see cref="Format"/> is not <see cref="PgBackupFormat.Plain"/>.
    /// For the archive formats, specify the option in <see cref="PgRestoreOptions.Clean"/>
    /// </para>
    /// </remarks>
    public bool Clean { get; set; }
    
    /// <summary>
    /// Include commands to create database in dump (<c>--create</c> switch)
    /// </summary>
    /// <remarks>
    /// <para>
    /// Begin the output with a command to create the database itself and reconnect to the created database.
    /// (With a script of this form, it doesn't matter which database in the destination installation you connect to before running the script.)
    /// If <see cref="Clean"/> is also specified, the script drops and recreates the target database before reconnecting to it.
    /// </para>
    /// <para>
    /// With <see cref="Create"/>, the output also includes the database's comment if any,
    /// and any configuration variable settings that are specific to this database, that is, any
    /// ALTER DATABASE ... SET ... and ALTER ROLE ... IN DATABASE ... SET ... commands that mention this database.
    /// Access privileges for the database itself are also dumped, unless <see cref="NoPrivileges"/> is specified.
    /// </para>
    /// <para>
    /// This option is ignored when <see cref="Format"/> is not <see cref="PgBackupFormat.Plain"/>.
    /// For the archive formats, specify the option in <see cref="PgRestoreOptions.Create"/>
    /// </para>
    /// </remarks>
    public bool Create { get; set; }
    
    /// <summary>
    /// Dump the data in this encoding (<c>--encoding</c> option)
    /// </summary>
    public string? Encoding { get; set; }
    
    /// <summary>
    /// Only dump these schemas (<c>--schema</c> option)
    /// </summary>
    /// <remarks>
    /// Each can be a pattern, see https://www.postgresql.org/docs/current/app-psql.html#APP-PSQL-PATTERNS
    /// </remarks>
    public IReadOnlyList<string> Schemas { get; set; } = [];
    
    /// <summary>
    /// Do NOT dump these schemas (<c>--exclude-schema</c> option)
    /// </summary>
    /// <remarks>
    /// Each can be a pattern, see https://www.postgresql.org/docs/current/app-psql.html#APP-PSQL-PATTERNS
    /// </remarks>
    public IReadOnlyList<string> ExcludeSchemas { get; set; } = [];
    
    /// <summary>
    /// Skip restoration of object ownership in plain-text format (<c>--no-owner</c> switch)
    /// </summary>
    public bool NoOwner { get; set; }
    
    /// <summary>
    /// Dump only the schema, no data (<c>--schema-only</c> switch)
    /// </summary>
    public bool SchemaOnly { get; set; }
    
    /// <summary>
    /// Only dump these tables, views, sequences, and foreign tables (<c>--table</c> option)
    /// </summary>
    /// <remarks>
    /// Each can be a pattern, see https://www.postgresql.org/docs/current/app-psql.html#APP-PSQL-PATTERNS
    /// </remarks>
    public IReadOnlyList<string> Tables { get; set; } = [];
    
    /// <summary>
    /// Do NOT dump these tables (<c>--exclude-table</c> option)
    /// </summary>
    /// <remarks>
    /// Each can be a pattern, see https://www.postgresql.org/docs/current/app-psql.html#APP-PSQL-PATTERNS
    /// </remarks>
    public IReadOnlyList<string> ExcludeTables { get; set; } = [];
    
    /// <summary>
    /// Do not dump privileges (grant/revoke) (<c>--no-privileges</c> switch)
    /// </summary>
    public bool NoPrivileges { get; set; }
    
    /// <summary>
    /// Use this many parallel jobs to dump (<c>--jobs</c> option)
    /// </summary>
    public int? Jobs { get; set; }
    
    /// <summary>
    /// Dump data as <c>INSERT</c> commands, rather than <c>COPY</c> (<c>--inserts</c> switch)
    /// </summary>
    /// <remarks>
    /// Dump data as <c>INSERT</c> commands (rather than <c>COPY</c>). This will make restoration very slow;
    /// it is mainly useful for making dumps that can be loaded into non-PostgreSQL databases.
    /// Any error during restoring will cause only rows that are part of the problematic <c>INSERT</c> to be lost,
    /// rather than the entire table contents. Note that the restore might fail altogether if you have rearranged column order.
    /// The <see cref="ColumnInserts"/> option is safe against column order changes, though even slower.
    /// </remarks>
    public bool Inserts { get; set; }
    
    /// <summary>
    /// Dump data as <c>INSERT</c> commands with column names, rather than <c>COPY</c> (<c>--column-inserts</c> switch)
    /// </summary>
    /// <remarks>
    /// Dump data as <c>INSERT</c> commands with explicit column names (<c>INSERT INTO table (column, ...) VALUES ...</c>).
    /// This will make restoration very slow; it is mainly useful for making dumps that can be loaded into non-PostgreSQL databases.
    /// Any error during restoring will cause only rows that are part of the problematic <c>INSERT</c> to be lost, rather than the entire table contents.
    /// </remarks>
    public bool ColumnInserts { get; set; }
    
    /// <summary>
    /// use <c>IF EXISTS</c> when dropping objects (<c>--if-exists</c> switch)
    /// </summary>
    public bool UseIfExists { get; set; }
    
    /// <summary>
    /// Verbose mode (<c>--verbose</c> switch)
    /// </summary>
    public bool Verbose { get; set; }

    /// <summary>
    /// For use by upgrade utilities (<c>--binary-upgrade</c> switch)
    /// </summary>
    /// <remarks>
    /// PostgreSQL does not support this for other purposes
    /// </remarks>
    public bool BinaryUpgrade { get; set; }

    /// <summary>
    /// Use standard SQL strings for the bodies of functions, instead of dollar quoting (<c>--disable-dollar-quoting</c> switch)
    /// </summary>
    public bool DisableDollarQuoting { get; set; }

    /// <summary>
    /// Do NOT dump these extensions (<c>--exclude-extension</c> option)
    /// </summary>
    /// <remarks>
    /// Each can be a pattern, see https://www.postgresql.org/docs/current/app-psql.html#APP-PSQL-PATTERNS.
    /// Requires <c>pg_dump</c> 17 or later
    /// </remarks>
    public IReadOnlyList<string> ExcludeExtensions { get; set; } = [];

    /// <summary>
    /// Do NOT dump these tables (<c>--exclude-table-and-children</c> option)
    /// </summary>
    /// <remarks>
    /// Also includes the partitions and child tables of the tables. Each can be a pattern, see https://www.postgresql.org/docs/current/app-psql.html#APP-PSQL-PATTERNS.
    /// Requires <c>pg_dump</c> 16 or later
    /// </remarks>
    public IReadOnlyList<string> ExcludeTablesAndChildren { get; set; } = [];

    /// <summary>
    /// Do NOT dump the data of these tables, only their schema (<c>--exclude-table-data</c> option)
    /// </summary>
    /// <remarks>
    /// Each can be a pattern, see https://www.postgresql.org/docs/current/app-psql.html#APP-PSQL-PATTERNS
    /// </remarks>
    public IReadOnlyList<string> ExcludeTableData { get; set; } = [];

    /// <summary>
    /// Do NOT dump the data of these tables, only their schema (<c>--exclude-table-data-and-children</c> option)
    /// </summary>
    /// <remarks>
    /// Also includes the partitions and child tables of the tables. Each can be a pattern, see https://www.postgresql.org/docs/current/app-psql.html#APP-PSQL-PATTERNS.
    /// Requires <c>pg_dump</c> 16 or later
    /// </remarks>
    public IReadOnlyList<string> ExcludeTableDataAndChildren { get; set; } = [];

    /// <summary>
    /// Only dump these extensions (<c>--extension</c> option)
    /// </summary>
    /// <remarks>
    /// Each can be a pattern, see https://www.postgresql.org/docs/current/app-psql.html#APP-PSQL-PATTERNS
    /// </remarks>
    public IReadOnlyList<string> Extensions { get; set; } = [];

    /// <summary>
    /// Value of <c>extra_float_digits</c> for the dump, instead of the maximum precision (<c>--extra-float-digits</c> option)
    /// </summary>
    public int? ExtraFloatDigits { get; set; }

    /// <summary>
    /// Dump the data of foreign tables on these foreign servers (<c>--include-foreign-data</c> option)
    /// </summary>
    /// <remarks>
    /// Each can be a pattern, see https://www.postgresql.org/docs/current/app-psql.html#APP-PSQL-PATTERNS
    /// </remarks>
    public IReadOnlyList<string> IncludeForeignData { get; set; } = [];

    /// <summary>
    /// Load the data of partitions via the root table, so that the partition of each row is determined again (<c>--load-via-partition-root</c> switch)
    /// </summary>
    public bool LoadViaPartitionRoot { get; set; }

    /// <summary>
    /// Fail if a table cannot be locked within this time (<c>--lock-wait-timeout</c> option)
    /// </summary>
    /// <remarks>
    /// By default, it waits forever
    /// </remarks>
    public TimeSpan? LockWaitTimeout { get; set; }

    /// <summary>
    /// Do not wait for files to be written safely to disk (<c>--no-sync</c> switch)
    /// </summary>
    /// <remarks>
    /// Faster, but the backup can be corrupt if the operating system crashes. Useful for tests
    /// </remarks>
    public bool NoSync { get; set; }

    /// <summary>
    /// Do not dump TOAST compression methods, so that the default is used (<c>--no-toast-compression</c> switch)
    /// </summary>
    public bool NoToastCompression { get; set; }

    /// <summary>
    /// Do not dump the data of unlogged tables and sequences (<c>--no-unlogged-table-data</c> switch)
    /// </summary>
    public bool NoUnloggedTableData { get; set; }

    /// <summary>
    /// Add <c>ON CONFLICT DO NOTHING</c> to <c>INSERT</c> commands (<c>--on-conflict-do-nothing</c> switch)
    /// </summary>
    /// <remarks>
    /// Requires <see cref="Inserts"/>, <see cref="ColumnInserts"/> or <see cref="RowsPerInsert"/>
    /// </remarks>
    public bool OnConflictDoNothing { get; set; }

    /// <summary>
    /// Quote all identifiers, even if they are not keywords (<c>--quote-all-identifiers</c> switch)
    /// </summary>
    /// <remarks>
    /// Recommended if the dump is for a server with another major version
    /// </remarks>
    public bool QuoteAllIdentifiers { get; set; }

    /// <summary>
    /// Dump data as <c>INSERT</c> commands with this many rows, rather than <c>COPY</c> (<c>--rows-per-insert</c> option)
    /// </summary>
    public int? RowsPerInsert { get; set; }

    /// <summary>
    /// Dump the values of sequences, even if data is not dumped (<c>--sequence-data</c> switch)
    /// </summary>
    /// <remarks>
    /// Requires <c>pg_dump</c> 18 or later
    /// </remarks>
    public bool SequenceData { get; set; }

    /// <summary>
    /// Wait for a snapshot that has no serialization anomalies (<c>--serializable-deferrable</c> switch)
    /// </summary>
    /// <remarks>
    /// Only makes a difference if there are active <c>SERIALIZABLE</c> transactions
    /// </remarks>
    public bool SerializableDeferrable { get; set; }

    /// <summary>
    /// Use this snapshot of the database (<c>--snapshot</c> option)
    /// </summary>
    /// <remarks>
    /// From <c>pg_export_snapshot()</c>, in a transaction that must stay open during the dump
    /// </remarks>
    public string? Snapshot { get; set; }

    /// <summary>
    /// Superuser to use for disabling triggers. Only used with <see cref="DisableTriggers"/> (<c>--superuser</c> option)
    /// </summary>
    public string? Superuser { get; set; }

    /// <summary>
    /// How to write files safely to disk (<c>--sync-method</c> option)
    /// </summary>
    /// <remarks>
    /// Requires <c>pg_dump</c> 17 or later
    /// </remarks>
    public PgSyncMethod? SyncMethod { get; set; }

    /// <summary>
    /// Only dump these tables (<c>--table-and-children</c> option)
    /// </summary>
    /// <remarks>
    /// Also includes the partitions and child tables of the tables. Each can be a pattern, see https://www.postgresql.org/docs/current/app-psql.html#APP-PSQL-PATTERNS.
    /// Requires <c>pg_dump</c> 16 or later
    /// </remarks>
    public IReadOnlyList<string> TablesAndChildren { get; set; } = [];

    /// <summary>
    /// Enable row security, so that only the content that the user has access to is dumped (<c>--enable-row-security</c> switch)
    /// </summary>
    /// <remarks>
    /// By default, row security is turned off, and it fails if the user cannot bypass it
    /// </remarks>
    public bool EnableRowSecurity { get; set; }

    /// <summary>
    /// File with patterns of the objects to include or exclude (<c>--filter</c> option)
    /// </summary>
    /// <remarks>
    /// Requires <c>pg_dump</c> 17 or later
    /// </remarks>
    public string? Filter { get; set; }

    /// <summary>
    /// Do not dump comments (<c>--no-comments</c> switch)
    /// </summary>
    public bool NoComments { get; set; }

    /// <summary>
    /// Do not dump data (<c>--no-data</c> switch)
    /// </summary>
    /// <remarks>
    /// Requires <c>pg_dump</c> 18 or later
    /// </remarks>
    public bool NoData { get; set; }

    /// <summary>
    /// Do not dump row security policies (<c>--no-policies</c> switch)
    /// </summary>
    /// <remarks>
    /// Requires <c>pg_dump</c> 18 or later
    /// </remarks>
    public bool NoPolicies { get; set; }

    /// <summary>
    /// Do not dump publications (<c>--no-publications</c> switch)
    /// </summary>
    public bool NoPublications { get; set; }

    /// <summary>
    /// Do not dump the schema (data definitions) (<c>--no-schema</c> switch)
    /// </summary>
    /// <remarks>
    /// Requires <c>pg_dump</c> 18 or later
    /// </remarks>
    public bool NoSchema { get; set; }

    /// <summary>
    /// Do not dump security labels (<c>--no-security-labels</c> switch)
    /// </summary>
    public bool NoSecurityLabels { get; set; }

    /// <summary>
    /// Do not dump statistics (<c>--no-statistics</c> switch)
    /// </summary>
    /// <remarks>
    /// Requires <c>pg_dump</c> 18 or later
    /// </remarks>
    public bool NoStatistics { get; set; }

    /// <summary>
    /// Do not dump subscriptions (<c>--no-subscriptions</c> switch)
    /// </summary>
    public bool NoSubscriptions { get; set; }

    /// <summary>
    /// Do not dump table access methods, so that the default is used (<c>--no-table-access-method</c> switch)
    /// </summary>
    /// <remarks>
    /// Requires <c>pg_dump</c> 15 or later
    /// </remarks>
    public bool NoTableAccessMethod { get; set; }

    /// <summary>
    /// Do not dump tablespaces, so that the default is used (<c>--no-tablespaces</c> switch)
    /// </summary>
    public bool NoTablespaces { get; set; }

    /// <summary>
    /// Key for the <c>\restrict</c> command in plain-text output. By default, it is random (<c>--restrict-key</c> option)
    /// </summary>
    /// <remarks>
    /// Only useful if the output must be the same each time. It must only have letters and digits.
    /// Requires <see cref="PgBackupFormat.Plain"/> or <see cref="PgBackupFormat.Tar"/>
    /// </remarks>
    public string? RestrictKey { get; set; }

    /// <summary>
    /// Role to use for the dump (<c>SET ROLE</c>) (<c>--role</c> option)
    /// </summary>
    /// <remarks>
    /// For when the user of the connection does not have the required privileges, but can switch to a role that does
    /// </remarks>
    public string? Role { get; set; }

    /// <summary>
    /// Only dump these sections. By default, all are dumped (<c>--section</c> option)
    /// </summary>
    public IReadOnlyList<PgBackupSection> Sections { get; set; } = [];

    /// <summary>
    /// Dump the statistics of the planner (<c>--statistics</c> switch)
    /// </summary>
    /// <remarks>
    /// Then the restored database does not need <c>ANALYZE</c>.
    /// Requires <c>pg_dump</c> 18 or later
    /// </remarks>
    public bool Statistics { get; set; }

    /// <summary>
    /// Dump only the statistics, not the schema or data (<c>--statistics-only</c> switch)
    /// </summary>
    /// <remarks>
    /// Requires <c>pg_dump</c> 18 or later
    /// </remarks>
    public bool StatisticsOnly { get; set; }

    /// <summary>
    /// Fail if a name or pattern does not match anything (<c>--strict-names</c> switch)
    /// </summary>
    public bool StrictNames { get; set; }

    /// <summary>
    /// Use <c>SET SESSION AUTHORIZATION</c> commands instead of <c>ALTER OWNER</c> to set ownership (<c>--use-set-session-authorization</c> switch)
    /// </summary>
    public bool UseSetSessionAuthorization { get; set; }
}
