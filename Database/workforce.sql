-- One-time local sample upgrade, invoked under psql -1 after runtime.sql.
SET LOCAL TIME ZONE 'Asia/Tokyo';
DO $$
BEGIN
 IF current_database()<>'company_portal' OR inet_server_port() NOT IN (55432,55433)
    OR inet_server_addr() IS DISTINCT FROM '127.0.0.1'::inet THEN
   RAISE EXCEPTION 'Local company portal required';
 END IF;
END $$;
SELECT pg_advisory_xact_lock(45202619);
CREATE TABLE IF NOT EXISTS local_seed_versions(version text PRIMARY KEY, applied_at timestamptz DEFAULT now());
SELECT NOT EXISTS (SELECT FROM local_seed_versions WHERE version='workforce-2026') AS install_workforce \gset
\if :install_workforce
-- Non-staff actor for audit references. A department remains mandatory for all staff.
ALTER TABLE employees ALTER COLUMN department DROP NOT NULL;
ALTER TABLE employees ADD CONSTRAINT employee_department_required CHECK ((code='SYSADMIN')=(department IS NULL));
INSERT INTO employees VALUES ('SYSADMIN','System Administrator',NULL);
INSERT INTO accounts VALUES ('admin01','SYSADMIN',false);
DO $$
BEGIN
 IF EXISTS (SELECT FROM accounts a JOIN credentials c USING(login)
   WHERE login='demo01' AND employee='E01' AND enabled AND is_admin) THEN
    UPDATE accounts SET enabled=(login='admin01') WHERE login IN ('demo01','admin01');
    UPDATE credentials SET login='admin01',version=gen_random_uuid() WHERE login='demo01';
    INSERT INTO account_events(login,action,actor) VALUES ('admin01','provisioned','admin01'),('demo01','disabled','admin01');
 END IF;
END $$;

CREATE TEMP TABLE roster(n integer PRIMARY KEY,code text UNIQUE,origin text,name text UNIQUE,dept text) ON COMMIT DROP;
INSERT INTO roster VALUES
(1,'E01','GB','Oliver Whitcombe','D01'),
(2,'E02','US','Miles Parker','D02'),
(3,'EMP1','US','Brooke Simmons','D01'),
(4,'EMP2','KR','Han Yejin','D02'),
(5,'EMP3','US','Sophie Marshall','D03'),
(6,'EMP4','DE','Lukas Reinhardt','D04'),
(7,'EMP5','US','Hazel Dawson','D05'),
(8,'EMP6','US','Spencer Ross','D06'),
(9,'EMP7','US','Elena Hayes','D02'),
(10,'EMP8','US','Mason Cooper','D05'),
(11,'EMP9','KR','Park Jihoon','D09'),
(12,'EMP10','US','Brandon Mason','D01'),
(13,'EMP11','AU','Darcy Calloway','D03'),
(14,'EMP12','US','Colin Matthews','D07'),
(15,'EMP13','US','Alana Bishop','D11'),
(16,'EMP14','US','Jordan Price','D02'),
(17,'EMP15','US','Vanessa Torres','D05'),
(18,'EMP16','KR','Choi Minseo','D09'),
(19,'EMP17','US','Claire Reynolds','D01'),
(20,'EMP18','AU','Matilda Keane','D03'),
(21,'EMP19','US','Audrey Bell','D06'),
(22,'EMP20','US','Dean Franklin','D11'),
(23,'EMP21','US','Naomi Ellis','D02'),
(24,'EMP22','US','Tyler Bryant','D04'),
(25,'EMP23','JP','Fujimoto Aoi','D08'),
(26,'EMP24','US','Lucas Ford','D01'),
(27,'EMP25','AU','Lachlan Burke','D03'),
(28,'EMP26','US','Marcus Reed','D06'),
(29,'EMP27','US','Ellie Jenkins','D10'),
(30,'EMP28','US','Caleb Turner','D02'),
(31,'EMP29','US','Sydney Grant','D04'),
(32,'EMP30','JP','Nakamura Souta','D08'),
(33,'EMP31','US','Paige Wallace','D01'),
(34,'EMP32','GB','Beatrice Alden','D02'),
(35,'EMP33','US','Aubrey Jensen','D05'),
(36,'EMP34','US','Bryce Hamilton','D09'),
(37,'EMP35','US','Avery Mitchell','D02'),
(38,'EMP36','US','Wyatt Powell','D04'),
(39,'EMP37','JP','Takahashi Hanako','D07'),
(40,'EMP38','US','Cameron Wells','D12'),
(41,'EMP39','GB','Oscar Henshaw','D02'),
(42,'EMP40','US','Logan Harris','D05'),
(43,'EMP41','US','Kendall Murphy','D09'),
(44,'EMP42','US','Ethan Brooks','D01'),
(45,'EMP43','US','Nora Chandler','D04'),
(46,'EMP44','CN','Chen Haoran','D07'),
(47,'EMP45','US','Stella Daniels','D12'),
(48,'EMP46','GB','Florence Mercer','D02'),
(49,'EMP47','US','Zoe Fletcher','D05'),
(50,'EMP48','US','Jackson Reed','D09'),
(51,'EMP49','US','Maya Collins','D01'),
(52,'EMP50','US','Carson Vaughn','D03'),
(53,'EMP51','CN','Wang Yutong','D07'),
(54,'EMP52','US','Adrian Miller','D11'),
(55,'EMP53','GB','Alfie Langford','D02'),
(56,'EMP54','US','Gavin Morgan','D05'),
(57,'EMP55','US','Rachel Cruz','D08'),
(58,'EMP56','IN','Meera Pillai','D01'),
(59,'EMP57','US','Madison Russell','D03'),
(60,'EMP58','Arab','Samir Al Nouri','D06'),
(61,'EMP59','US','Chloe Bennett','D10'),
(62,'EMP60','GB','Isla Redmond','D02'),
(63,'EMP61','US','Riley Adams','D04'),
(64,'EMP62','US','Wesley Gray','D08'),
(65,'EMP63','IN','Vikram Desai','D01'),
(66,'EMP64','US','Dylan Monroe','D03'),
(67,'EMP65','FR','Julien Garnier','D06'),
(68,'EMP66','US','Noah Blake','D10'),
(69,'EMP67','GB','Arthur Fenwick','D02'),
(70,'EMP68','US','Isaiah Coleman','D04'),
(71,'EMP69','US','Hailey Summers','D08'),
(72,'EMP70','IN','Neha Joshi','D01'),
(73,'EMP71','US','Tessa Bryant','D02'),
(74,'EMP72','FR','Camille Morel','D05'),
(75,'EMP73','US','Faith Henderson','D09'),
(76,'EMP74','GB','Imogen Hartley','D02'),
(77,'EMP75','US','Brianna Foster','D04'),
(78,'EMP76','US','Isaac Nelson','D07'),
(79,'EMP77','IN','Arjun Nair','D12'),
(80,'EMP78','US','Emmett Fisher','D02'),
(81,'EMP79','DE','Clara Neumann','D05'),
(82,'EMP80','US','Everett Stone','D09'),
(83,'EMP81','GB','George Bennett','D01'),
(84,'EMP82','US','Carter Lewis','D04'),
(85,'EMP83','US','Jasmine Morris','D07'),
(86,'EMP84','IN','Kavya Rao','D11'),
(87,'EMP85','US','Grace Preston','D02'),
(88,'EMP86','DE','Felix Bergmann','D05'),
(89,'EMP87','US','Leah Gardner','D09'),
(90,'EMP88','GB','Freya Cartwright','D01'),
(91,'EMP89','US','Harper Sutton','D03'),
(92,'EMP90','US','Mitchell Lane','D06'),
(93,'EMP91','IN','Rohan Mehta','D11'),
(94,'EMP92','US','Hudson Cole','D02'),
(95,'EMP93','DE','Leonie Hartmann','D05'),
(96,'EMP94','US','Nolan Sanders','D08'),
(97,'EMP95','GB','Harry Ellison','D01'),
(98,'EMP96','US','Owen Lawson','D03'),
(99,'EMP97','US','Emery Douglas','D06'),
(100,'EMP98','IN','Ananya Iyer','D10'),
(101,'EMP99','US','Violet Peters','D02'),
(102,'EMP100','DE','Moritz Keller','D04'),
(103,'EMP101','US','Elise Bowman','D08'),
(104,'EMP102','GB','Amelia Pritchard','D01'),
(105,'EMP103','US','Lila Warren','D02'),
(106,'EMP104','US','Hunter Porter','D06'),
(107,'EMP105','IN','Aarav Kulkarni','D10'),
(108,'EMP106','US','Jayden Griffin','D02'),
(109,'EMP107','DE','Johanna Weiss','D04'),
(110,'EMP108','US','Julian Carter','D07');
INSERT INTO departments VALUES
 ('D03','Quality Lab'),('D04','Logistics'),('D05','Purchasing'),('D06','People Operations'),
 ('D07','Information Technology'),('D08','Finance'),('D09','Engineering'),('D10','Customer Service'),
 ('D11','Maintenance'),('D12','Operations Planning') ON CONFLICT(code) DO NOTHING;
UPDATE departments SET name='Sales' WHERE code='D01' AND name='営業部';
UPDATE departments SET name='Manufacturing' WHERE code='D02' AND name='製造部';
UPDATE departments SET name='Human Resources' WHERE code='D06' AND name='People Operations';
UPDATE departments SET name='Procurement' WHERE code='D05' AND name='Purchasing';
-- Only replace original fixture identities, never an edited employee.
INSERT INTO employees AS e SELECT code,name,dept FROM roster
ON CONFLICT(code) DO UPDATE SET name=excluded.name,department=excluded.department
 WHERE (e.code,e.name) IN (('E01','サンプル 太郎'),('E02','サンプル 花子'))
 OR (e.code ~ '^EMP([1-9]|1[0-8])$' AND e.name='Demo Staff '||lpad(substr(e.code,4),2,'0'));
DO $$
BEGIN
 IF (SELECT count(*) FROM employees JOIN roster USING(code,name))<>110 THEN
  RAISE EXCEPTION 'Staff code already in use. No changes applied.';
 END IF;
END $$;
INSERT INTO directory_history(kind,code,name,extra,profile,editor)
SELECT 'employees',r.code,r.name,r.dept,jsonb_build_object('email',lower(replace(r.name,' ','.'))||'@example.invalid',
 'position',CASE WHEN row_number() OVER(PARTITION BY r.dept ORDER BY r.n)=1 THEN 'Team Lead' ELSE
 (ARRAY['Account Executive','Production Technician','Quality Inspector','Logistics Coordinator','Buyer','HR Specialist',
 'Systems Engineer','Financial Analyst','Design Engineer','Service Advisor','Maintenance Technician','Planner'])[substr(r.dept,2)::int] END),'SYSADMIN'
FROM roster r;
-- Disabled accounts without credentials can be onboarded individually using temporary passwords.
INSERT INTO accounts(login,employee) SELECT 'staff'||lpad(n::text,3,'0'),code FROM roster WHERE n>2
ON CONFLICT(employee) DO NOTHING;

-- OPM 2026 observed dates, including July 3. No federal closures in April or August.
CREATE TEMP TABLE business_days ON COMMIT DROP AS
 SELECT day::date AS d FROM generate_series(date '2026-04-01',least(current_date,date '2026-12-31'),interval '1 day') day
 WHERE extract(isodow FROM day)<=5 AND day::date NOT IN ('2026-05-25','2026-06-19','2026-07-03','2026-09-07',
 '2026-10-12','2026-11-11','2026-11-26','2026-12-25');
-- Each person takes two or three non-overlapping breaks. Never cover a pre-existing punch.
WITH breaks AS (
 SELECT r.code,r.n,k,date '2026-04-06'+(k*10+(n*7+k*3)%9)*7+(n+k)%3 AS startday,
  1+(n*5+k)%3 AS span FROM roster r CROSS JOIN generate_series(0,2) k WHERE k<2 OR n%2=0
), valid AS (
 SELECT * FROM breaks b WHERE startday+span-1<current_date
 AND (SELECT count(*) FROM business_days WHERE d BETWEEN startday AND startday+span-1)=span
 AND NOT EXISTS(SELECT FROM attendance WHERE employee=b.code AND started_at::date BETWEEN startday AND startday+span-1)
 AND NOT EXISTS(SELECT FROM leave_requests WHERE employee=b.code AND starts<=startday+span-1 AND ends>=startday)
)
INSERT INTO leave_requests(id,employee,category,starts,ends,note,submitted,status,reviewer,review_note,reviewed)
SELECT gen_random_uuid(),code,CASE WHEN (n+k)%11=0 THEN 'special' ELSE 'paid' END,startday,startday+span-1,
 (ARRAY['Annual leave','Family visit','Personal time','Travel','Planned break'])[1+(n+k)%5],
 startday-12+time '09:30','approved','SYSADMIN','Coverage confirmed.',startday-10+time '14:00' FROM valid;
INSERT INTO leave_requests(id,employee,category,starts,ends,note,submitted,status,reviewer,review_note,reviewed)
SELECT gen_random_uuid(),code,'paid',date '2026-12-21'+n%3,date '2026-12-22'+n%3,'Winter break',
 date '2026-12-08'+time '10:00'+n*interval '12 minutes',s,
 CASE WHEN s='withdrawn' THEN code WHEN s='rejected' THEN 'SYSADMIN' END,
 CASE WHEN s='rejected' THEN 'Please arrange shift coverage first.' END,
 CASE WHEN s<>'pending' THEN date '2026-12-10'+time '13:00' END
FROM roster CROSS JOIN LATERAL (SELECT (ARRAY['pending','withdrawn','rejected'])[1+n%3] AS s) states WHERE n BETWEEN 25 AND 45;
CREATE INDEX IF NOT EXISTS leave_calendar_idx ON leave_requests(employee,starts,ends) WHERE status='approved';
INSERT INTO attendance(employee,started_at,ended_at)
SELECT code,d+time '08:45'+((n*31+extract(doy FROM d)::int*7)%26)*interval '1 minute',
 d+time '17:35'+((n*19+extract(doy FROM d)::int*13)%65)*interval '1 minute'
FROM roster r CROSS JOIN business_days
WHERE d+time '18:40'<=localtimestamp
AND NOT EXISTS(SELECT FROM attendance WHERE employee=r.code AND started_at>=d AND started_at<d+1)
AND NOT EXISTS(SELECT FROM leave_requests WHERE employee=r.code AND status='approved' AND d BETWEEN starts AND ends);
-- A shared customer and supplier directory with non-deliverable example addresses.
INSERT INTO partners
SELECT 'PX'||lpad(i::text,2,'0'),
 (ARRAY['Silver Creek','Redwood','Northstar','Westlake','Iron Ridge','Blue Mesa','Pioneer','Aspen','Cedar Bay','Pacific Crest'])[1+(i-1)%10]
 ||' '||(ARRAY['Metals','Fabrication','Industrial Supply','Rail Systems','Construction','Precision Works'])[1+(i-1)/10]
FROM generate_series(1,58) i
ON CONFLICT(code) DO UPDATE SET name=excluded.name WHERE partners.name IN
 ('Orbit Forge Demo','Amber Rail Demo','Quartz Works Demo','Blue Crane Demo','Atlas Alloy Demo','Copper Hill Demo','Harbor Tools Demo','Lunar Mill Demo');
UPDATE partners SET name='Bridgestone Yardworks' WHERE code='P01' AND name='サンプル建設';
UPDATE partners SET name='Maple Basin Resources' WHERE code='P02' AND name='サンプル資源';
INSERT INTO directory_history(kind,code,name,profile,editor)
SELECT 'partners',code,name,jsonb_build_object('type','both','email','office@'||lower(code)||'.example.invalid'),'SYSADMIN'
FROM partners WHERE code ~ '^PX[0-9]{2}$';
INSERT INTO warehouses SELECT 'WH'||n,loc FROM unnest(ARRAY['East Coil Yard','Alloy Store','Finishing Bay','Dispatch Center','West Reserve','Port Depot']) WITH ORDINALITY AS f(loc,n);
INSERT INTO items
SELECT 'MAT'||lpad(i::text,3,'0'),
 (ARRAY['Hot rolled sheet','Cold rolled plate','Round bar','Steel strip','Galvanized coil','Flat bar','Wire rod','Steel billet','Stainless tube','Tool steel'])[1+(i-1)%10]
 ||' '||(ARRAY['A','B','C','D','E','F'])[1+(i-1)/10]||'-'||(2+i%7),'kg' FROM generate_series(1,60) i;
INSERT INTO directory_history(kind,code,name,extra,profile,editor)
SELECT 'items',code,name,unit,jsonb_build_object('threshold','700','specification',(2+right(code,3)::int%7)||' mm'),'SYSADMIN'
FROM items WHERE code ~ '^MAT[0-9]{3}$';
INSERT INTO inventory SELECT 'WH'||w,'MAT'||lpad(i::text,3,'0'),400+(w*71+i*139)%1700
FROM generate_series(1,4) w CROSS JOIN generate_series(1,60) i;
-- Each pair represents an outbound sale and inbound purchase. Use matching owners and dates.
CREATE TEMP TABLE flows ON COMMIT DROP AS
WITH days AS (SELECT d,row_number() OVER(ORDER BY d DESC) k FROM business_days),
owners AS (SELECT code,dept,row_number() OVER(PARTITION BY dept ORDER BY code) pos,count(*) OVER(PARTITION BY dept) cnt FROM roster)
SELECT i,kind,CASE WHEN kind='sale' THEN 'SO26-' ELSE 'PO26-' END||lpad(i::text,3,'0') AS ref,
 'PX'||lpad((1+(i*17+CASE WHEN kind='sale' THEN 0 ELSE 9 END)%58)::text,2,'0') AS partner,
 d,code AS owner,'MAT'||lpad((1+(i-1)%60)::text,3,'0') AS item,
 (50+(i*23)%90) AS qty,'WH'||(1+(i/3)%4) AS wh
FROM generate_series(1,140) i CROSS JOIN (VALUES('sale'),('purchase')) k(kind)
JOIN owners ON dept=CASE WHEN kind='sale' THEN 'D01' ELSE 'D05' END AND pos=1+i%cnt
JOIN days ON days.k=1+(i-1)*(SELECT count(*)-1 FROM business_days)/140;
INSERT INTO orders SELECT ref,kind,partner,d,owner FROM flows;
INSERT INTO order_lines SELECT ref,1,item,qty,CASE WHEN kind='sale' THEN 220+i%52 ELSE 110+i%48 END FROM flows;
INSERT INTO production_jobs SELECT 'WO26-'||i,ref,1,item,qty,d+10 FROM flows WHERE kind='sale';
INSERT INTO inspections(job,heat,verdict,note,inspector,inspected_at)
SELECT 'WO26-'||i,'MELT-26-'||i,CASE WHEN i%9=0 THEN 'hold' ELSE 'pass' END,
 CASE WHEN i%9=0 THEN 'Repeat the thickness measurement.' ELSE 'Dimensions and finish verified.' END,'EMP3',d+time '13:00'
FROM flows WHERE kind='sale' AND i>12;
-- Compute balances in the same order as the visible stock ledger.
DO $$
DECLARE f record; amount numeric; after_qty numeric;
BEGIN
 FOR f IN SELECT * FROM flows WHERE i>12 AND i%9<>0 ORDER BY d,i,kind LOOP
   IF f.kind='sale' THEN
     UPDATE inventory SET quantity=quantity+f.qty WHERE warehouse=f.wh AND item=f.item RETURNING quantity INTO after_qty;
     INSERT INTO stock_movements(id,warehouse,item,delta,balance,reason,employee,job,posted_at)
     VALUES(gen_random_uuid(),f.wh,f.item,f.qty,after_qty,'Finished goods receipt','EMP2','WO26-'||f.i,f.d+time '14:00');
   END IF;
   amount:=CASE WHEN f.kind='sale' THEN -f.qty ELSE f.qty END;
   IF f.i%5=0 THEN amount:=amount/2; END IF;
   UPDATE inventory SET quantity=quantity+amount WHERE warehouse=f.wh AND item=f.item RETURNING quantity INTO after_qty;
   INSERT INTO stock_movements(id,warehouse,item,delta,balance,reason,employee,order_code,line_no,posted_at)
   VALUES(gen_random_uuid(),f.wh,f.item,amount,after_qty,CASE WHEN amount>0 THEN 'Supplier delivery' ELSE 'Customer dispatch' END,
     'EMP4',f.ref,1,f.d+CASE WHEN amount>0 THEN time '11:00' ELSE time '16:00' END);
 END LOOP;
END $$;
-- Fictional internal notices. Calendar: https://www.opm.gov/policy-data-oversight/pay-leave/federal-holidays/
-- Release dates: https://github.com/angular/angular/releases/tag/v22.0.0 and https://www.php.net/archive/2026.php
WITH bulletins(day,title,body,author) AS (VALUES
('04-01','April calendar | Spring inventory review','There are no US federal holidays in April. The warehouse team will count stock by aisle on April 17. Please finish open transfers before the count and flag differences for your shift lead.','EMP4'),
('05-04','May calendar | Memorial Day','US offices and receiving docks will close on Monday, May 25 for Memorial Day. Reserve freight slots by May 21. Regular deliveries resume Tuesday, May 26.','EMP6'),
('06-01','June calendar | Juneteenth','We will observe Juneteenth on Friday, June 19. Please move recurring customer calls to Thursday and share the coverage schedule with your team.','EMP6'),
('06-06','Portal update | Angular 22','Angular 22 was released on June 3. Our portal has moved to the new version.\n\nPlease refresh any tabs left open during the rollout. Check saved bookmarks, order filters and CSV downloads before your next shift. If a page looks different, send IT the screen name and browser version. Never include passwords, personal information or customer records in a screenshot.','EMP6'),
('07-01','July calendar | Independence Day observed','July 4 falls on Saturday this year. Our US sites will observe Independence Day on Friday, July 3. Dispatch will close at the end of the July 2 shift and reopen July 6.','EMP4'),
('08-03','August calendar | Planned maintenance','August has no US federal holiday. The maintenance team will service the finishing line on Saturday, August 15. Use the alternate staging area during the inspection.','EMP6'),
('09-01','September calendar | Labor Day','Monday, September 7 is Labor Day. Offices and shipping docks will be closed. Confirm Tuesday appointments with carriers before Friday afternoon.','EMP4'),
('10-01','October calendar | October 12 closure','Our US offices will observe the federal Columbus Day holiday on Monday, October 12. Please submit outstanding purchase approvals by October 9 to avoid a delay.','EMP6'),
('11-02','November calendar | Veterans Day and Thanksgiving','We will close on Wednesday, November 11 for Veterans Day and Thursday, November 26 for Thanksgiving. Friday, November 27 is a regular working day. File any additional leave requests in the portal.','EMP6'),
('11-19','Security notice | Check your PHP version','PHP published critical security updates on November 19. If you use PHP on a company computer, please check the version of your local command-line installation.\n\n1. Open PowerShell as a regular user. Type the following command and press Enter:\n\nphp -n -v\n\n2. Read the version number on the first line. Compare it with the security release notes at https://www.php.net/ or ask us to confirm it. This command checks only the PHP executable available in your shell. It does not verify web servers or other installations. If PowerShell cannot find PHP, do not install anything for this check.\n\n3. If the version is affected or you are unsure, click my name above, then click my email address. Include only the PHP version and the name of the affected application. Do not send credentials, configuration files, screenshots or full command output.\n\nHuman Resources will forward your report to IT for review and follow-up. Please do not modify shared systems yourself.','EMP6'),
('12-01','December calendar | Christmas and year-end close','US offices will close Friday, December 25 for Christmas. Normal operations resume Monday, December 28.\n\nSubmit final receiving documents by December 23. Finance will review unmatched receipts and outstanding purchase orders before the year-end close.','EMP6'),
('12-15','Year-end count | Warehouse handover','Before the last dispatch of the year, check each bin label against the inventory screen. Separate lots awaiting inspection from available stock.\n\nRecord discrepancies by warehouse, item and heat number. Do not adjust quantities until your shift lead confirms the recount.\n\nThe next shift should review unresolved items at handover and sign off on the final count.','EMP4')
), inserted AS (
 INSERT INTO announcements SELECT 'NEWS26-'||day,title,replace(body,'\n',chr(10)),
 author FROM bulletins RETURNING code
)
INSERT INTO announcement_times SELECT code,('2026-'||right(code,5))::date+time '09:00' FROM inserted;
INSERT INTO local_seed_versions(version) VALUES('workforce-2026');
\endif

-- US sample employer calendar. Enrollment and payroll cutoffs are fictional internal dates.
-- https://www.irs.gov/instructions/iw2w3
-- https://www.opm.gov/policy-data-oversight/pay-leave/federal-holidays/
-- https://www.dol.gov/agencies/ebsa/laws-and-regulations/laws/affordable-care-act/for-employers-and-advisers/summary-of-benefits
SELECT NOT EXISTS (SELECT FROM local_seed_versions WHERE version='us-benefits-2026') AS install_benefits \gset
\if :install_benefits
WITH notices(day,title,body) AS (VALUES
('01-02','January calendar | New year and payroll review','Welcome back after the January 1 holiday. US offices will also close Monday, January 19 for Martin Luther King Jr. Day.\n\nCheck the first pay statement of the year against your benefit elections. If a deduction appears incorrect, contact Payroll through the approved support channel. Do not email a copy of your pay statement.'),
('02-02','February calendar | Washington’s Birthday','Our offices and receiving docks will close Monday, February 16. Coordinate deliveries scheduled for the holiday with Logistics by February 12. The regular schedule resumes Tuesday, February 17.'),
('03-02','March calendar | Benefits and shift reminders','There are no US federal holidays in March. Check your local shift calendar and confirm meeting times with other offices before the second week of March.\n\nIf your household has recently changed, contact Benefits promptly to ask whether you qualify for a special enrollment period. Do not wait for the fall enrollment window.'),
('04-13','Health plan guide | Finding in-network care','Before scheduling non-emergency care, check your plan directory and confirm participation with the provider. For questions about coverage or expected costs, call the member services number on your insurance card. Do not post medical details on the portal.'),
('07-14','Midyear check | Retirement savings and beneficiaries','Review your 401(k) contribution settings and beneficiary designations in the plan provider’s secure account. Look at your most recent pay statement to confirm the deductions match your elections. Contact Benefits if you need access to the plan documents.'),
('09-22','Save the dates | 2027 benefits enrollment','Our annual enrollment window runs from Monday, October 26 through Monday, November 9 at 5 p.m. Eastern. This is our company schedule for coverage beginning January 1, 2027.\n\nBenefits will host an information session on October 20. Bring general questions about premiums, provider networks and dependent eligibility. For personal questions, book a private appointment.'),
('10-19','Compare your 2027 health plan options','The medical, dental and vision plan guides are available from Benefits. Use each medical plan’s Summary of Benefits and Coverage to compare deductibles, out-of-pocket limits and covered services. Review payroll contributions separately.\n\nCheck whether your preferred providers and prescriptions are covered next year. Please do not send health records or insurance numbers by email.'),
('10-26','Open enrollment is live | Medical, dental and vision','Eligible employees can now review their 2027 benefits. Sign in to the company benefits system, check your covered dependents, select or waive coverage and save the confirmation.\n\nThe company enrollment window closes November 9 at 5 p.m. Eastern. Review flexible spending account elections separately. New elections take effect January 1, 2027.'),
('11-05','Reminder | Benefits enrollment closes November 9','Please finish your elections by Monday at 5 p.m. Eastern. A saved draft is not a submitted election. Verify the confirmation number in the benefits system.\n\nIf the confirmation is missing or a dependent is not listed, contact Benefits before the deadline. Do not attach identification documents to a regular email.'),
('11-16','Benefits follow-up | Confirm your 2027 elections','Review your confirmation statement for the correct coverage tier and dependents. Report discrepancies to Benefits using the secure support channel. Keep a copy of the statement for your records.'),
('12-03','Health FSA | Check remaining funds and claim deadlines','Review the balance in your health flexible spending account. Check the plan documents for eligible expense dates, the claim submission deadline and any carryover or grace period. The deadline to incur an expense and the deadline to file a claim may differ.\n\nUse the plan administrator’s secure system for receipts. Human Resources does not need copies of your medical bills.'),
('12-07','Year-end payroll | Verify your W-2 mailing details','Please verify your legal name, mailing address and electronic delivery preferences in the secure payroll system by December 18. This is our internal review deadline.\n\nPayroll plans to make 2026 Forms W-2 available by February 1, 2027. If you move after December 18, contact Payroll for the secure update process. Never send your Social Security number or tax documents by email.'),
('12-11','Holiday schedule | Christmas and New Year’s Day','US offices and receiving docks will close Friday, December 25 and Friday, January 1. December 24 and December 31 are regular business days for our sites. Operations resume Monday, December 28 and Monday, January 4 respectively.\n\nCoordinate shift coverage before requesting extra time off. Confirm carrier pickup times directly with Logistics.'),
('12-18','Final payroll cycle | Timecards and January benefits','Submit time corrections and approved leave by noon Eastern on December 23 for the holiday payroll review. Managers should confirm outstanding changes with Payroll by 3 p.m. that day. Report later corrections through the normal process.\n\nNew benefit elections start January 1. Check the carrier portal for your digital member card and compare January deductions with your enrollment confirmation.')
), inserted AS (
 INSERT INTO announcements SELECT 'US26-'||day,title,replace(body,'\n',chr(10)),'EMP6' FROM notices RETURNING code
)
INSERT INTO announcement_times SELECT code,('2026-'||right(code,5))::date+time '10:00' FROM inserted;
INSERT INTO local_seed_versions(version) VALUES('us-benefits-2026');
\endif
