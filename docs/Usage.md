# Usage

- [Supported versions](#supported-versions)
- [Backup and restore](#backup-and-restore)
- [Options](#options)
- [Versions of the tools](#versions-of-the-tools)
- [Passwords](#passwords)
- [psql scripts](#psql-scripts)
- [Databases for tests](#databases-for-tests)
- [TimescaleDB](#timescaledb)
- [F#](#f)

## Supported versions

- .NET 6 and later, or .NET Standard 2.0 (including .NET Framework)
- Npgsql 8 to 11 (on .NET 10 and later, 10 or 11)
- Tested with PostgreSQL 14 to 18

## Backup and restore

`PgBackup` runs `pg_dump`, and `PgRestore` runs `pg_restore`. All methods accept a connection string or an `NpgsqlConnection`, and a file or a `Stream`.

`pg_restore` can't restore plain-text dumps. If you don't know what the format of a backup is:

```csharp
var info = await PgBackupFile.GetInfoAsync("database.dump");
if (info.IsText)
    await PsqlRestore.RestoreAsync(connectionString, "database.dump");
else
    await PgRestore.RestoreAsync(connectionString, new PgRestoreOptions(), "database.dump");
```

`GetInfoAsync` returns to the start of a stream afterwards, so the stream must support seeking. Use `PeekAsync` if it doesn't.

## Options

`PgBackupOptions` and `PgRestoreOptions` have every option of `pg_dump` and `pg_restore` up to version 18, except those for the connection. Options that can be repeated are lists:

```csharp
new PgBackupOptions { Tables = ["public.orders", "public.customers"], NoOwner = true }
```

Some options require a newer version of the tools, which their documentation mentions. Older versions fail with a `PgToolCommandFailedException`.

To choose exactly what to restore, get the contents of the archive with `List`, edit it, and restore with `UseList`:

```csharp
var contents = await PgRestore.RestoreAsync(connectionString, new PgRestoreOptions { List = true }, "database.dump");
File.WriteAllLines("contents.txt", contents.Split('\n').Where(line => !line.Contains(" audit ")));
await PgRestore.RestoreAsync(connectionString, new PgRestoreOptions { UseList = "contents.txt" }, "database.dump");
```

## Versions of the tools

The tools support servers that are older than themselves (`pg_dump` 18 supports 9.2 and later), but not newer ones. `ToolSelection` in the options specifies which version to use:

| `PgToolSelection` | Version |
| --- | --- |
| `ExactVersion` (default) | The same major version as the server. If it isn't installed, throws a `PgToolNotFoundException` |
| `PreferMatchingVersion` | The same major version as the server. If it isn't installed, the earliest one that is newer |
| `Newest` | The newest one that is installed |

```csharp
new PgBackupOptions { ToolSelection = PgToolSelection.PreferMatchingVersion }
```

A newer version of the tools has some limitations:

- The output of a newer `pg_dump` isn't guaranteed to load into an older server
- `pg_dump` and `pg_restore` 17 and later set `transaction_timeout`, which older servers don't have. `PsqlRestore` skips this statement for them. `PgRestore` ignores the error, except with `ExitOnError`, `SingleTransaction` or `TransactionSize`, which throw a `NotSupportedException`.

An older `pg_restore` may not be able to read the archive of a newer `pg_dump`. If a backup is from a newer version than the server, use `PreferMatchingVersion`, which takes that into account, or `Newest`.

The tools are found in the default directories of the installers and package managers for Windows, Linux and macOS, and then in `PATH`. Set `InstallLocation` in the options to use another directory.

## Passwords

The tools need the password that the connection authenticated with. It could be from the connection string, the password provider of an `NpgsqlDataSource`, `ProvidePasswordCallback`, `PGPASSWORD`, or a passfile. Npgsql has [no public API for this](https://github.com/npgsql/npgsql/issues/6827), so it is read from Npgsql's internals. If a new version of Npgsql changes them, a `NotSupportedException` is thrown.

The password is passed to the tools with an environment variable, never as an argument.

## psql scripts

`PsqlRestore` executes scripts with a port of the parser of `psql` 19. It supports `COPY FROM stdin`, variables, `\if`, `\gset`, `\gexec`, `\copy`, `\connect`, and gzip. On .NET 11 and later, it also supports zstd.

```csharp
await using var stream = await httpClient.GetStreamAsync(url);
await PsqlRestore.RestoreAsync(connection, stream, new PsqlRestoreOptions { SingleTransaction = true });
```

Set variables with `Variables`, like the `--set` option of `psql`:

```csharp
new PsqlRestoreOptions { Variables = { ["create_role"] = "on" } }
```

### Commands

A script could be from an untrusted source, so commands that access files or run programs throw a `PsqlNotSupportedException` by default. To support them, override the methods of `PsqlCommandHandler`:

| Command | Method | Default |
| --- | --- | --- |
| `\i`, `\ir` | `OpenIncludeAsync` | Throws |
| `\copy` with a file or program | `OpenCopySourceAsync`, `OpenCopyDestinationAsync` | Throws |
| `\!` | `ExecuteShellAsync` | Throws |
| Backticks | `EvaluateBacktick` | Throws |
| Commands that aren't in this table | `ExecuteOtherAsync` | Throws |
| `\connect` | `ConnectAsync` | Changes the database of the connection |
| `\encoding` | | Sets the encoding of the rest of the script |
| `\echo`, `\qecho`, `\warn`, `\print` | `WriteAsync` | Writes to `Output` |
| `\pset`, `\x`, `\timing`, and others that format output | | Ignored |

To intercept every command in one place, override `ExecuteCommandAsync`, as in the [example](../README.md#execute-a-psql-script). Override `ExecuteQueryAsync` and `CopyInAsync` to intercept SQL, or implement `IPsqlCommandHandler` to control everything.

Commands that control how the script is read never reach the handler: `\if`, `\elif`, `\else`, `\endif`, `\set`, `\unset`, `\g`, `\gx`, `\gset`, `\gexec`, `\r`, `\q`, `\restrict` and `\unrestrict`. Neither do commands in the inactive branches of `\if`.

For example, to support `\i`:

```csharp
class IncludeHandler(string directory) : PsqlCommandHandler
{
    protected override Task<Stream> OpenIncludeAsync(PsqlSession session, string fileName, bool isRelative, CancellationToken cancellationToken) =>
        Task.FromResult<Stream>(File.OpenRead(Path.Combine(directory, Path.GetFileName(fileName))));
}
```

### Encoding

- Scripts are read as UTF-8 by default. Set `PsqlRestoreOptions.Encoding` to the PostgreSQL name of another encoding, such as `LATIN1`.
- `SET client_encoding`, `SET NAMES` and `\encoding` in the script are respected, from the next line. All dumps have one of these, so you don't need the option for them.
- Text is converted to UTF-8 while it is read, because Npgsql only sends UTF-8. The database can have any encoding that the server can convert to.
- Text that is invalid in the encoding is an error. It is never replaced with `?` or `�`.
- `COPY ... WITH (ENCODING ...)` is sent without conversion, since the server does that.
- .NET doesn't support `EUC_TW`, `EUC_JIS_2004`, `SHIFT_JIS_2004`, `MULE_INTERNAL`, `LATIN6`, `LATIN8` and `LATIN10`. They throw a `NotSupportedException`. Create the dump with `Encoding = "UTF8"` instead.
- For a few characters, .NET's conversion is different from PostgreSQL's: mostly in `JOHAB` and `BIG5`, and some symbols in `SJIS`, `EUC_KR`, `EUC_CN`, `KOI8U`, `ISO_8859_7` and `ISO_8859_8`. `EUC_JP` characters of 3 bytes throw. `Encoding = "UTF8"` avoids this too.

### Differences from psql

- `OnErrorStop` is `true` by default. If you set it to `false`, then the result has the errors.
- A quote or `\if` that isn't closed at the end of the script is an error
- `SET LOCAL client_encoding`, and rolling back a transaction that set `client_encoding`, are not supported
- `AUTOCOMMIT` off, `ON_ERROR_ROLLBACK`, the extended query protocol commands (such as `\bind`), and `COPY`, `\gset` and `\gexec` in a query with multiple commands (`\;`) are not supported
- The settings of the session are restored afterwards, unless `RestoreSessionSettings` is `false`. Dumps change `search_path`, for example.

## Databases for tests

If tests need many copies of the same database, then restore it once, and let PostgreSQL copy it:

```csharp
// Once
await PgRestore.RestoreAsync(templateConnectionString, new PgRestoreOptions { Jobs = 4 }, "database.dump");
```

```sql
-- For each test. Nothing can be connected to the template
CREATE DATABASE test_1 TEMPLATE test_template;
```

To restore only the data, to a database that already has the schema (e.g. from migrations), use `DataOnly` and `DisableTriggers`. Otherwise, foreign keys fail if the tables aren't in the right order.

These are the median times on PostgreSQL 18 with `fsync = off`, for 50 tables with foreign keys, indexes and `jsonb`. The computer was busy, so only compare them with each other:

| | 100 rows per table | 5000 rows per table |
| --- | --- | --- |
| **New database** (without `CREATE DATABASE`) | | |
| `PgRestore`, 4 jobs | 1.0 s | 1.6 s |
| `PgRestore` | 1.7 s | 3.5 s |
| `PsqlRestore` | 1.4 s | 3.3 s |
| `CREATE DATABASE ... TEMPLATE` instead | 0.4 s | 0.8 s |
| **Only data** | | |
| `PgRestore`, `DisableTriggers`, 4 jobs | 0.3 s | 1.8 s |
| `PgRestore`, `DisableTriggers` | 0.4 s | 5.2 s |

`Jobs` requires a file in the custom or directory format, not a stream.

## TimescaleDB

TimescaleDB requires [calling functions](https://docs.timescale.com/self-hosted/latest/backup-and-restore/logical-backup/) before and after a restore:

```sql
CREATE EXTENSION IF NOT EXISTS timescaledb;
SELECT timescaledb_pre_restore();
-- Restore
SELECT timescaledb_post_restore();
```

With TimescaleDB 2.28 (the last version for PostgreSQL 15), `pg_dump` fails if you use `Inserts` or `ColumnInserts` and there are compressed chunks.

## F#

```fsharp
task {
    do! PgBackup.BackupAsync(source, PgBackupOptions(Format = PgBackupFormat.Custom), stream)
    stream.Position <- 0L
    let! _ = PgRestore.RestoreAsync(target, PgRestoreOptions(), stream)
    ()
}
```

To handle backslash commands, use an object expression that inherits `PsqlCommandHandler` or implements `IPsqlCommandHandler`.
