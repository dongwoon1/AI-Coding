-- Menu catalog and staff directory
CREATE TABLE IF NOT EXISTS modules (
 id integer PRIMARY KEY, category text NOT NULL, name text UNIQUE NOT NULL, description text NOT NULL
);
CREATE TABLE IF NOT EXISTS departments (
 code text PRIMARY KEY, name text UNIQUE NOT NULL
);
CREATE TABLE IF NOT EXISTS employees (
 code text PRIMARY KEY, name text NOT NULL, department text NOT NULL REFERENCES departments
);
-- Accounts start disabled. Authentication is configured separately.
CREATE TABLE IF NOT EXISTS accounts (
 login text PRIMARY KEY, employee text UNIQUE NOT NULL REFERENCES employees, enabled boolean NOT NULL DEFAULT false
);
CREATE TABLE IF NOT EXISTS attendance (
 employee text REFERENCES employees, started_at timestamptz, ended_at timestamptz,
 PRIMARY KEY(employee, started_at), CHECK (ended_at > started_at)
);
-- Trading partners, materials and storage
CREATE TABLE IF NOT EXISTS partners (
 code text PRIMARY KEY, name text NOT NULL
);
CREATE TABLE IF NOT EXISTS items (
 code text PRIMARY KEY, name text NOT NULL, unit text NOT NULL
);
CREATE TABLE IF NOT EXISTS warehouses (
 code text PRIMARY KEY, name text NOT NULL
);
CREATE TABLE IF NOT EXISTS inventory (
 warehouse text REFERENCES warehouses, item text REFERENCES items,
 quantity numeric(15,3) NOT NULL CHECK(quantity >= 0), PRIMARY KEY(warehouse,item)
);
-- Sales and procurement share order headers and lines
CREATE TABLE IF NOT EXISTS orders (
 code text PRIMARY KEY, kind text NOT NULL CHECK(kind IN ('sale','purchase')),
 partner text NOT NULL REFERENCES partners, ordered_on date NOT NULL,
 owner_code text NOT NULL REFERENCES employees
);
CREATE TABLE IF NOT EXISTS order_lines (
 order_code text REFERENCES orders, line_no integer CHECK(line_no > 0),
 item text NOT NULL REFERENCES items, quantity numeric(15,3) NOT NULL CHECK(quantity > 0),
 unit_price numeric(15,2) NOT NULL CHECK(unit_price >= 0), PRIMARY KEY(order_code,line_no)
);
-- Production jobs can reference a specific order line
CREATE TABLE IF NOT EXISTS production_jobs (
 code text PRIMARY KEY, order_code text, line_no integer, product text NOT NULL REFERENCES items,
 quantity numeric(15,3) NOT NULL CHECK(quantity > 0), due_on date NOT NULL,
 FOREIGN KEY(order_code,line_no) REFERENCES order_lines MATCH FULL
);
CREATE TABLE IF NOT EXISTS announcements (
 code text PRIMARY KEY, title text NOT NULL, body text NOT NULL, author text NOT NULL REFERENCES employees
);
