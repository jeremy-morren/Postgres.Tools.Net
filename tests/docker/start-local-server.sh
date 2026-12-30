#!/bin/bash
# Creates and starts a temporary server without a container, for tests on Windows and macOS
# usage: start-local-server.sh <PostgreSQL bin directory> <data directory> <port>
set -euo pipefail

bin=$1 data=$2 port=$3
mkdir -p "$data"
printf 'postgres' > "$data.password"
"$bin/initdb" --pgdata "$data/data" --username postgres --pwfile "$data.password" \
    --auth scram-sha-256 --encoding UTF8 --no-locale --no-sync > /dev/null
rm "$data.password"
options="-p $port -c fsync=off -c max_connections=200 -c wal_level=logical -c unix_socket_directories="
if [ -f "$("$bin/pg_config" --sharedir)/extension/timescaledb.control" ]; then
    # Otherwise the extension can't be created
    options="$options -c shared_preload_libraries=timescaledb -c timescaledb.telemetry_level=off -c max_worker_processes=32 -c max_locks_per_transaction=256"
fi
# The server inherits the output, so without a file, anything that reads it would wait until the server is stopped
if ! "$bin/pg_ctl" --pgdata "$data/data" --log "$data/log.txt" --wait \
    --options "$options" start \
    < /dev/null > "$data/pg_ctl.txt" 2>&1; then
    cat "$data/pg_ctl.txt" "$data/log.txt"
    exit 1
fi
