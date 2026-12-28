#!/bin/bash
# Installs the servers and tools of multiple PostgreSQL versions on Windows, in the same directories as the installer.
# This is much faster than the installers, which can't run at the same time
# usage: install-windows.sh <version-build>...    e.g. install-windows.sh 17.12-1 18.7-1
set -euo pipefail

install() {
    local target="/c/Program Files/PostgreSQL/${1%%.*}"
    if [ -x "$target/bin/postgres.exe" ]; then
        echo "$target already exists"
        return
    fi
    local temp
    temp=$(mktemp -d)
    curl --fail --silent --show-error --location --retry 5 --retry-all-errors --output "$temp/pg.zip" \
        "https://get.enterprisedb.com/postgresql/postgresql-$1-windows-x64-binaries.zip"
    # Without pgAdmin and the symbols, which are most of it
    7z x -bd -bso0 "-o$(cygpath -w "$temp")" "$(cygpath -w "$temp/pg.zip")" pgsql/bin pgsql/lib pgsql/share
    mkdir -p "$target"
    mv "$temp"/pgsql/* "$target"
    rm -rf "$temp"
    echo "Installed $1 in $target"
}

jobs=()
for version in "$@"; do
    install "$version" &
    jobs+=($!)
done
for job in "${jobs[@]}"; do
    wait "$job"
done
