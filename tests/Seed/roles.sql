-- Roles are shared by all databases, so another test could create them at the same time
DO $$
DECLARE
    name text;
BEGIN
    PERFORM pg_advisory_xact_lock(5414);
    FOREACH name IN ARRAY ARRAY['br_owner', 'br_reader', 'br Weird"Role'] LOOP
        IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = name) THEN
            BEGIN
                EXECUTE format('CREATE ROLE %I NOLOGIN', name);
            EXCEPTION WHEN duplicate_object OR unique_violation THEN
                NULL;
            END;
        END IF;
    END LOOP;
END
$$;
