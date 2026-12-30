# Runs the tests on Linux, against a server of each PostgreSQL version. All versions are installed in one image,
# so this also tests that the right version of the tools is used, and backups between versions.
#
# Run the tests, from the root of the repository:
#   docker build -f tests/Dockerfile -t postgres-tools-net-tests .
#   docker run --rm postgres-tools-net-tests
#
# Only run the servers, for tests on the host (see tests/docker/run-servers.sh for the ports):
#   docker build -f tests/Dockerfile --target servers -t postgres-tools-net-servers .
#   docker run --rm -d --name postgres-tools-net-servers -p 127.0.0.1:5414-5419:5414-5419 postgres-tools-net-servers

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS servers

ARG PG_VERSIONS="14 15 16 17 18"

ENV DEBIAN_FRONTEND=noninteractive
RUN apt-get update \
    && apt-get install -y --no-install-recommends ca-certificates postgresql-common \
    && /usr/share/postgresql-common/pgdg/apt.postgresql.org.sh -y \
    && sed -i 's/^#\?create_main_cluster.*/create_main_cluster = false/' /etc/postgresql-common/createcluster.conf \
    && rm -rf /var/lib/apt/lists/*

# contrib is included in the package of the server
RUN apt-get update \
    && for v in $PG_VERSIONS; do \
        echo "postgresql-$v postgresql-$v-postgis-3 postgresql-$v-pgvector postgresql-$v-h3 postgresql-$v-hll postgresql-$v-rum postgresql-$v-partman"; \
    done | xargs apt-get install -y --no-install-recommends \
    && rm -rf /var/lib/apt/lists/*

# From its own repository, because the package of Debian doesn't have compression or continuous aggregates
RUN curl -fsSL https://packagecloud.io/timescale/timescaledb/gpgkey -o /etc/apt/keyrings/timescaledb.asc --create-dirs \
    && . /etc/os-release \
    && echo "deb [signed-by=/etc/apt/keyrings/timescaledb.asc] https://packagecloud.io/timescale/timescaledb/$ID/ $VERSION_CODENAME main" \
        > /etc/apt/sources.list.d/timescaledb.list \
    && apt-get update \
    && for v in $PG_VERSIONS; do echo "timescaledb-2-postgresql-$v"; done | xargs apt-get install -y --no-install-recommends \
    && rm -rf /var/lib/apt/lists/*

COPY tests/docker/create-servers.sh tests/docker/run-servers.sh /usr/local/bin/
RUN sed -i 's/\r$//' /usr/local/bin/*.sh && chmod +x /usr/local/bin/*.sh && create-servers.sh

# Otherwise the first write to a file copies it from the image. That is slow, and PostgreSQL fails if a signal interrupts it
VOLUME /var/lib/postgresql

EXPOSE 5414-5419
HEALTHCHECK --interval=2s --timeout=5s --retries=30 CMD run-servers.sh --check
CMD [ "run-servers.sh", "--wait" ]


FROM servers AS tests

# The SDK that builds everything, and the runtimes that it doesn't have
COPY --from=mcr.microsoft.com/dotnet/sdk:11.0 /usr/share/dotnet /usr/share/dotnet
COPY --from=mcr.microsoft.com/dotnet/core/runtime:2.2 /usr/share/dotnet/shared /usr/share/dotnet/shared
COPY --from=mcr.microsoft.com/dotnet/runtime:3.1 /usr/share/dotnet/shared /usr/share/dotnet/shared
COPY --from=mcr.microsoft.com/dotnet/runtime:5.0 /usr/share/dotnet/shared /usr/share/dotnet/shared
COPY --from=mcr.microsoft.com/dotnet/runtime:6.0 /usr/share/dotnet/shared /usr/share/dotnet/shared
COPY --from=mcr.microsoft.com/dotnet/runtime:7.0 /usr/share/dotnet/shared /usr/share/dotnet/shared
COPY --from=mcr.microsoft.com/dotnet/runtime:8.0 /usr/share/dotnet/shared /usr/share/dotnet/shared
COPY --from=mcr.microsoft.com/dotnet/runtime:9.0 /usr/share/dotnet/shared /usr/share/dotnet/shared
# .NET 5 and earlier require older versions of OpenSSL and ICU than Ubuntu has
COPY --from=mcr.microsoft.com/dotnet/runtime:3.1 /usr/lib/x86_64-linux-gnu/libssl.so.1.1 /usr/lib/x86_64-linux-gnu/libcrypto.so.1.1 \
    /usr/lib/x86_64-linux-gnu/libicu*.so.63* /usr/lib/x86_64-linux-gnu/

WORKDIR /src
# Restore separately, so that it is cached until a project changes
COPY *.slnx *.props global.json nuget.config key.snk LICENSE Readme.md THIRD-PARTY-NOTICES.txt ./
COPY src/Postgres.Tools.Net/*.csproj src/Postgres.Tools.Net/packages.lock.json src/Postgres.Tools.Net/
COPY tests/*.props tests/
COPY tests/Postgres.Tools.Net.Tests/*.csproj tests/Postgres.Tools.Net.Tests/
COPY tests/Postgres.Tools.Net.FSharp.Tests/*.fsproj tests/Postgres.Tools.Net.FSharp.Tests/
RUN dotnet restore

COPY . .

COPY tests/docker/run-tests.sh /usr/local/bin/
RUN sed -i 's/\r$//' /usr/local/bin/run-tests.sh && chmod +x /usr/local/bin/run-tests.sh
ENTRYPOINT [ "run-tests.sh" ]
CMD []
