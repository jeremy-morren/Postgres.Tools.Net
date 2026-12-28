#!/bin/bash
# Runs the tests against the server of each PostgreSQL version. Arguments are passed to dotnet test, e.g.:
#   --framework net9.0
#   -p:LibraryFramework=netstandard2.0    Test this build of the library
#   -p:NpgsqlVersion=11.0.0               Test another version of Npgsql
set -euo pipefail

run-servers.sh
PG_TEST_SERVERS=$(ls /usr/lib/postgresql | sort -n | sed 's/^/localhost:54/' | paste -sd,)
export PG_TEST_SERVERS
echo "Servers: $PG_TEST_SERVERS"

exec dotnet test "$@"
