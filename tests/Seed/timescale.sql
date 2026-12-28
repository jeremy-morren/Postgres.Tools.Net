CREATE SCHEMA metrics;
CREATE TABLE metrics.reading (
    time timestamptz NOT NULL,
    device_id integer NOT NULL,
    value double precision,
    details jsonb
);
SELECT create_hypertable('metrics.reading', 'time', chunk_time_interval => interval '1 day');
CREATE INDEX reading_device ON metrics.reading (device_id, time DESC);
INSERT INTO metrics.reading
SELECT timestamptz '2024-01-01 00:00:00+00' + i * interval '10 minutes', i % 4, cos(i), jsonb_build_object('i', i)
FROM generate_series(0, 999) i;

-- Also partitioned by another column
CREATE TABLE metrics.event (time timestamptz NOT NULL, device_id integer NOT NULL, name text, PRIMARY KEY (device_id, time));
SELECT create_hypertable('metrics.event', 'time', 'device_id', 2, chunk_time_interval => interval '7 days');
INSERT INTO metrics.event
SELECT timestamptz '2024-01-01 00:00:00+00' + i * interval '1 hour', i % 4, 'Event ' || i FROM generate_series(0, 499) i;

-- Compress some of the chunks
ALTER TABLE metrics.reading SET (timescaledb.compress, timescaledb.compress_segmentby = 'device_id', timescaledb.compress_orderby = 'time DESC');
SELECT count(compress_chunk(c)) FROM show_chunks('metrics.reading', older_than => timestamptz '2024-01-04 00:00:00+00') c;

CREATE MATERIALIZED VIEW metrics.hourly WITH (timescaledb.continuous, timescaledb.materialized_only = false) AS
    SELECT time_bucket('1 hour', time) AS bucket, device_id, avg(value) AS average, count(*) AS count
    FROM metrics.reading GROUP BY 1, 2 WITH NO DATA;
CALL refresh_continuous_aggregate('metrics.hourly', NULL, '2024-01-05 00:00:00+00');

-- The policies must not run, because the tests compare the data
SELECT alter_job(add_retention_policy('metrics.event', interval '100 years'), scheduled => false);
SELECT alter_job(add_continuous_aggregate_policy('metrics.hourly', interval '30 days', interval '1 hour', interval '1 hour'), scheduled => false);
