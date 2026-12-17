-- Account setup is available through the local provisioning command only.
CREATE TABLE IF NOT EXISTS credentials (
 login text PRIMARY KEY REFERENCES accounts,
 password_hash text NOT NULL,
 is_admin boolean NOT NULL DEFAULT false,
 version uuid NOT NULL DEFAULT gen_random_uuid()
);
GRANT CONNECT ON DATABASE company_portal TO portal_app;
GRANT USAGE ON SCHEMA public TO portal_app;
GRANT SELECT ON modules, announcements, partners, items, warehouses, inventory,
    orders, order_lines, production_jobs, departments, employees, attendance, accounts TO portal_app;
GRANT SELECT ON credentials TO portal_app;
GRANT UPDATE(enabled) ON accounts TO portal_app;
GRANT UPDATE(version,password_hash) ON credentials TO portal_app;
GRANT INSERT(login,employee,enabled) ON accounts TO portal_app;
GRANT INSERT(login,password_hash) ON credentials TO portal_app;
-- Reference data is maintained by administrators through the API.
GRANT INSERT, UPDATE(name) ON partners, departments, warehouses TO portal_app;
GRANT INSERT, UPDATE(name,department) ON employees TO portal_app;
GRANT INSERT, UPDATE(name,unit) ON items TO portal_app;
-- Order headers and lines are committed together.
GRANT INSERT ON orders, order_lines TO portal_app;
