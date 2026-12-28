GRANT USAGE ON SCHEMA app TO br_reader, "br Weird""Role";
GRANT SELECT ON ALL TABLES IN SCHEMA app TO br_reader;
GRANT SELECT (id, name), UPDATE (name) ON app.customer TO "br Weird""Role" WITH GRANT OPTION;
GRANT USAGE ON SEQUENCE app.custom_seq TO br_reader;
GRANT USAGE ON TYPE app.mood TO br_reader;
REVOKE EXECUTE ON FUNCTION app.add(integer, integer) FROM PUBLIC;
ALTER DEFAULT PRIVILEGES IN SCHEMA app GRANT SELECT ON TABLES TO br_reader;
ALTER DEFAULT PRIVILEGES IN SCHEMA app REVOKE EXECUTE ON FUNCTIONS FROM PUBLIC;
ALTER TABLE app.audit OWNER TO br_owner;
ALTER FUNCTION app.quotes() OWNER TO "br Weird""Role";

ALTER TABLE app.employee ENABLE ROW LEVEL SECURITY, FORCE ROW LEVEL SECURITY;
CREATE POLICY own_department ON app.employee AS RESTRICTIVE FOR SELECT TO br_reader USING (department_id = 1);
CREATE POLICY insert_all ON app.employee FOR INSERT WITH CHECK (name <> ';');

CREATE PUBLICATION br_publication FOR TABLE app.customer, app.vehicle WITH (publish = 'insert, update');
CREATE PUBLICATION br_everything FOR ALL TABLES;
ALTER TABLE app.customer REPLICA IDENTITY USING INDEX customer_external_id_key;
