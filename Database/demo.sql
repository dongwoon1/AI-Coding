-- Run only in the isolated demo cluster, in one transaction.
DO $demo$
DECLARE
    today date := (now() AT TIME ZONE 'Asia/Tokyo')::date;
    month_start date := date_trunc('month',today)::date;
BEGIN
    IF current_database() <> 'company_portal' OR inet_server_port() IS DISTINCT FROM 55433 THEN
        RAISE EXCEPTION 'Demo data requires the local demo cluster';
    END IF;
    -- Do not reset any edits or recreate dated records on subsequent launches.
    IF EXISTS (SELECT FROM announcements WHERE code='DEMO01') THEN RETURN; END IF;

    INSERT INTO departments VALUES ('D03','Quality Lab'),('D04','Logistics'),('D05','Purchasing'),('D06','People Operations');
    INSERT INTO employees
    SELECT 'EMP'||n, 'Demo Staff '||lpad(n::text,2,'0'), 'D0'||(1+(n-1)%6)
    FROM generate_series(1,18) n;
    INSERT INTO partners VALUES
      ('PX01','Orbit Forge Demo'),('PX02','Amber Rail Demo'),('PX03','Quartz Works Demo'),
      ('PX04','Blue Crane Demo'),('PX05','Atlas Alloy Demo'),('PX06','Copper Hill Demo'),
      ('PX07','Harbor Tools Demo'),('PX08','Lunar Mill Demo');
    INSERT INTO items VALUES
      ('M1','Cold rolled coil','kg'),('M2','Stainless sheet','kg'),('M3','Steel bar','kg'),
      ('M4','Seamless pipe','m'),('M5','Zinc ingot','kg'),('M6','Steel billet','kg'),
      ('M7','Welding wire','kg'),('M8','Protective sleeve','pcs');
    INSERT INTO warehouses VALUES ('WX1','North Yard'),('WX2','Assembly Hall'),('WX3','Shipping Dock');
    INSERT INTO inventory
    SELECT 'WX'||w,'M'||n,250*w+75*n FROM generate_series(1,3) w CROSS JOIN generate_series(1,8) n;

    -- Three months of sales and purchases. Current-month orders never start in the future.
    INSERT INTO orders
    SELECT 'ORD'||n, CASE WHEN n%2=1 THEN 'sale' ELSE 'purchase' END,
       'PX0'||(1+(n-1)%8), CASE WHEN n<=24 THEN month_start+((n-1)%(today-month_start+1))
       ELSE month_start-(n-24) END,'EMP'||(1+(n-1)%18)
    FROM generate_series(1,72) n;
    INSERT INTO order_lines
    SELECT 'ORD'||n,1,'M'||(1+((n-1)/2)%4+4*((n+1)%2)),100+n*5,45+n*3
    FROM generate_series(1,72) n;
    INSERT INTO order_lines
    SELECT 'ORD'||n,2,'M8',10+n,95 FROM generate_series(4,72,4) n;
    INSERT INTO production_jobs
    SELECT 'JOB'||n,order_code,1,item,quantity,today+ n-11
    FROM generate_series(1,16) n JOIN order_lines ON order_code='ORD'||(2*n-1) AND line_no=1;
    INSERT INTO inspections(job,heat,verdict,note,inspector)
    SELECT 'JOB'||n,'HEAT-'||(1000+n),CASE WHEN n>8 THEN 'hold' ELSE 'pass' END,
       CASE WHEN n>8 THEN 'Verify surface finish before release.' ELSE 'Dimensions within tolerance.' END,'EMP3'
    FROM generate_series(1,11) n;

    -- Post finished goods followed by full or partial shipments and receipts.
    FOR i IN 1..24 LOOP
      IF i%2=0 OR i<=15 THEN
        IF i%2=1 THEN
          WITH moved AS (
            UPDATE inventory v SET quantity=v.quantity+l.quantity FROM order_lines l
            WHERE l.order_code='ORD'||i AND l.line_no=1 AND v.item=l.item AND v.warehouse='WX1'
            RETURNING v.item,l.quantity,v.quantity AS balance
          )
          INSERT INTO stock_movements(id,warehouse,item,delta,balance,reason,employee,job)
          SELECT gen_random_uuid(),'WX1',item,quantity,balance,'Production receipt','EMP2','JOB'||((i+1)/2) FROM moved;
        END IF;
        WITH moved AS (
          UPDATE inventory v SET quantity=v.quantity+l.quantity*(CASE WHEN i%2=0 THEN 1 ELSE -1 END)
              *(CASE WHEN i%4 IN (0,1) THEN 1 ELSE 0.5 END)
          FROM order_lines l WHERE l.order_code='ORD'||i AND l.line_no=1 AND v.item=l.item AND v.warehouse='WX1'
          RETURNING v.item,l.quantity,v.quantity AS balance
        )
        INSERT INTO stock_movements(id,warehouse,item,delta,balance,reason,employee,order_code,line_no)
        SELECT gen_random_uuid(),'WX1',item,quantity*(CASE WHEN i%2=0 THEN 1 ELSE -1 END)
            *(CASE WHEN i%4 IN (0,1) THEN 1 ELSE 0.5 END),balance,
            CASE WHEN i%2=0 THEN 'Supplier receipt' ELSE 'Customer shipment' END,'EMP4','ORD'||i,1 FROM moved;
      END IF;
    END LOOP;

    INSERT INTO attendance
    SELECT 'EMP'||n, (today-d+time '09:00') AT TIME ZONE 'Asia/Tokyo',
      (today-d+time '18:00') AT TIME ZONE 'Asia/Tokyo'
    FROM generate_series(1,18) n CROSS JOIN generate_series(1,21) d
    WHERE extract(isodow FROM today-d)<=5;
    INSERT INTO leave_requests(id,employee,category,starts,ends,note)
    SELECT gen_random_uuid(),'EMP'||n,CASE WHEN n%2=0 THEN 'paid' ELSE 'special' END,
      today+n,today+n+1,'Demo leave request' FROM generate_series(1,6) n;
    INSERT INTO announcements VALUES
      ('DEMO01','Quarterly stock count','Check bin labels in the North Yard and record any discrepancies before the count.','EMP4'),
      ('DEMO02','Quality review','Three batches are on hold. Check the inspection notes before scheduling production receipts.','EMP3'),
      ('DEMO03','Supplier deliveries','Use the Assembly Hall entrance for morning deliveries. Confirm quantities against purchase orders.','EMP5'),
      ('DEMO04','Leave calendar','Submit upcoming leave requests early so team leads can arrange coverage.','EMP6'),
      ('DEMO05','Demo workspace','All records here are fictional. Please use sample information only.','E01');
END
$demo$;
