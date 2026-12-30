# Development

The tests require PostgreSQL 14 to 18 with extensions. One [image](../tests/Dockerfile) has all of them:

```bash
# Run the tests in the container, on Linux
docker build -f tests/Dockerfile -t postgres-tools-net-tests .
docker run --rm postgres-tools-net-tests --framework net10.0

# Or only run the servers there, and the tests here
docker build -f tests/Dockerfile --target servers -t postgres-tools-net-servers .
docker run -d --name postgres-tools-net-servers -p 127.0.0.1:5414-5418:5414-5418 postgres-tools-net-servers
dotnet test
```

- The tests run on every framework from .NET Core 2.2 to .NET 11, and on Windows, also .NET Framework 4.8. `--framework net10.0` selects one. .NET Framework and .NET Core 2.2 use the `netstandard2.0` build of the library, and .NET Core 3.1 and .NET 5 the `netstandard2.1` build. On Windows, the tests of .NET Core 2.2 run one at a time, because processes inherit open sockets there, which can break the connections of other tests.
- `-p:NpgsqlVersion=11.0.0` tests another version of Npgsql.
- `PG_TEST_SERVERS` is a list of the servers, e.g. `localhost:5418`. With one server, use `--filter "Category!=CrossVersion"`.
- `PG_REGRESS_DIR` is a directory of scripts to compare with the real `psql`, e.g. `src/test/regress/sql` of PostgreSQL.
- [CI](../.github/workflows/pull_request.yml) runs the same frameworks on Ubuntu (in the container) and Windows. macOS runs .NET 6 and later, without PostgreSQL 14, which Homebrew no longer has.
- Package versions are in [Directory.Packages.props](../Directory.Packages.props), and the output is in `artifacts`.
- The job summary of CI has the test results and code coverage of all jobs. Pull requests also get them as comments. To create the same report locally, run `dotnet test --settings tests/ci.runsettings`, and then `tests/coverage-report.sh artifacts/test-results artifacts/coverage`.
- [tests/Seed](../tests/Seed) creates the database for the tests. It uses as many features of PostgreSQL as possible, as well as PostGIS, TimescaleDB, pgvector, and others. Extensions that aren't part of PostgreSQL are only used if the server has them: the container has all of them, Windows has pg_partman, and TimescaleDB for PostgreSQL 16 and later, and macOS has none.

## Releases

1. Change the version in [version.props](../version.props).
2. When all tests pass on `main`, [ci.yml](../.github/workflows/ci.yml) creates a draft release with the package. Later pushes replace it.
3. Publish the draft. [release.yml](../.github/workflows/release.yml) then pushes the package to nuget.org with [trusted publishing](https://learn.microsoft.com/nuget/nuget-org/trusted-publishing), so there is no API key. It also pushes it to GitHub Packages.

This requires a trusted publishing policy on nuget.org, for this repository, the workflow `release.yml` and the environment `NuGet`, and the secret `NUGET_USER`, with the nuget.org user name of whoever created the policy.

Builds are reproducible: with `CI=true`, building the same commit with the same SDK and operating system creates the same assemblies, in any directory. Releases are built on Ubuntu.
