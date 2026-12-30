module Postgres.Tools.Net.FSharp.Tests

open System
open System.IO
open System.Text
open System.Threading.Tasks
open FluentAssertions
open Npgsql
open Postgres.Tools.Net
open Postgres.Tools.Net.Psql
open Xunit

let private server =
    match Environment.GetEnvironmentVariable "PG_TEST_SERVERS" with
    | null | "" -> "localhost:5418"
    | servers -> servers.Split(',') |> Array.last

let private connString (database: string) =
    let parts = server.Split(':')
    $"Host={parts[0]};Port={parts[1]};Username=postgres;Password=postgres;Pooling=false;Database={database}"

let private execute (connString: string) (sql: string) : Task<obj | null> = task {
    use connection = new NpgsqlConnection(connString)
    do! connection.OpenAsync()
    use command = new NpgsqlCommand(sql, connection)
    return! command.ExecuteScalarAsync()
}

/// Runs a test with two empty databases
let private withDatabases (test: string -> string -> Task<unit>) : Task = task {
    let names = [ for _ in 1..2 -> "br_" + Guid.NewGuid().ToString("N") ]
    try
        for name in names do
            let! _ = execute (connString "postgres") $"CREATE DATABASE {name} TEMPLATE template0"
            ()
        do! test (connString names[0]) (connString names[1])
    finally
        for name in names do
            (execute (connString "postgres") $"DROP DATABASE IF EXISTS {name} WITH (FORCE)").GetAwaiter().GetResult() |> ignore
}

[<Fact>]
let ``Backup and restore with pg_dump and pg_restore`` () =
    withDatabases (fun source target -> task {
        let! _ = execute source "CREATE TABLE a (id integer); INSERT INTO a SELECT generate_series(1, 10)"
        use stream = new MemoryStream()
        do! PgBackup.BackupAsync(source, PgBackupOptions(Format = PgBackupFormat.Custom, Compression = PgBackupCompressionOptions.Format(PgBackupCompression.Gzip, 9)), stream)

        stream.Position <- 0L
        let! info = PgBackupFile.GetInfoAsync stream
        info.IsText.Should().BeFalse() |> ignore
        match Option.ofNullable info.Format with
        | Some PgBackupFormat.Custom -> ()
        | other -> failwith $"Unexpected format {other}"

        let! _ = PgRestore.RestoreAsync(target, PgRestoreOptions(ExitOnError = true), stream)
        let! count = execute target "SELECT count(*) FROM a"
        (Convert.ToInt64 count).Should().Be(10L) |> ignore
    })

[<Fact>]
let ``Restore script`` () =
    withDatabases (fun source target -> task {
        let! _ = execute source "CREATE TABLE a (id integer, name text); INSERT INTO a SELECT i, 'ünï' || i FROM generate_series(1, 10) i"
        use stream = new MemoryStream()
        do! PgBackup.BackupAsync(source, PgBackupOptions(), stream)
        PgBackupFile.GetInfo(ReadOnlySpan(stream.ToArray())).IsText.Should().BeTrue() |> ignore

        stream.Position <- 0L
        use connection = new NpgsqlConnection(target)
        let! result = PsqlRestore.RestoreAsync(connection, stream, PsqlRestoreOptions(SingleTransaction = true))
        result.StatementCount.Should().BePositive() |> ignore
        let! name = execute target "SELECT name FROM a WHERE id = 10"
        (string name).Should().Be("ünï10") |> ignore
    })

let private restore handler (script: string) = task {
    use stream = new MemoryStream(Encoding.UTF8.GetBytes script)
    return! PsqlRestore.RestoreAsync(connString "postgres", stream, PsqlRestoreOptions(Handler = handler))
}

[<Fact>]
let ``Handler with object expression`` () : Task = task {
    let received = ResizeArray<string>()
    let handler =
        { new IPsqlCommandHandler with
            member _.ExecuteQueryAsync(_, statements, _) =
                received.AddRange statements
                Task.CompletedTask

            member _.CopyInAsync(_, statement, data, _) = task {
                use reader = new StreamReader(data)
                let! text = reader.ReadToEndAsync()
                received.Add $"{statement} {text}"
            }

            member _.ExecuteCommandAsync(_, command, _) =
                received.Add $"{command} {command.ReadArgument()}"
                Task.FromResult PsqlCommandResult.Handled

            member _.EvaluateBacktick(_, _) = raise (PsqlNotSupportedException "No shell") }

    let! _ = restore handler "SELECT 1;\nCOPY a FROM stdin;\n1\n\\.\n\\custom 'argument'\n"
    received.Should().Equal("SELECT 1;", "COPY a FROM stdin; 1\n", "\\custom argument") |> ignore
}

/// Only changes one command of the default handler
type IncludeHandler(content: string) =
    inherit PsqlCommandHandler()

    override _.OpenIncludeAsync(_, _, _, _) =
        Task.FromResult<Stream>(new MemoryStream(Encoding.UTF8.GetBytes content))

[<Fact>]
let ``Handler with inheritance`` () : Task = task {
    let! result = restore (IncludeHandler "SELECT 2;") "SELECT 1;\n\\i other.sql\nSELECT 3;"
    result.StatementCount.Should().Be(3) |> ignore
}

[<Fact>]
let ``Error has position`` () : Task = task {
    try
        let! _ = restore (PsqlCommandHandler()) "SELECT 1;\nSELECT missing;"
        failwith "Should throw"
    with :? PsqlScriptException as e ->
        e.Error.LineNumber.Should().Be(2) |> ignore
        match e.Error.Exception with
        | :? PostgresException as p -> p.SqlState.Should().Be("42703") |> ignore
        | other -> raise other
}
