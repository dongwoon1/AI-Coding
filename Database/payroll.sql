-- Compensation access is separate from editable job titles.
CREATE TABLE IF NOT EXISTS pay_roles (
 employee text REFERENCES employees, department text NOT NULL REFERENCES departments,
 duty text CHECK(duty IN ('manager','head','lead','negotiator','president')),
 PRIMARY KEY(employee,duty)
);
CREATE OR REPLACE VIEW pay_people AS
 SELECT e.code,e.name,e.department,d.name AS team,
   EXISTS(SELECT FROM pay_roles WHERE employee=e.code AND department=e.department AND duty='head') AS head,
   EXISTS(SELECT FROM pay_roles WHERE employee=e.code AND department=e.department AND duty='manager') AS manager,
   EXISTS(SELECT FROM pay_roles WHERE employee=e.code AND department=e.department AND duty='president') AS president,
   EXISTS(SELECT FROM pay_roles WHERE employee=e.code AND department=e.department AND duty='negotiator') AS negotiator,
   EXISTS(SELECT FROM pay_roles WHERE employee=e.code AND department=e.department AND duty='lead') AS lead
 FROM employees e JOIN departments d ON d.code=e.department
 WHERE e.code<>'SYSADMIN' AND portal_visible('employees',e.code);
CREATE TABLE IF NOT EXISTS pay_rates (
 employee text REFERENCES employees, effective date, annual numeric(14,2) NOT NULL CHECK(annual>0),
 PRIMARY KEY(employee,effective)
);
CREATE TABLE IF NOT EXISTS pay_bonus (
 employee text REFERENCES employees, period date, amount numeric(12,2) NOT NULL CHECK(amount>=0),
 PRIMARY KEY(employee,period)
);
CREATE TABLE IF NOT EXISTS pay_signatures (
 employee text REFERENCES employees, period date, department text NOT NULL REFERENCES departments,
 first_by text REFERENCES employees, first_at timestamptz, final_by text REFERENCES employees, final_at timestamptz,
 PRIMARY KEY(employee,period), CHECK(employee<>first_by AND employee<>final_by AND first_by<>final_by)
);
CREATE TABLE IF NOT EXISTS pay_reports (
 department text REFERENCES departments,period date,submitted_by text NOT NULL REFERENCES employees,
 submitted_at timestamptz NOT NULL DEFAULT now(), PRIMARY KEY(department,period)
);
CREATE TABLE IF NOT EXISTS pay_lines (
 period date, department text NOT NULL, employee text REFERENCES employees, name text NOT NULL,
 days integer NOT NULL,hours numeric(12,2) NOT NULL,overtime numeric(12,2) NOT NULL,
 annual numeric(14,2) NOT NULL,base numeric(14,2) NOT NULL,premium numeric(14,2) NOT NULL,bonus numeric(14,2) NOT NULL,
 gross numeric(15,2) GENERATED ALWAYS AS (base+premium+bonus) STORED,
 processed_by text REFERENCES employees,processed_at timestamptz,
 PRIMARY KEY(employee,period),FOREIGN KEY(department,period) REFERENCES pay_reports
);
CREATE TABLE IF NOT EXISTS salary_windows (
 notice text PRIMARY KEY REFERENCES announcements,opens date UNIQUE NOT NULL
);
CREATE TABLE IF NOT EXISTS salary_cases (
 id uuid PRIMARY KEY DEFAULT gen_random_uuid(),employee text NOT NULL REFERENCES employees,
 notice text NOT NULL REFERENCES salary_windows,requested timestamptz NOT NULL DEFAULT now(),
 outcome text CHECK(outcome IN ('agreed','failed')),proposed numeric(14,2) CHECK(proposed>0),
 recorded_by text REFERENCES employees,recorded_at timestamptz,
 stage integer NOT NULL DEFAULT 0 CHECK(stage BETWEEN 0 AND 5),effective date,
 UNIQUE(employee,notice),CHECK((outcome IS NOT DISTINCT FROM 'agreed')=(proposed IS NOT NULL)),
 CHECK(employee<>recorded_by)
);
CREATE TABLE IF NOT EXISTS salary_signatures (
 case_id uuid REFERENCES salary_cases,step integer CHECK(step BETWEEN 1 AND 4),
 actor text NOT NULL REFERENCES employees,approved_at timestamptz NOT NULL DEFAULT now(),
 PRIMARY KEY(case_id,step),UNIQUE(case_id,actor)
);
CREATE TABLE IF NOT EXISTS pay_mail (
 id uuid PRIMARY KEY DEFAULT gen_random_uuid(),case_id uuid NOT NULL REFERENCES salary_cases,
 recipient text NOT NULL CHECK(recipient IN ('hr','finance')),queued timestamptz NOT NULL DEFAULT now(),
 sent timestamptz,attempts int NOT NULL DEFAULT 0,retry_at timestamptz NOT NULL DEFAULT now(),
 UNIQUE(case_id,recipient)
);
-- Stay consistent with the existing attendance ledger: use the shift start date in Japan.
CREATE OR REPLACE VIEW pay_shifts AS
 SELECT employee,(started_at AT TIME ZONE 'Asia/Tokyo')::date AS workday,
   started_at, ended_at,extract(epoch FROM ended_at-started_at)/3600 AS hours
 FROM attendance WHERE portal_visible('attendance',employee||':'||extract(epoch FROM started_at)::text);
CREATE OR REPLACE FUNCTION pay_summary(m date)
RETURNS TABLE(employee text, days int,hours numeric,overtime numeric,unfinished boolean)
LANGUAGE sql STABLE AS $$
 WITH daily AS (
   SELECT employee,workday,sum(hours) h,bool_or(ended_at IS NULL) unfinished
   FROM pay_shifts WHERE workday>=date_trunc('week',m::timestamp)::date AND workday<m+interval '1 month'
   GROUP BY employee,workday
 ), cumul AS (
   SELECT *,sum(h) OVER (PARTITION BY employee,date_trunc('week',workday::timestamp) ORDER BY workday) week_hours
   FROM daily
 )
 SELECT employee,count(*)::int,sum(h),sum(least(h,greatest(week_hours-40,0))),bool_or(unfinished)
 FROM cumul WHERE workday>=m GROUP BY employee
$$;
-- Submitted reports are immutable snapshots. Attendance cannot change after sign-off.
CREATE OR REPLACE FUNCTION pay_guard() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE person text; m date;
BEGIN
 IF TG_TABLE_NAME='portal_removals' THEN
   IF NEW.area<>'attendance' THEN RETURN NEW; END IF;
   SELECT employee,date_trunc('month',started_at AT TIME ZONE 'Asia/Tokyo')::date INTO person,m
   FROM attendance WHERE employee||':'||extract(epoch FROM started_at)::text=NEW.record_key;
 ELSE
   person:=NEW.employee;
   m:=date_trunc('month',NEW.started_at AT TIME ZONE 'Asia/Tokyo')::date;
 END IF;
 PERFORM pg_advisory_xact_lock(840002);
 IF EXISTS(SELECT FROM pay_signatures WHERE employee=person AND period=m)
 OR EXISTS(SELECT FROM pay_reports r JOIN employees e ON e.department=r.department WHERE e.code=person AND r.period=m)
 THEN RAISE EXCEPTION 'Attendance already signed' USING ERRCODE='23505'; END IF;
 RETURN NEW;
END $$;
CREATE OR REPLACE TRIGGER pay_guard_hours BEFORE INSERT OR UPDATE ON attendance FOR EACH ROW
 WHEN (current_user='portal_app') EXECUTE FUNCTION pay_guard();
CREATE OR REPLACE TRIGGER pay_guard_removed BEFORE INSERT ON portal_removals FOR EACH ROW
 WHEN (NEW.area='attendance') EXECUTE FUNCTION pay_guard();
-- One calendar window per March and October. This also catches up after downtime.
CREATE OR REPLACE FUNCTION pay_publish() RETURNS void LANGUAGE plpgsql AS $$
DECLARE m date; k text; author_code text; today date:=(now() AT TIME ZONE 'America/New_York')::date;
BEGIN
 SELECT code INTO author_code FROM pay_people WHERE department='D06' ORDER BY negotiator DESC,code LIMIT 1;
 IF author_code IS NULL THEN RETURN; END IF;
 FOR m IN SELECT dt::date FROM generate_series(timestamp '2026-03-01',today::timestamp,interval '1 month') dt
    WHERE extract(month FROM dt) IN (3,10) LOOP
   k:='SALARY-'||to_char(m,'YYYY-MM');
   IF EXISTS(SELECT FROM salary_windows WHERE opens=m) THEN CONTINUE; END IF;
   INSERT INTO announcements(code,title,body,author)
   VALUES(k,'Salary review | '||to_char(m,'FMMonth YYYY'),
     'Annual salary discussions are open from '||to_char(m,'FMMonth 1')||' through '||to_char(m+14,'FMMonth DD, YYYY')||
     ' (US Eastern time). Use the request button below to notify HR. The negotiation takes place offline. Do not email compensation details.',author_code)
   ON CONFLICT DO NOTHING;
   INSERT INTO announcement_times VALUES(k,m::timestamp AT TIME ZONE 'America/New_York') ON CONFLICT DO NOTHING;
   INSERT INTO salary_windows VALUES(k,m) ON CONFLICT DO NOTHING;
 END LOOP;
END $$;
GRANT SELECT ON pay_roles,pay_people,pay_shifts,pay_bonus TO portal_app;
GRANT SELECT,INSERT ON pay_rates,pay_signatures,pay_reports,pay_lines,salary_windows,salary_cases,salary_signatures,pay_mail TO portal_app;
GRANT UPDATE(final_by,final_at) ON pay_signatures TO portal_app;
GRANT UPDATE(processed_by,processed_at) ON pay_lines TO portal_app;
GRANT UPDATE(outcome,proposed,recorded_by,recorded_at,stage,effective) ON salary_cases TO portal_app;
GRANT UPDATE(sent,attempts,retry_at) ON pay_mail TO portal_app;

CREATE OR REPLACE FUNCTION pay_review(m date)
RETURNS TABLE(employee text,name text,department text,team text,days int,hours numeric,overtime numeric,
 unfinished boolean,first_by text,final_by text,needed text,submitted boolean)
LANGUAGE sql STABLE AS $$
 SELECT p.code,p.name,p.department,p.team,s.days,round(s.hours,2),round(s.overtime,2),s.unfinished,
 a.first_by,a.final_by,
 CASE WHEN a.final_by IS NOT NULL THEN 'done' WHEN p.head THEN 'president'
 WHEN p.manager OR a.first_by IS NOT NULL THEN 'head' ELSE 'manager' END,r.period IS NOT NULL
 FROM pay_summary(m) s JOIN pay_people p ON p.code=s.employee
 LEFT JOIN pay_signatures a ON a.employee=p.code AND a.period=m AND a.department=p.department
 LEFT JOIN pay_reports r ON r.department=p.department AND r.period=m
$$;
CREATE OR REPLACE FUNCTION pay_approve(who text,m date,targets text[]) RETURNS void LANGUAGE plpgsql AS $$
DECLARE a pay_people; r record; n int:=0;
BEGIN
 PERFORM pg_advisory_xact_lock(840002);
 SELECT * INTO a FROM pay_people WHERE code=who;
 IF m+interval '1 month -1 day'>(now() AT TIME ZONE 'Asia/Tokyo')::date OR extract(day FROM m)<>1
 THEN RAISE EXCEPTION 'Not month end' USING ERRCODE='23514'; END IF;
 FOR r IN SELECT * FROM pay_review(m) WHERE employee=ANY(targets) AND employee<>who AND NOT unfinished AND NOT submitted
 AND ((needed='president' AND a.president) OR (department=a.department AND
 ((needed='manager' AND a.manager) OR (needed='head' AND a.head)))) LOOP
   IF r.needed='manager' THEN
    INSERT INTO pay_signatures(employee,period,department,first_by,first_at) VALUES(r.employee,m,r.department,who,now());
   ELSE
    INSERT INTO pay_signatures(employee,period,department,final_by,final_at) VALUES(r.employee,m,r.department,who,now())
    ON CONFLICT(employee,period) DO UPDATE SET final_by=who,final_at=now()
      WHERE pay_signatures.department=r.department AND pay_signatures.final_by IS NULL;
    IF NOT FOUND THEN RAISE EXCEPTION 'Changed' USING ERRCODE='23505'; END IF;
   END IF;
   n:=n+1;
 END LOOP;
 IF n=0 OR n<>cardinality(targets) THEN RAISE EXCEPTION 'Invalid approval' USING ERRCODE='23505'; END IF;
END $$;

CREATE OR REPLACE FUNCTION pay_submit(who text,m date) RETURNS void LANGUAGE plpgsql AS $$
DECLARE d text;
BEGIN
 PERFORM pg_advisory_xact_lock(840002);
 SELECT department INTO d FROM pay_people WHERE code=who AND head;
 IF d IS NULL OR extract(day FROM m)<>1 OR m+interval '1 month -1 day'>(now() AT TIME ZONE 'Asia/Tokyo')::date
 OR EXISTS(SELECT FROM pay_review(m) WHERE department=d AND (final_by IS NULL OR unfinished))
 THEN RAISE EXCEPTION 'Incomplete' USING ERRCODE='23514'; END IF;
 INSERT INTO pay_reports(department,period,submitted_by) VALUES(d,m,who);
 INSERT INTO pay_lines(period,department,employee,name,days,hours,overtime,annual,base,premium,bonus)
 SELECT m,d,r.employee,r.name,r.days,r.hours,r.overtime,s.annual,round(s.annual/12,2),
 round(s.annual*r.overtime*1.5/2080,2),coalesce(b.amount,0)
 FROM pay_review(m) r LEFT JOIN LATERAL (SELECT annual FROM pay_rates WHERE employee=r.employee
 AND effective<=m ORDER BY effective DESC LIMIT 1) s ON true
 LEFT JOIN pay_bonus b ON b.employee=r.employee AND b.period=m WHERE r.department=d;
 IF NOT FOUND THEN RAISE EXCEPTION 'Empty' USING ERRCODE='23514'; END IF;
EXCEPTION WHEN not_null_violation THEN RAISE EXCEPTION 'Missing salary' USING ERRCODE='23514';
END $$;

CREATE OR REPLACE FUNCTION pay_step(who text) RETURNS int LANGUAGE sql STABLE AS $$
 SELECT CASE WHEN department='D08' AND lead THEN 1 WHEN department='D06' AND negotiator THEN 2
 WHEN department='D08' AND head THEN 3 WHEN president THEN 4 ELSE 0 END FROM pay_people WHERE code=who
$$;
CREATE OR REPLACE FUNCTION pay_decide(who text,ids uuid[],expected int) RETURNS void LANGUAGE plpgsql AS $$
DECLARE c salary_cases; n int:=0; starts date:=(date_trunc('month',now() AT TIME ZONE 'America/New_York')+interval '1 month')::date;
BEGIN
 PERFORM pg_advisory_xact_lock(840002);
 IF expected NOT BETWEEN 1 AND 4 OR pay_step(who) IS DISTINCT FROM expected THEN
 RAISE EXCEPTION 'Invalid step' USING ERRCODE='23514'; END IF;
 FOR c IN SELECT * FROM salary_cases WHERE id=ANY(ids) AND stage=expected AND employee<>who FOR UPDATE LOOP
   INSERT INTO salary_signatures(case_id,step,actor) VALUES(c.id,expected,who);
   IF expected=4 AND c.outcome='agreed' THEN
     INSERT INTO pay_rates VALUES(c.employee,starts,c.proposed);
     UPDATE salary_cases SET effective=starts WHERE id=c.id;
   END IF;
   UPDATE salary_cases SET stage=stage+1 WHERE id=c.id;
   n:=n+1;
 END LOOP;
 IF n=0 OR n<>cardinality(ids) THEN RAISE EXCEPTION 'Stale' USING ERRCODE='23505'; END IF;
END $$;
