CREATE SCHEMA extensions;
CREATE SCHEMA partman;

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
CREATE EXTENSION postgis SCHEMA public;
CREATE EXTENSION postgis_raster SCHEMA public;
CREATE EXTENSION postgis_topology;
CREATE EXTENSION timescaledb SCHEMA public;
CREATE EXTENSION vector SCHEMA extensions;
CREATE EXTENSION h3 SCHEMA extensions;
CREATE EXTENSION hll SCHEMA extensions;
CREATE EXTENSION rum SCHEMA extensions;
CREATE EXTENSION pg_partman SCHEMA partman;

SET search_path = public, extensions;
