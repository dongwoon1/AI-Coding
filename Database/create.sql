-- Create the development database only on first run.
SELECT 'CREATE DATABASE company_portal'
WHERE NOT EXISTS (SELECT FROM pg_database WHERE datname = 'company_portal')
\gexec
