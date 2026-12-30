#!/bin/bash
# Creates a server for each installed PostgreSQL version, when building the image. The port is 54 and then the version
set -euo pipefail

for version in $(ls /usr/lib/postgresql | sort -n); do
    pg_createcluster "$version" main --port "54$version" --locale C.UTF-8 --encoding UTF8 -- --auth-host=scram-sha-256 --auth-local=trust --no-sync > /dev/null

    # The data is only for tests, so it doesn't need to be durable
    cat > "/etc/postgresql/$version/main/conf.d/tests.conf" <<EOF
listen_addresses = '*'
shared_preload_libraries = 'timescaledb'
timescaledb.telemetry_level = off
fsync = off
synchronous_commit = off
full_page_writes = off
autovacuum = off
shared_buffers = 64MB
max_worker_processes = 32
max_connections = 200
max_locks_per_transaction = 256
wal_level = logical
EOF
    echo "host all all all scram-sha-256" >> "/etc/postgresql/$version/main/pg_hba.conf"

    pg_ctlcluster "$version" main start
    su postgres -c "psql --quiet --port 54$version --command \"ALTER USER postgres WITH PASSWORD 'postgres'\""
    pg_ctlcluster "$version" main stop
done
