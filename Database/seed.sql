-- Keep existing records on subsequent runs.
INSERT INTO modules VALUES
(1,'営業', '受発注管理', '注文と受注の進捗を確認'),
(2,'営業', '取引先管理', '顧客と仕入先の情報を管理'),
(3,'生産', '製造管理', '製造計画と工程を確認'),
(4,'生産', '調達管理', '原材料の調達状況を確認'),
(5,'生産', '物品管理', '資材と備品の在庫を管理'),
(6,'人事', '社員管理', '社員の所属と連絡先を管理'),
(7,'人事', '勤怠管理', '出退勤と勤務時間を確認'),
(8,'システム', 'アカウント管理', '利用者と権限を管理')
ON CONFLICT (id) DO NOTHING;
INSERT INTO departments VALUES ('D01','営業部'),('D02','製造部') ON CONFLICT (code) DO NOTHING;
INSERT INTO employees VALUES ('E01','サンプル 太郎','D01'),('E02','サンプル 花子','D02') ON CONFLICT (code) DO NOTHING;
INSERT INTO accounts(login,employee) VALUES ('demo01','E01'),('demo02','E02') ON CONFLICT (login) DO NOTHING;
INSERT INTO attendance VALUES ('E01','2026-12-01 09:00+09','2026-12-01 18:00+09') ON CONFLICT DO NOTHING;
INSERT INTO partners VALUES ('P01','サンプル建設'),('P02','サンプル資源') ON CONFLICT (code) DO NOTHING;
INSERT INTO items VALUES ('I01','鋼板','kg'),('I02','鉄スクラップ','kg') ON CONFLICT (code) DO NOTHING;
INSERT INTO warehouses VALUES ('W01','第一倉庫') ON CONFLICT (code) DO NOTHING;
INSERT INTO inventory VALUES ('W01','I01',500),('W01','I02',800) ON CONFLICT DO NOTHING;
INSERT INTO orders VALUES ('S01','sale','P01','2026-12-01','E01'),('B01','purchase','P02','2026-12-02','E01') ON CONFLICT (code) DO NOTHING;
INSERT INTO order_lines VALUES ('S01',1,'I01',1000,120),('B01',1,'I02',2000,45) ON CONFLICT DO NOTHING;
INSERT INTO production_jobs VALUES ('J01','S01',1,'I01',500,'2026-12-15') ON CONFLICT (code) DO NOTHING;
INSERT INTO announcements (code,title,body,author)
VALUES ('N01','Welcome to Company Portal','The company portal is now live. Use the menu to access your work tools and check this page for company updates.','E01')
ON CONFLICT (code) DO UPDATE SET title=EXCLUDED.title, body=EXCLUDED.body
WHERE announcements.author='E01' AND announcements.title='ポータル開設'
  AND announcements.body='社内ポータルを開設しました。';
