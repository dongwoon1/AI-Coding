-- A separate runtime role cannot create tables or manage other roles.
\getenv app_key PORTAL_DB_KEY
SELECT 'CREATE ROLE portal_app LOGIN'
WHERE NOT EXISTS (SELECT FROM pg_roles WHERE rolname='portal_app')
\gexec
ALTER ROLE portal_app PASSWORD :'app_key';
