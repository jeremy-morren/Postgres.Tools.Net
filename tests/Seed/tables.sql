CREATE SEQUENCE app.custom_seq AS smallint START 100 INCREMENT BY -5 MINVALUE -1000 MAXVALUE 100 CACHE 3 CYCLE;

CREATE TABLE app.customer (
    id integer GENERATED ALWAYS AS IDENTITY (START WITH 1000 INCREMENT BY 10) PRIMARY KEY,
    external_id uuid NOT NULL DEFAULT gen_random_uuid() UNIQUE,
    email app.email NOT NULL,
    name text COLLATE app.case_insensitive,
    mood app.mood DEFAULT 'ok',
    address app.address,
    tags text[] NOT NULL DEFAULT '{}',
    attributes extensions.hstore,
    profile jsonb,
    created_at timestamptz NOT NULL DEFAULT '2024-01-01 00:00:00+00',
    name_length integer GENERATED ALWAYS AS (length(name)) STORED,
    dropped integer
);
-- Leaves a gap in the numbers of the columns
ALTER TABLE app.customer DROP COLUMN dropped;
ALTER TABLE app.customer ADD COLUMN level app.positive;
ALTER TABLE app.customer ALTER COLUMN profile SET STORAGE EXTERNAL, ALTER COLUMN email SET STATISTICS 500;
COMMENT ON TABLE app.customer IS 'Customers';
COMMENT ON COLUMN app.customer.email IS E'E-mail\taddress';

CREATE UNIQUE INDEX customer_email ON app.customer (lower(email::text)) INCLUDE (name) WHERE level > 0;
CREATE INDEX customer_tags ON app.customer USING gin (tags);
CREATE INDEX customer_profile ON app.customer USING gin (profile jsonb_path_ops);
CREATE INDEX customer_created ON app.customer USING brin (created_at) WITH (pages_per_range = 32);
CREATE INDEX customer_mood ON app.customer USING hash (mood);
CREATE STATISTICS app.customer_stats (dependencies, ndistinct, mcv) ON mood, level FROM app.customer;
ALTER TABLE app.customer CLUSTER ON customer_pkey;
ALTER TABLE app.customer SET (fillfactor = 70, autovacuum_enabled = false);

-- All built-in types
CREATE TABLE app.all_types (
    id bigserial PRIMARY KEY,
    c_smallint smallint, c_int integer, c_bigint bigint, c_numeric numeric(30, 10), c_numeric_any numeric,
    c_real real, c_double double precision, c_money money, c_bool boolean,
    c_char char(5), c_varchar varchar(50), c_text text, c_name name, c_bytea bytea,
    c_date date, c_time time(3), c_timetz timetz, c_timestamp timestamp, c_timestamptz timestamptz, c_interval interval,
    c_uuid uuid, c_json json, c_jsonb jsonb, c_jsonpath jsonpath, c_xml xml,
    c_inet inet, c_cidr cidr, c_macaddr macaddr, c_macaddr8 macaddr8, c_bit bit(5), c_varbit bit varying,
    c_point point, c_line line, c_lseg lseg, c_box box, c_path path, c_polygon polygon, c_circle circle,
    c_int4range int4range, c_numrange numrange, c_tstzrange tstzrange, c_daterange daterange, c_int4multirange int4multirange,
    c_custom_range app.float_range, c_int_matrix integer[][], c_composites app.address[], c_enums app.mood[],
    c_regclass regclass, c_pg_lsn pg_lsn, c_oid oid
);

-- References in a circle, so the constraints must be created after the data
CREATE TABLE app.department (id integer PRIMARY KEY, name text NOT NULL, manager_id integer);
CREATE TABLE app.employee (
    id integer PRIMARY KEY,
    name text NOT NULL,
    department_id integer NOT NULL REFERENCES app.department DEFERRABLE INITIALLY DEFERRED,
    supervisor_id integer REFERENCES app.employee ON DELETE SET NULL
);
ALTER TABLE app.department ADD FOREIGN KEY (manager_id) REFERENCES app.employee ON UPDATE CASCADE DEFERRABLE;
ALTER TABLE app.employee ADD CONSTRAINT not_valid CHECK (name <> 'invalid') NOT VALID;

CREATE TABLE app.reservation (
    room integer,
    during tstzrange,
    EXCLUDE USING gist (room WITH =, during WITH &&) WHERE (room > 0)
);

-- Partitions: range, then hash, and list
CREATE TABLE app.measurement (id bigint, city text, at date NOT NULL, value double precision) PARTITION BY RANGE (at);
CREATE TABLE app.measurement_2023 PARTITION OF app.measurement FOR VALUES FROM ('2023-01-01') TO ('2024-01-01');
CREATE TABLE app.measurement_2024 PARTITION OF app.measurement FOR VALUES FROM ('2024-01-01') TO ('2025-01-01') PARTITION BY HASH (id);
CREATE TABLE app.measurement_2024_0 PARTITION OF app.measurement_2024 FOR VALUES WITH (MODULUS 2, REMAINDER 0);
CREATE TABLE app.measurement_2024_1 PARTITION OF app.measurement_2024 FOR VALUES WITH (MODULUS 2, REMAINDER 1);
CREATE TABLE app.measurement_default PARTITION OF app.measurement DEFAULT;
CREATE INDEX measurement_at ON app.measurement (at DESC NULLS LAST);
CREATE TABLE app.region (code text, name text) PARTITION BY LIST (code);
CREATE TABLE app.region_eu PARTITION OF app.region FOR VALUES IN ('DE', 'FR', NULL);

-- Inheritance
CREATE TABLE app.vehicle (id integer PRIMARY KEY, wheels integer CHECK (wheels >= 0));
CREATE TABLE app.car (doors integer) INHERITS (app.vehicle);
ALTER TABLE app.car ALTER COLUMN wheels SET DEFAULT 4;

CREATE UNLOGGED TABLE app.cache (key text PRIMARY KEY, value bytea);
CREATE TABLE app.typed OF app.address (street NOT NULL);
CREATE TABLE app.no_columns ();
CREATE TABLE app.empty (id integer);

-- Names that have to be quoted, and that look like commands of psql
CREATE TABLE "Weird ""Schema"";--"."Table\with ""quotes""
\! echo and a new line" (
    "select" integer PRIMARY KEY,
    "Column ;" text DEFAULT E'\\.\n\\q',
    "$1" "Weird ""Schema"";--"."Enum \. $$",
    "ünïcödé 日本語" text
);

-- Data that is hard to copy
CREATE TABLE app.text_values (id integer PRIMARY KEY, value text);

-- Large objects
CREATE TABLE app.document (id integer PRIMARY KEY, name text, content oid, managed extensions.lo);
CREATE TRIGGER document_managed BEFORE UPDATE OR DELETE ON app.document
    FOR EACH ROW EXECUTE FUNCTION extensions.lo_manage(managed);
