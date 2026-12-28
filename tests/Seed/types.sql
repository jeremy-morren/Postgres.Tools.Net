CREATE SCHEMA app;
COMMENT ON SCHEMA app IS 'Comment with ''quotes'', \backslash, ; semicolon and
a new line';

CREATE TYPE app.mood AS ENUM ('sad', 'ok', 'happy', 'it''s "complicated"');
ALTER TYPE app.mood ADD VALUE 'ecstatic' AFTER 'happy';

CREATE DOMAIN app.email AS extensions.citext CONSTRAINT has_at CHECK (VALUE ~ '^[^@]+@[^@]+$');
CREATE DOMAIN app.positive AS integer DEFAULT 1 NOT NULL CHECK (VALUE > 0);

CREATE TYPE app.address AS (street text, city text COLLATE "C", zip varchar(10), location point);

CREATE TYPE app.float_range AS RANGE (subtype = float8, subtype_diff = float8mi);

CREATE COLLATION app.case_insensitive (provider = icu, locale = 'und-u-ks-level2', deterministic = false);

-- Quoted identifiers
CREATE SCHEMA "Weird ""Schema"";--";
CREATE TYPE "Weird ""Schema"";--"."Enum \. $$" AS ENUM ('$$', '\.', E'new\nline', 'ünïcödé');
