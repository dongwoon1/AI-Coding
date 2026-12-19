-- Run as portal_owner. Every fixture and mutation is rolled back.
BEGIN;
INSERT INTO departments VALUES ('PT','Payroll fixture'),('D06','Payroll HR fixture'),('D08','Payroll finance fixture') ON CONFLICT DO NOTHING;
INSERT INTO employees VALUES ('PT1','Staff','PT'),('PT2','Manager','PT'),('PT3','Head','PT'),('PT4','President','D06'),
 ('PT5','Finance lead','D08'),('PT6','HR negotiator','D06'),('PT7','Finance head','D08');
INSERT INTO pay_roles VALUES ('PT2','PT','manager'),('PT3','PT','head'),('PT4','D06','president'),
 ('PT5','D08','lead'),('PT6','D06','negotiator'),('PT7','D08','head');
INSERT INTO pay_rates SELECT code,'2024-01-01',104000 FROM employees WHERE department='PT';
INSERT INTO pay_bonus VALUES ('PT1','2024-02-01',100);
-- Jan 29 to Feb 2 is one workweek. All five overtime hours belong to February.
INSERT INTO attendance SELECT code,ts,ts+interval '9 hours' FROM employees CROSS JOIN
 generate_series(timestamptz '2024-01-29 09:00+09',timestamptz '2024-02-02 09:00+09',interval '1 day') ts WHERE department='PT';
INSERT INTO announcements VALUES('PT-W','Review','Fixture','PT6');
INSERT INTO salary_windows VALUES('PT-W','2024-03-01');
INSERT INTO salary_cases(employee,notice,outcome,proposed,stage) VALUES
 ('PT1','PT-W','agreed',120000,1),('PT2','PT-W','failed',null,1);
SET LOCAL ROLE portal_app;
DO $$
DECLARE keys uuid[]; m date:='2024-02-01';
BEGIN
 SELECT array_agg(id) INTO keys FROM salary_cases WHERE notice='PT-W';
 BEGIN PERFORM pay_decide('PT4',keys,4); RAISE EXCEPTION 'Skipped stage';
 EXCEPTION WHEN unique_violation THEN NULL; END;
 PERFORM pay_decide('PT5',keys,1);
 PERFORM pay_decide('PT6',keys,2);
 PERFORM pay_decide('PT7',keys,3);
 PERFORM pay_decide('PT4',keys,4);
 IF (SELECT count(*) FROM salary_cases WHERE id=ANY(keys) AND effective IS NOT NULL)<>1
 OR NOT EXISTS(SELECT FROM pay_rates WHERE employee='PT1' AND annual=120000)
 THEN RAISE EXCEPTION 'Incorrect rates'; END IF;
 BEGIN PERFORM pay_submit('PT3',m); RAISE EXCEPTION 'Premature report';
 EXCEPTION WHEN check_violation THEN NULL; END;
 BEGIN PERFORM pay_approve('PT3',m,ARRAY['PT1']); RAISE EXCEPTION 'Bypassed manager';
 EXCEPTION WHEN unique_violation THEN NULL; END;
 BEGIN PERFORM pay_approve('PT7',m,ARRAY['PT2']); RAISE EXCEPTION 'Cross department';
 EXCEPTION WHEN unique_violation THEN NULL; END;
 PERFORM pay_approve('PT2',m,ARRAY['PT1']);
 PERFORM pay_approve('PT3',m,ARRAY['PT1','PT2']);
 PERFORM pay_approve('PT4',m,ARRAY['PT3']);
 PERFORM pay_submit('PT3',m);
 IF NOT EXISTS(SELECT FROM pay_lines WHERE period=m AND employee='PT1' AND days=2 AND hours=18 AND overtime=5
 AND premium=375 AND gross=9141.67) THEN RAISE EXCEPTION 'Incorrect pay'; END IF;
 BEGIN INSERT INTO attendance VALUES('PT1','2024-02-10 09:00+09','2024-02-10 17:00+09');
 RAISE EXCEPTION 'Modified signed hours'; EXCEPTION WHEN unique_violation THEN NULL; END;
END $$;
ROLLBACK;
