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
-- Append-only material movements record manual adjustments, deliveries and completed jobs.
CREATE TABLE IF NOT EXISTS stock_movements (
 id uuid PRIMARY KEY,
 warehouse text NOT NULL REFERENCES warehouses,
 item text NOT NULL REFERENCES items,
 delta numeric(15,3) NOT NULL CHECK(delta<>0),
 balance numeric(15,3) NOT NULL CHECK(balance>=0),
 reason text NOT NULL CHECK(length(btrim(reason)) BETWEEN 1 AND 160),
 employee text NOT NULL REFERENCES employees,
 posted_at timestamptz NOT NULL DEFAULT clock_timestamp(),
 order_code text, line_no integer,
 job text UNIQUE REFERENCES production_jobs,
 FOREIGN KEY(order_code,line_no) REFERENCES order_lines MATCH FULL,
 CHECK(job IS NULL OR (order_code IS NULL AND delta>0))
);
CREATE INDEX IF NOT EXISTS stock_history_idx ON stock_movements(posted_at DESC);
CREATE INDEX IF NOT EXISTS stock_line_idx ON stock_movements(order_code,line_no);
GRANT SELECT,INSERT ON stock_movements TO portal_app;
GRANT INSERT,UPDATE(quantity) ON inventory TO portal_app;
GRANT INSERT ON production_jobs TO portal_app;
-- A person may only have one active shift, even under simultaneous requests.
CREATE UNIQUE INDEX IF NOT EXISTS attendance_open_shift ON attendance(employee) WHERE ended_at IS NULL;
GRANT INSERT,UPDATE(ended_at) ON attendance TO portal_app;
-- Seed announcements have no known publication time.
CREATE TABLE IF NOT EXISTS announcement_times (
 code text PRIMARY KEY REFERENCES announcements,
 published timestamptz NOT NULL DEFAULT now()
);
GRANT INSERT ON announcements TO portal_app;
GRANT SELECT,INSERT ON announcement_times TO portal_app;
-- Append-only snapshots include optional profile fields and the signed-in editor.
CREATE TABLE IF NOT EXISTS directory_history (
 revision bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
 kind text NOT NULL CHECK(kind IN ('partners','employees','items','warehouses','departments')),
 code text NOT NULL, name text NOT NULL, extra text,
 profile jsonb NOT NULL CHECK(jsonb_typeof(profile)='object'),
 editor text NOT NULL REFERENCES employees,
 recorded timestamptz NOT NULL DEFAULT clock_timestamp()
);
CREATE INDEX IF NOT EXISTS directory_history_lookup ON directory_history(kind,code,revision DESC);
GRANT SELECT, INSERT ON directory_history TO portal_app;
-- Inspection entries are immutable. A new decision supersedes earlier checks for a job.
CREATE TABLE IF NOT EXISTS inspections (
 id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
 job text NOT NULL REFERENCES production_jobs,
 heat text NOT NULL CHECK(length(heat) BETWEEN 1 AND 48),
 verdict text NOT NULL CHECK(verdict IN ('hold','pass')),
 note text NOT NULL CHECK(length(note) BETWEEN 1 AND 1000),
 inspector text NOT NULL REFERENCES employees,
 inspected_at timestamptz NOT NULL DEFAULT clock_timestamp()
);
CREATE INDEX IF NOT EXISTS inspections_job ON inspections(job,id DESC);
GRANT SELECT,INSERT ON inspections TO portal_app;
-- Cancellation preserves the original order and its lines.
CREATE TABLE IF NOT EXISTS order_cancellations (
 order_code text PRIMARY KEY REFERENCES orders,
 reason text NOT NULL CHECK(length(btrim(reason)) BETWEEN 1 AND 240),
 employee text NOT NULL REFERENCES employees,
 cancelled_at timestamptz NOT NULL DEFAULT clock_timestamp()
);
GRANT SELECT, INSERT ON order_cancellations TO portal_app;
-- Leave requests and review notes are retained for the employee and reviewers.
CREATE TABLE IF NOT EXISTS leave_requests (
 id uuid PRIMARY KEY,
 employee text NOT NULL REFERENCES employees,
 category text NOT NULL CHECK(category IN ('paid','special','other')),
 starts date NOT NULL,
 ends date NOT NULL CHECK(ends>=starts),
 note text NOT NULL CHECK(length(note)<=500),
 submitted timestamptz NOT NULL DEFAULT clock_timestamp(),
 status text NOT NULL DEFAULT 'pending' CHECK(status IN ('pending','approved','rejected','withdrawn')),
 reviewer text REFERENCES employees,
 review_note text CHECK(length(review_note)<=500),
 reviewed timestamptz,
 CHECK((status='pending' AND reviewer IS NULL AND reviewed IS NULL)
    OR (status='withdrawn' AND reviewer=employee AND reviewer IS NOT NULL AND reviewed IS NOT NULL)
    OR (status IN ('approved','rejected') AND reviewer<>employee AND reviewer IS NOT NULL AND reviewed IS NOT NULL))
);
CREATE INDEX IF NOT EXISTS leave_requests_owner ON leave_requests(employee,starts,ends);
CREATE INDEX IF NOT EXISTS leave_requests_status ON leave_requests(status,submitted DESC);
GRANT SELECT,INSERT,UPDATE(status,reviewer,review_note,reviewed) ON leave_requests TO portal_app;
-- A transfer joins two ledger entries. Material issues link a negative entry to its job.
CREATE TABLE IF NOT EXISTS warehouse_transfers (
 issued uuid PRIMARY KEY REFERENCES stock_movements,
 received uuid NOT NULL UNIQUE REFERENCES stock_movements,
 CHECK(issued<>received)
);
CREATE TABLE IF NOT EXISTS production_materials (
 movement uuid PRIMARY KEY REFERENCES stock_movements,
 job text NOT NULL REFERENCES production_jobs
);
CREATE INDEX IF NOT EXISTS production_materials_job ON production_materials(job);
GRANT SELECT,INSERT ON warehouse_transfers,production_materials TO portal_app;
-- This log never includes password hashes or temporary passwords.
CREATE TABLE IF NOT EXISTS account_events (
 id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
 login text NOT NULL REFERENCES accounts,
 action text NOT NULL CHECK(action IN ('created','temporary','provisioned','changed','enabled','disabled')),
 actor text NOT NULL REFERENCES accounts,
 occurred timestamptz NOT NULL DEFAULT clock_timestamp()
);
CREATE INDEX IF NOT EXISTS account_event_lookup ON account_events(login,id DESC);
GRANT SELECT,INSERT ON account_events TO portal_app;
-- Only changes to the actual password may clear the first-login requirement.
CREATE OR REPLACE VIEW pending_password_changes AS
 SELECT login FROM (
   SELECT DISTINCT ON (login) login,action FROM account_events
   WHERE action IN ('temporary','created','changed','provisioned')
   ORDER BY login,id DESC
 ) changes WHERE action IN ('created','temporary');
GRANT SELECT ON pending_password_changes TO portal_app;

-- Files are never written to the web root. Downloads require an active portal session.
CREATE TABLE IF NOT EXISTS announcement_files (
 id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
 notice text NOT NULL REFERENCES announcements,
 filename text NOT NULL CHECK(length(filename) BETWEEN 1 AND 160),
 media_type text NOT NULL,
 payload bytea NOT NULL CHECK(octet_length(payload) BETWEEN 1 AND 20971520)
);
CREATE INDEX IF NOT EXISTS notice_files_idx ON announcement_files(notice);
GRANT SELECT,INSERT ON announcement_files TO portal_app;

-- Logical deletion preserves foreign keys, audit trails and historical stock balances.
CREATE TABLE IF NOT EXISTS portal_removals (
 area text NOT NULL, record_key text NOT NULL, removed_by text NOT NULL REFERENCES accounts(login),
 removed_at timestamptz NOT NULL DEFAULT now(), PRIMARY KEY(area,record_key)
);
GRANT SELECT, INSERT ON portal_removals TO portal_app;
CREATE OR REPLACE FUNCTION portal_visible(section text, ref text) RETURNS boolean
LANGUAGE sql STABLE AS $$
 SELECT NOT EXISTS (SELECT FROM portal_removals WHERE area=section AND record_key=ref)
$$;

-- Reject stale editor submissions that reference archived master data.
CREATE OR REPLACE FUNCTION require_active_reference() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE ref text:=to_jsonb(NEW)->>TG_ARGV[1];
BEGIN
 IF current_user='portal_app' AND ref IS NOT NULL THEN
   PERFORM pg_advisory_xact_lock_shared(hashtext(TG_ARGV[0]||':'||ref),-41);
   IF NOT portal_visible(TG_ARGV[0],ref) THEN
     RAISE EXCEPTION 'Archived reference' USING ERRCODE='23503';
   END IF;
 END IF;
 RETURN NEW;
END $$;
DO $$
DECLARE link record;
BEGIN
 FOR link IN SELECT * FROM (VALUES
   ('employees','department','departments'),('accounts','employee','employees'),
   ('orders','partner','partners'),('order_lines','item','items'),('production_jobs','product','items'),
   ('inventory','warehouse','warehouses'),('inventory','item','items'),
   ('stock_movements','warehouse','warehouses'),('stock_movements','item','items')
 ) AS refs(tbl,col,area) LOOP
   EXECUTE format('CREATE OR REPLACE TRIGGER %I BEFORE INSERT OR UPDATE OF %I ON %I FOR EACH ROW EXECUTE FUNCTION require_active_reference(%L,%L)',
      'active_'||link.col,link.col,link.tbl,link.area,link.col);
 END LOOP;
END $$;

\ir payroll.sql
