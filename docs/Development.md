# Development

The tests require PostgreSQL 14 to 18 with extensions. One image has all of them:

```bash
# Run the tests in the container, on Linux
docker build -t postgres-tools-net-tests .
docker run --rm postgres-tools-net-tests --framework net10.0

# Or only run the servers there, and the tests here
docker build --target servers -t postgres-tools-net-servers .
docker run -d --name postgres-tools-net-servers -p 127.0.0.1:5414-5418:5414-5418 postgres-tools-net-servers
dotnet test
```

- `-p:NpgsqlVersion=11.0.0` tests another version of Npgsql, and `-p:LibraryFramework=netstandard2.0` (or `net6.0`), with `--framework net8.0`, tests that build of the library.
- `PG_TEST_SERVERS` is a list of the servers, e.g. `localhost:5418`. With one server, or without the extensions, use `--filter "Category!=Seed&Category!=CrossVersion"`.
- `PG_REGRESS_DIR` is a directory of scripts to compare with the real `psql`, e.g. `src/test/regress/sql` of PostgreSQL.
- [CI](../.github/workflows/pull_request.yml) runs everything on Ubuntu in the container, and everything except the seed database on Windows and macOS, because the extensions aren't available there. They use PostgreSQL 14 to 18, except that Homebrew no longer has 14 for macOS.
- Package versions are in [Directory.Packages.props](../Directory.Packages.props), and the output is in `artifacts`.
- [tests/Seed](../tests/Seed) creates the database for the tests. It uses as many features of PostgreSQL as possible, as well as PostGIS, TimescaleDB, pgvector, and others.

## Releases

1. Change the version in [version.props](../version.props).
2. When all tests pass on `main`, [ci.yml](../.github/workflows/ci.yml) creates a draft release with the package. Later pushes replace it.
3. Publish the draft. [release.yml](../.github/workflows/release.yml) then pushes the package to nuget.org with [trusted publishing](https://learn.microsoft.com/nuget/nuget-org/trusted-publishing), so there is no API key. It also pushes it to GitHub Packages.

This requires a trusted publishing policy on nuget.org, for this repository, the workflow `release.yml` and the environment `NuGet`, and the secret `NUGET_USER`, with the nuget.org user name of whoever created the policy.

Builds are reproducible: with `CI=true`, building the same commit with the same SDK and operating system creates the same assemblies, in any directory. Releases are built on Ubuntu.
