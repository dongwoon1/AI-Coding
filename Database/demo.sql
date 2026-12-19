-- Compatibility entry point for the isolated demo cluster. Run with psql -1.
DO $$
BEGIN
 IF inet_server_port() IS DISTINCT FROM 55433 THEN RAISE EXCEPTION 'Demo data requires the local demo cluster'; END IF;
END $$;
\ir workforce.sql
