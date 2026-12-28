-- Creates the test database, with as many features of PostgreSQL as possible.
-- Can be executed with psql, and with PsqlRestore
\set ON_ERROR_STOP on
\set QUIET on

SET client_min_messages = warning;
SET timezone = 'UTC';

SELECT current_setting('server_version_num')::int >= 150000 AS v15,
       current_setting('server_version_num')::int >= 160000 AS v16,
       current_setting('server_version_num')::int >= 170000 AS v17,
       current_setting('server_version_num')::int >= 180000 AS v18
\gset

\ir roles.sql
\ir extensions.sql
\ir types.sql
\ir tables.sql
\ir functions.sql
\ir data.sql
\ir search.sql
\ir spatial.sql
\ir timescale.sql
\ir extension-types.sql
\ir security.sql
\ir versions.sql

ANALYZE;
