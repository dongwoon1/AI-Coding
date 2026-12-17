-- A separate runtime role cannot create tables or manage other roles.
\getenv app_key PORTAL_DB_KEY
SELECT 'CREATE ROLE portal_app LOGIN'
WHERE NOT EXISTS (SELECT FROM pg_roles WHERE rolname='portal_app')
\gexec
ALTER ROLE portal_app PASSWORD :'app_key';
GRANT CONNECT ON DATABASE company_portal TO portal_app;
GRANT USAGE ON SCHEMA public TO portal_app;
GRANT SELECT ON modules, announcements, partners, items, warehouses, inventory,
    orders, order_lines, production_jobs, departments, employees, attendance, accounts TO portal_app;
