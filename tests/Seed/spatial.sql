CREATE SCHEMA spatial;
CREATE TABLE spatial.place (
    id integer PRIMARY KEY,
    name text,
    location geography(Point, 4326),
    area geometry(MultiPolygon, 3857),
    track geometry(LineStringZM, 4326),
    anything geometry,
    bounds box2d
);
INSERT INTO spatial.place
SELECT i, 'Place ' || i,
       ST_SetSRID(ST_MakePoint(115 + i / 100.0, -32 + i / 100.0), 4326)::geography,
       ST_Multi(ST_Transform(ST_Buffer(ST_SetSRID(ST_MakePoint(i / 10.0, i / 10.0), 4326), 0.01, 2), 3857)),
       ST_SetSRID(ST_MakeLine(ST_MakePoint(i, 1, 2, 3), ST_MakePoint(i, 4, 5, 6)), 4326),
       CASE i % 3 WHEN 0 THEN 'POINT EMPTY'::geometry WHEN 1 THEN 'CIRCULARSTRING(0 0, 1 1, 2 0)'::geometry
           ELSE 'GEOMETRYCOLLECTION(POINT(1 2), LINESTRING(0 0, 1 1))'::geometry END,
       'BOX(0 0,1 1)'::box2d
FROM generate_series(1, 100) i;
CREATE INDEX place_location ON spatial.place USING gist (location);
CREATE INDEX place_area ON spatial.place USING spgist (area);
CREATE INDEX place_track ON spatial.place USING gist (track gist_geometry_ops_nd);

-- Data of a table that belongs to the extension
INSERT INTO spatial_ref_sys (srid, auth_name, auth_srid, srtext, proj4text)
VALUES (990001, 'custom', 990001, 'LOCAL_CS["custom"]', '+proj=longlat +datum=WGS84 +no_defs');
CREATE TABLE spatial.custom_projection (id integer, location geometry(Point, 990001));
INSERT INTO spatial.custom_projection VALUES (1, ST_SetSRID(ST_MakePoint(1, 2), 990001));

CREATE TABLE spatial.elevation (id integer PRIMARY KEY, raster raster);
INSERT INTO spatial.elevation VALUES (1, ST_AddBand(ST_MakeEmptyRaster(10, 10, 0, 0, 1, -1, 0, 0, 4326), '8BUI'::text, 7, 0));
SELECT AddRasterConstraints('spatial'::name, 'elevation'::name, 'raster'::name);

SELECT topology.CreateTopology('br_topology', 4326);
SELECT topology.AddTopoGeometryColumn('br_topology', 'spatial', 'place', 'topology', 'POINT');
UPDATE spatial.place SET topology = topology.toTopoGeom(location::geometry, 'br_topology', 1) WHERE id <= 3;
