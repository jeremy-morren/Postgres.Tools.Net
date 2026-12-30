CREATE TABLE app.extension_types (
    id integer PRIMARY KEY,
    path ltree, email citext,
    numbers integer[], cube cube, isbn isbn13, seg seg
);
INSERT INTO app.extension_types
SELECT i, ('Top.Science.n' || i)::ltree, 'USER' || i,
       ARRAY[i, i + 1], cube(ARRAY[i, 2]), '978-0-393-04002-9', '1.5 .. 2.5'
FROM generate_series(1, 100) i;
CREATE INDEX extension_types_path ON app.extension_types USING gist (path);
CREATE INDEX extension_types_numbers ON app.extension_types USING gin (numbers gin__int_ops);
CREATE INDEX extension_types_bloom ON app.extension_types USING bloom (id) WITH (length = 80, col1 = 2);

\if :has_vector
    CREATE TABLE app.vector_types (
        id integer PRIMARY KEY,
        embedding vector(3), half halfvec(3), sparse sparsevec(5), bits bit(3)
    );
    INSERT INTO app.vector_types
    SELECT i, ('[' || i || ',2,3]')::vector, '[1,2,3]', '{1:1.5,3:2}/5', B'101' FROM generate_series(1, 100) i;
    CREATE INDEX vector_types_hnsw ON app.vector_types USING hnsw (embedding vector_l2_ops) WITH (m = 8, ef_construction = 32);
    CREATE INDEX vector_types_ivfflat ON app.vector_types USING ivfflat (embedding vector_cosine_ops) WITH (lists = 2);
\endif

\if :has_h3
    CREATE TABLE app.h3_types (id integer PRIMARY KEY, cell h3index);
    INSERT INTO app.h3_types SELECT i, h3_latlng_to_cell(point(115.8, -31.9 + i), 7) FROM generate_series(1, 100) i;
\endif

\if :has_hll
    CREATE TABLE app.hll_types (id integer PRIMARY KEY, distinct_users hll);
    INSERT INTO app.hll_types SELECT i, hll_add(hll_empty(), hll_hash_integer(i)) FROM generate_series(1, 100) i;
\endif

-- Foreign tables
CREATE SERVER br_remote FOREIGN DATA WRAPPER postgres_fdw OPTIONS (host 'localhost', dbname 'none', port '1');
CREATE USER MAPPING FOR br_reader SERVER br_remote OPTIONS (user 'reader', password 'it''s');
CREATE FOREIGN TABLE app.remote (id integer OPTIONS (column_name 'remote_id'), name text) SERVER br_remote OPTIONS (table_name 'remote');

-- pg_partman stores its configuration in tables of the extension
\if :has_partman
    CREATE TABLE app.managed (id bigint NOT NULL, at timestamptz NOT NULL) PARTITION BY RANGE (at);
    SELECT partman.create_parent('app.managed', 'at', '1 month', p_start_partition => '2024-01-01 00:00:00+00', p_premake => 1);
    INSERT INTO app.managed SELECT i, timestamptz '2024-01-01 00:00:00+00' + i * interval '1 day' FROM generate_series(0, 50) i;
\endif
