SELECT NOT EXISTS(SELECT FROM local_seed_versions WHERE version='payroll-v1') AS seed_pay \gset
\if :seed_pay
WITH ranked AS (
 SELECT p.*,row_number() OVER(PARTITION BY department ORDER BY (login LIKE 'staff%') DESC,login) n
 FROM pay_people p JOIN accounts a ON a.employee=p.code WHERE login ~ '^(staff[0-9]+|demo0[12])$'
)
INSERT INTO pay_roles
 SELECT code,department,CASE WHEN n=1 THEN 'head' WHEN n=2 THEN 'manager'
 WHEN department='D06' THEN 'negotiator' WHEN department='D08' THEN 'lead' ELSE 'president' END
 FROM ranked WHERE n<=2 OR (n=3 AND department IN ('D06','D08','D12'))
 OR (n=4 AND department IN ('D06','D08')) ON CONFLICT DO NOTHING;
INSERT INTO pay_rates SELECT code,'2026-01-01',55000+1200*(row_number() OVER(ORDER BY code)%32)
 +CASE WHEN president THEN 120000 WHEN head THEN 60000 WHEN manager THEN 30000 ELSE 0 END FROM pay_people ON CONFLICT DO NOTHING;
INSERT INTO pay_bonus SELECT code,'2026-10-01',CASE WHEN head THEN 850 ELSE 400 END FROM pay_people
 WHERE head OR code LIKE '%2' ON CONFLICT DO NOTHING;
SELECT pay_publish();
DO $$
DECLARE a record; m date:='2026-10-01'; targets text[];
BEGIN
 IF current_date<'2026-11-01' OR NOT EXISTS(SELECT FROM pay_summary(m)) THEN RETURN; END IF;
 FOR a IN SELECT * FROM pay_people WHERE manager OR head OR president ORDER BY president,head LOOP
   SELECT array_agg(employee) INTO targets FROM pay_review(m) WHERE (needed='president' AND a.president)
     OR (department=a.department AND ((needed='head' AND a.head) OR (needed='manager' AND a.manager)));
   IF targets IS NOT NULL THEN PERFORM pay_approve(a.code,m,targets); END IF;
 END LOOP;
 FOR a IN SELECT * FROM pay_people WHERE head AND department IN (SELECT department FROM pay_review(m)) LOOP
   PERFORM pay_submit(a.code,m);
 END LOOP;
 INSERT INTO salary_cases(employee,notice,requested,outcome,proposed,recorded_by,recorded_at,stage)
 SELECT p.code,'SALARY-2026-10','2026-10-05',CASE WHEN p.code='EMP17' THEN 'failed' ELSE 'agreed' END,
 CASE WHEN p.code<>'EMP17' THEN r.annual+3500 END,'EMP26','2026-10-15',1
 FROM pay_people p JOIN pay_rates r ON p.code=r.employee WHERE p.code IN ('EMP17','EMP24','EMP31');
END $$;
INSERT INTO local_seed_versions(version) VALUES('payroll-v1');
\endif
