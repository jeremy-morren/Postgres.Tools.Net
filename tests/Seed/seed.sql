-- Creates the test database, with as many features of PostgreSQL as possible.
-- Can be executed with psql, and with PsqlRestore.
-- Extensions that aren't part of PostgreSQL are only used if they are installed. All of them are in the container (see Dockerfile)
\set ON_ERROR_STOP on
\set QUIET on

SET client_min_messages = warning;
SET timezone = 'UTC';

SELECT current_setting('server_version_num')::int >= 150000 AS v15,
       current_setting('server_version_num')::int >= 160000 AS v16,
       current_setting('server_version_num')::int >= 170000 AS v17,
       current_setting('server_version_num')::int >= 180000 AS v18
\gset

SELECT bool_or(name = 'postgis') AS has_postgis,
       bool_or(name = 'timescaledb') AS has_timescaledb,
       bool_or(name = 'vector') AS has_vector,
       bool_or(name = 'h3') AS has_h3,
       bool_or(name = 'hll') AS has_hll,
       bool_or(name = 'rum') AS has_rum,
       bool_or(name = 'pg_partman') AS has_partman
FROM pg_available_extensions
\gset

\ir roles.sql
\ir extensions.sql
\ir types.sql
\ir tables.sql
\ir functions.sql
\ir data.sql
\ir search.sql
\if :has_postgis
    \ir spatial.sql
\endif
\if :has_timescaledb
    \ir timescale.sql
\endif
\ir extension-types.sql
\ir security.sql
\ir versions.sql

ANALYZE;
