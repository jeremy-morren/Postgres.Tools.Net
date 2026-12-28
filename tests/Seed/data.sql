INSERT INTO app.customer (external_id, email, name, mood, address, tags, attributes, profile, created_at, level)
SELECT md5(i::text)::uuid, 'user' || i || '@Example.com', 'Name ' || i,
       (enum_range(NULL::app.mood))[1 + i % 5],
       CASE WHEN i % 3 > 0 THEN ROW(i || ' "Main" St, (Unit \1)', 'City', '0' || i, point(i, -i))::app.address END,
       ARRAY['tag' || i % 7, 'with, comma', 'with "quotes"', NULL],
       hstore(ARRAY['key', 'other => key'], ARRAY[i::text, NULL]),
       jsonb_build_object('id', i, 'nested', jsonb_build_object('text', E'line\nline\t"\\', 'array', jsonb_build_array(1, null, 1.50))),
       timestamptz '2024-01-01 00:00:00+00' + i * interval '1 hour',
       1 + i % 3
FROM generate_series(1, 500) i;

INSERT INTO app.all_types DEFAULT VALUES;
INSERT INTO app.all_types VALUES (
    DEFAULT, -32768, 2147483647, -9223372036854775808, 12345678901234567890.0123456789, 'NaN',
    'Infinity', 1e-300, 12.34, true,
    'ab', 'varchar', 'text', 'name', '\x00ff5c0a0d09',
    '4713-01-01 BC', '23:59:59.999', '12:00:00+05:30', 'infinity', '2024-02-29 12:34:56.789012+00', '1 year 2 mons -3 days 04:05:06.789',
    'a0eebc99-9c0b-4ef8-bb6d-6bb9bd380a11', '{"a" :  1, "a": 2}', '{"b": [1, {"c": null}]}', '$.a[*] ? (@ > 1)', '<a b="c">d<!-- e --></a>',
    '192.168.1.1/24', '10.0.0.0/8', '08:00:2b:01:02:03', '08:00:2b:01:02:03:04:05', B'10101', B'1',
    '(1,2)', '{1,2,3}', '[(0,0),(1,1)]', '((0,0),(2,2))', '[(0,0),(1,1),(2,0)]', '((0,0),(1,1),(2,0))', '<(0,0),5>',
    '[1,10)', '(,5.5]', '[2024-01-01 00:00+00,)', 'empty', '{[1,3),[5,7)}',
    '[1.5,2.5)', '{{1,2},{3,NULL}}', ARRAY[ROW('a,b', NULL, '"', point(1, 2))::app.address, NULL], '{sad,"it''s \"complicated\""}',
    'app.customer', '16/B374D848', 4294967295);

BEGIN;
SET CONSTRAINTS ALL DEFERRED;
INSERT INTO app.employee SELECT i, 'Employee ' || i, 1 + i % 3, NULLIF(i / 4, 0) FROM generate_series(1, 50) i;
INSERT INTO app.department VALUES (1, 'A', 1), (2, 'B', 2), (3, 'C', NULL);
COMMIT;

INSERT INTO app.reservation VALUES (1, '[2024-01-01 00:00+00,2024-01-02 00:00+00)'), (1, '[2024-01-02 00:00+00,2024-01-03 00:00+00)');
INSERT INTO app.measurement
SELECT i, 'City ' || i % 5, date '2023-06-01' + i, sin(i) FROM generate_series(1, 1000) i;
INSERT INTO app.region VALUES ('DE', 'Germany'), (NULL, 'Unknown');
INSERT INTO app.vehicle VALUES (1, 2);
INSERT INTO app.car (id, doors) VALUES (2, 4);
INSERT INTO app.cache VALUES ('a', '\x5c2e');
INSERT INTO app.typed VALUES ('Street', 'City');
INSERT INTO app.no_columns DEFAULT VALUES;
INSERT INTO "Weird ""Schema"";--"."Table\with ""quotes""
\! echo and a new line" VALUES (1, DEFAULT, '\.', '日本語 🐘'), (2, ';', E'new\nline', NULL);

-- Copy from the script, with everything that must be escaped
COPY app.text_values (id, value) FROM stdin;
1	\\.
2	\N
3	
4	\\N
5	tab\tnew line\nreturn\rboth\r\nbackspace\bfeed\fvertical\v
6	backslash \\ and \\\\ and \\n
7	ünïcödé 日本語 🐘
8	  spaces  
9	\\! echo command; SELECT 1; -- comment
10	:variable :'variable' $$ ' "
\.

INSERT INTO app.text_values VALUES (11, repeat('long line ', 100000)), (12, E'\\.\n\\.\n'), (13, E'\u2028\u0085\ufeff');

SELECT setval('app.custom_seq', 42, false);
SELECT nextval('app.custom_seq');

-- Large objects, including one that is larger than a page, and one that isn't referenced
INSERT INTO app.document VALUES
    (1, 'small', lo_from_bytea(500001, '\x00010203ff'), NULL),
    (2, 'large', lo_from_bytea(500002, convert_to(repeat('large object ', 20000), 'UTF8')), lo_from_bytea(500003, ''));
SELECT lo_from_bytea(500004, 'not referenced');
COMMENT ON LARGE OBJECT 500004 IS 'Large object';
GRANT SELECT ON LARGE OBJECT 500004 TO br_reader;

REFRESH MATERIALIZED VIEW app.measurement_summary;
