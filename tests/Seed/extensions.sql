CREATE SCHEMA extensions;

-- contrib
CREATE EXTENSION hstore SCHEMA extensions;
CREATE EXTENSION ltree SCHEMA extensions;
CREATE EXTENSION citext SCHEMA extensions;
CREATE EXTENSION pg_trgm SCHEMA extensions;
CREATE EXTENSION btree_gist SCHEMA extensions;
CREATE EXTENSION btree_gin SCHEMA extensions;
CREATE EXTENSION "uuid-ossp" SCHEMA extensions;
CREATE EXTENSION pgcrypto SCHEMA extensions;
CREATE EXTENSION intarray SCHEMA extensions;
CREATE EXTENSION cube SCHEMA extensions;
CREATE EXTENSION isn SCHEMA extensions;
CREATE EXTENSION seg SCHEMA extensions;
CREATE EXTENSION unaccent SCHEMA extensions;
CREATE EXTENSION dict_int SCHEMA extensions;
CREATE EXTENSION fuzzystrmatch SCHEMA extensions;
CREATE EXTENSION tablefunc SCHEMA extensions;
CREATE EXTENSION bloom SCHEMA extensions;
CREATE EXTENSION lo SCHEMA extensions;
CREATE EXTENSION postgres_fdw SCHEMA extensions;

-- Others
\if :has_postgis
    CREATE EXTENSION postgis SCHEMA public;
    CREATE EXTENSION postgis_raster SCHEMA public;
    CREATE EXTENSION postgis_topology;
\endif
\if :has_timescaledb
    CREATE EXTENSION timescaledb SCHEMA public;
\endif
\if :has_vector
    CREATE EXTENSION vector SCHEMA extensions;
\endif
\if :has_h3
    CREATE EXTENSION h3 SCHEMA extensions;
\endif
\if :has_hll
    CREATE EXTENSION hll SCHEMA extensions;
\endif
\if :has_rum
    CREATE EXTENSION rum SCHEMA extensions;
\endif
\if :has_partman
    CREATE SCHEMA partman;
    CREATE EXTENSION pg_partman SCHEMA partman;
\endif

SET search_path = public, extensions;
