# Postgres.Tools.Net

[![CI](https://github.com/jeremy-morren/Postgres.Tools.Net/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/jeremy-morren/Postgres.Tools.Net/actions/workflows/ci.yml)
[![Release](https://github.com/jeremy-morren/Postgres.Tools.Net/actions/workflows/release.yml/badge.svg)](https://github.com/jeremy-morren/Postgres.Tools.Net/actions/workflows/release.yml)
[![NuGet downloads](https://img.shields.io/nuget/dt/Postgres.Tools.Net)](https://www.nuget.org/packages/Postgres.Tools.Net)

Backup and restore PostgreSQL databases from .NET, with an Npgsql connection string or connection.

- Runs `pg_dump` and `pg_restore`, and selects the right version for the server
- Executes plain-text dumps and other `psql` scripts through Npgsql, without `psql`

## Backup and restore

This requires the PostgreSQL client tools, with the same major version as the server. [Newer versions](https://github.com/jeremy-morren/Postgres.Tools.Net/blob/main/docs/Usage.md#versions-of-the-tools) can be allowed.

```csharp
using Postgres.Tools.Net;

await PgBackup.BackupAsync(connectionString, new PgBackupOptions
{
    Format = PgBackupFormat.Custom,
    FileName = "database.dump"
});

await PgRestore.RestoreAsync(otherConnectionString, new PgRestoreOptions { Jobs = 4 }, "database.dump");
```

## Execute a psql script

This doesn't require any tools, and the script doesn't have to be a backup:

```sql
\set role reader
CREATE TABLE users (id integer, name text);
\copy users FROM 'users.csv' WITH (FORMAT csv)
\if :{?create_role}
    CREATE ROLE :"role";
\endif
\echo Created the tables
\notify 'The database is ready'
\! echo This runs a program
```

SQL, variables, `\if` and `\echo` work by default. Commands that access files or run programs throw, as do unknown commands. Override the methods of `PsqlCommandHandler` to intercept them:

```csharp
using Postgres.Tools.Net.Psql;

await PsqlRestore.RestoreAsync(connectionString, "setup.sql", new PsqlRestoreOptions
{
    Handler = new SetupHandler("scripts"),
    Output = Console.Out // For \echo
});

class SetupHandler(string directory) : PsqlCommandHandler
{
    public override async Task<PsqlCommandResult> ExecuteCommandAsync(
        PsqlSession session, PsqlBackslashCommand command, CancellationToken cancellationToken)
    {
        switch (command.Name)
        {
            // Add a command
            case "notify":
                Console.WriteLine($"Line {command.LineNumber}: {command.ReadRequiredArgument()}");
                return PsqlCommandResult.Handled;

            // Ignore a command
            case "!":
                return PsqlCommandResult.Handled;

            default:
                return await base.ExecuteCommandAsync(session, command, cancellationToken);
        }
    }

    // Allow \copy, but only from this directory
    protected override Task<Stream> OpenCopySourceAsync(
        PsqlSession session, PsqlCopyCommand copy, CancellationToken cancellationToken) =>
        copy.IsProgram
            ? throw new PsqlNotSupportedException("Programs are not allowed")
            : Task.FromResult<Stream>(File.OpenRead(Path.Combine(directory, Path.GetFileName(copy.File!))));
}
```

## Documentation

- [Usage](https://github.com/jeremy-morren/Postgres.Tools.Net/blob/main/docs/Usage.md): options, versions, passwords, all `psql` commands, encodings, TimescaleDB, databases for tests, and F#
- [Development](https://github.com/jeremy-morren/Postgres.Tools.Net/blob/main/docs/Development.md): how to build and test

## License

MIT. The parser is ported from PostgreSQL, see [THIRD-PARTY-NOTICES.txt](https://github.com/jeremy-morren/Postgres.Tools.Net/blob/main/THIRD-PARTY-NOTICES.txt).
