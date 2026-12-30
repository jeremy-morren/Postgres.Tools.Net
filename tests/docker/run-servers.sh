#!/bin/bash
# Starts the server of each PostgreSQL version. The port is 54 and then the version, e.g. 5418
#   --check  Only check that all servers are ready
#   --wait   Wait until the container is stopped
set -euo pipefail

versions=$(ls /usr/lib/postgresql | sort -n)

if [ "${1:-}" = "--check" ]; then
    for version in $versions; do
        "/usr/lib/postgresql/$version/bin/pg_isready" --quiet --host localhost --port "54$version"
    done
    exit
fi

# If the container was stopped before, then these can still be there
rm -f /var/run/postgresql/.s.PGSQL.* /var/lib/postgresql/*/main/postmaster.pid

pids=()
for version in $versions; do
    pg_ctlcluster "$version" main start &
    pids+=($!)
done
for pid in "${pids[@]}"; do
    wait "$pid"
done

if [ "${1:-}" = "--wait" ]; then
    trap 'for version in $versions; do pg_ctlcluster "$version" main stop --mode immediate & done; wait; exit 0' TERM INT
    sleep infinity &
    wait
fi
