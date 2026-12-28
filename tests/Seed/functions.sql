CREATE FUNCTION app.add(a integer, b integer DEFAULT 1) RETURNS integer
    LANGUAGE sql IMMUTABLE STRICT PARALLEL SAFE COST 5
    AS 'SELECT a + b;';

-- The scanner must not end the statement at the semicolons in the body
CREATE FUNCTION app.new_style(a integer) RETURNS integer
    LANGUAGE sql
BEGIN ATOMIC
    SELECT 1;
    SELECT CASE WHEN a > 0 THEN a ELSE 0 END;
END;

CREATE FUNCTION app.returns_expression(a text) RETURNS text
    LANGUAGE sql IMMUTABLE
    RETURN upper(a) || ';';

CREATE FUNCTION app.quotes() RETURNS text LANGUAGE plpgsql AS $outer$
DECLARE
    /* comment with ; and /* nested */ and ' */
    result text := $inner$ $$ ; ' " \. $inner$;
BEGIN
    -- line comment ' with a quote; and :variable
    EXECUTE $$SELECT 'a;b' || E'\'' || U&'\0041'$$ INTO result;
    RETURN result || $x$:'variable' :"variable" :variable$x$;
EXCEPTION WHEN OTHERS THEN
    RETURN 'line 1
\q
\.
line 4	tab';
END
$outer$;

CREATE FUNCTION app.set_of(n integer, OUT id integer, OUT name text) RETURNS SETOF record
    LANGUAGE plpgsql STABLE ROWS 10 SET search_path = app, public
    AS $$ BEGIN RETURN QUERY SELECT i, 'n' || i FROM generate_series(1, n) i; END $$;

CREATE FUNCTION app.variadic_sum(VARIADIC numbers integer[]) RETURNS bigint
    LANGUAGE sql AS $$ SELECT sum(n) FROM unnest(numbers) n $$;

CREATE PROCEDURE app.do_work(INOUT counter integer) LANGUAGE plpgsql SECURITY DEFINER AS $$
BEGIN
    counter := counter + 1;
END $$;

-- Aggregate, operator, operator class and cast
CREATE AGGREGATE app.product(double precision) (SFUNC = float8mul, STYPE = double precision, INITCOND = '1');
CREATE FUNCTION app.address_eq(app.address, app.address) RETURNS boolean
    LANGUAGE sql IMMUTABLE AS 'SELECT $1.street = $2.street AND $1.zip = $2.zip';
CREATE OPERATOR app.=== (LEFTARG = app.address, RIGHTARG = app.address, FUNCTION = app.address_eq, COMMUTATOR = OPERATOR(app.===));
CREATE FUNCTION app.address_text(app.address) RETURNS text LANGUAGE sql IMMUTABLE AS $$ SELECT $1.street || ', ' || $1.city $$;
CREATE CAST (app.address AS text) WITH FUNCTION app.address_text(app.address) AS ASSIGNMENT;
CREATE FUNCTION app.int_reverse_cmp(integer, integer) RETURNS integer LANGUAGE sql IMMUTABLE AS 'SELECT btint4cmp($2, $1)';
CREATE OPERATOR FAMILY app.int_family USING btree;
CREATE OPERATOR CLASS app.int_reverse FOR TYPE integer USING btree FAMILY app.int_family AS
    OPERATOR 1 >, OPERATOR 2 >=, OPERATOR 3 =, OPERATOR 4 <=, OPERATOR 5 <, FUNCTION 1 app.int_reverse_cmp(integer, integer);
CREATE INDEX employee_reverse ON app.employee (id app.int_reverse);

-- Views
CREATE VIEW app.happy_customers WITH (security_barrier) AS
    SELECT id, name, email FROM app.customer WHERE mood >= 'happy' WITH LOCAL CHECK OPTION;
CREATE RECURSIVE VIEW app.hierarchy (id, name, path) AS
    SELECT id, name, ARRAY[id] FROM app.employee WHERE supervisor_id IS NULL
    UNION ALL
    SELECT e.id, e.name, h.path || e.id FROM app.employee e JOIN hierarchy h ON e.supervisor_id = h.id;
CREATE MATERIALIZED VIEW app.measurement_summary AS
    SELECT city, count(*) AS count, avg(value) AS average FROM app.measurement GROUP BY city ORDER BY city;
CREATE UNIQUE INDEX measurement_summary_city ON app.measurement_summary (city);
CREATE MATERIALIZED VIEW app.not_populated AS SELECT 1 AS id WITH NO DATA;
-- Views that depend on each other
CREATE VIEW app.circular_b AS SELECT 1 AS id;
CREATE VIEW app.circular_a AS SELECT id FROM app.circular_b;

-- Triggers and rules
CREATE TABLE app.audit (id serial, table_name text, operation text);
CREATE FUNCTION app.write_audit() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    INSERT INTO app.audit (table_name, operation) VALUES (TG_TABLE_NAME, TG_OP);
    RETURN NULL;
END $$;
CREATE TRIGGER customer_audit AFTER INSERT OR UPDATE OF name, email OR DELETE ON app.customer
    FOR EACH STATEMENT EXECUTE FUNCTION app.write_audit();
CREATE TRIGGER disabled_trigger AFTER DELETE ON app.vehicle FOR EACH ROW EXECUTE FUNCTION app.write_audit();
ALTER TABLE app.vehicle DISABLE TRIGGER disabled_trigger;
CREATE CONSTRAINT TRIGGER constraint_trigger AFTER INSERT ON app.reservation
    DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION app.write_audit();
CREATE RULE cache_no_delete AS ON DELETE TO app.cache DO INSTEAD (SELECT 1; SELECT 2);
CREATE FUNCTION app.on_ddl() RETURNS event_trigger LANGUAGE plpgsql AS $$ BEGIN NULL; END $$;
CREATE EVENT TRIGGER br_ddl ON ddl_command_end WHEN TAG IN ('CREATE TABLE') EXECUTE FUNCTION app.on_ddl();
