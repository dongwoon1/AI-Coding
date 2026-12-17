import {test,expect,Page} from '@playwright/test';
import {randomUUID} from 'node:crypto';

const password=process.env.PORTAL_TEST_PASSWORD;
if(!password) throw new Error('Run via Test-Portal.ps1 -Browser.');

async function login(page:Page,username='demo01'){
 await page.goto('/');
 await page.locator('input[formControlName="login"]').fill(username);
 await page.locator('input[formControlName="password"]').fill(password!);
 await page.getByRole('button',{name:'ログイン',exact:true}).click();
 await expect(page.getByRole('heading',{name:'業務メニュー'})).toBeVisible();
}
function field(page:Page,key:string){return page.locator('[formControlName="'+key+'"]');}
function button(page:Page,name:string){return page.getByRole('button',{name,exact:true});}
const code='X'+randomUUID().slice(0,8);

test('dashboard, working routes, responsive layout and logout',async({page},info)=>{
 const errors:string[]=[];
 page.on('pageerror',e=>errors.push(e.message));
 page.on('console',m=>{if(m.type()==='error')errors.push(m.text().slice(0,160));});
 await page.goto('/');
 await expect(button(page,'ログイン')).toBeVisible();
 await page.screenshot({path:info.outputPath('login.png')});
 await login(page);
 await expect(page.locator('.cards a')).toHaveCount(8);
 await expect(page.locator('.metrics a')).toHaveCount(4);
 await page.screenshot({path:info.outputPath('dashboard.png')});
 await page.locator('.metrics a').first().click();
 await expect(field(page,'status')).toHaveValue('open');
 await expect(page.locator('table')).toBeVisible();
 for(const route of ['partners','employees','departments','items','warehouses','orders','purchases','production','inventory','movements','attendance','accounts']){
   await page.goto('/'+route);
   await expect(page.locator('table').first()).toBeVisible();
   await expect(page.locator('[role="alert"]')).toHaveCount(0);
   await page.setViewportSize({width:390,height:844});
   expect(await page.evaluate(()=>document.documentElement.scrollWidth),route).toBeLessThanOrEqual(390);
 }
 await page.goto('/');
 await expect(page.locator('.cards a')).toHaveCount(8);
 await page.screenshot({path:info.outputPath('mobile.png'),fullPage:true});
 await button(page,'ログアウト').click();
 await expect(button(page,'ログイン')).toBeVisible();
 expect(errors).toEqual([]);
});

test('partner registration, order, production receipt and shipment',async({page})=>{
 page.on('dialog',dialog=>dialog.accept());
 await login(page);
 await page.locator('a[href="/partners"]').first().click();
 await button(page,'＋ 新規登録').click();
 await field(page,'code').fill(code);
 await field(page,'name').fill('試験取引先 '+code);
 await page.getByRole('textbox',{name:'担当者'}).fill('担当テスト');
 await page.getByRole('textbox',{name:'メールアドレス'}).fill(code+'@example.com');
 await button(page,'保存').click();
 await expect(page.locator('.success')).toContainText(code);
 await page.getByRole('searchbox').fill(code);
 await expect(page.locator('tbody>tr')).toHaveCount(1);
 await button(page,'詳細').click();
 await expect(page.locator('tbody')).toContainText(code+'@example.com');
 await page.getByText('変更履歴（最新30件）').click();
 await expect(page.locator('details')).toContainText('E01');
 await page.getByRole('link',{name:'受注履歴'}).click();
 await expect(page.locator('span.tag')).toContainText(code);
 await button(page,'＋ 受注登録').click();
 await field(page,'code').fill(code);
 await field(page,'partner').selectOption(code);
 await field(page,'item').selectOption('I01');
 await field(page,'quantity').fill('2');
 await field(page,'unitPrice').fill('45.5');
 await button(page,'登録する').click();
 await expect(page.locator('.success')).toContainText(code);
 await expect(page.locator('td.detail')).toContainText('91');
 await page.getByRole('link',{name:'製造指示',exact:true}).click();
 await expect(field(page,'order')).toHaveValue(code);
 await field(page,'code').fill('J'+code);
 await button(page,'登録する').click();
 const job=page.getByRole('row').filter({hasText:'J'+code});
 await job.getByRole('button',{name:'検査記録'}).click();
 await field(page,'heat').fill('H'+code);
 await field(page,'verdict').selectOption('hold');
 await field(page,'note').fill('寸法の再確認');
 await button(page,'検査結果を記録').click();
 await expect(page.locator('td')).not.toHaveCount(0);
 await expect(page.getByText('保留中',{exact:true})).toBeVisible();
 await field(page,'verdict').selectOption('pass');
 await field(page,'note').fill('再確認済み');
 await button(page,'検査結果を記録').click();
 await expect(page.locator('portal-inspection article')).toHaveCount(2);
 await button(page,'閉じる').click();
 await job.getByRole('button',{name:'完了・入庫'}).click();
 await field(page,'warehouse').selectOption('W01');
 await button(page,'在庫に反映').click();
 await expect(page.locator('.success')).toContainText('製造完了');
 await page.goto('/orders');
 await field(page,'q').fill(code);
 await button(page,'検索').click();
 await expect(page.locator('tbody>tr')).toHaveCount(1);
 await button(page,'明細').click();
 await button(page,'出荷').click();
 await field(page,'warehouse').selectOption('W01');
 await button(page,'在庫に反映').click();
 await expect(page.locator('td .tag')).toHaveText('完了');
 await page.goto('/movements');
 await page.getByRole('searchbox').fill(code);
 await button(page,'検索').click();
 await expect(page.locator('tbody>tr')).toHaveCount(2);
});

test('staff cannot administer users or submit business changes',async({page})=>{
 await login(page,'demo02');
 await expect(page.locator('.cards a')).toHaveCount(7);
 await page.goto('/accounts');
 await expect(page.getByRole('heading',{name:'自分のパスワードを変更'})).toBeVisible();
 await expect(page.locator('table')).toHaveCount(0);
 await page.goto('/partners');
 await expect(page.locator('table')).toBeVisible();
 await expect(button(page,'＋ 新規登録')).toHaveCount(0);
});
test('cancel an untouched purchase while retaining its details', async({page})=>{
 page.on('dialog',dialog=>dialog.accept());
 await login(page);
 await page.goto('/purchases');
 await button(page,'＋ 発注登録').click();
 await field(page,'code').fill('B'+code);
 await field(page,'partner').selectOption('P02');
 await field(page,'item').selectOption('I02');
 await field(page,'quantity').fill('10');
 await field(page,'unitPrice').fill('180');
 await button(page,'登録する').click();
 await button(page,'発注を取り消す').click();
 await page.getByRole('textbox',{name:'取消理由'}).fill('見積条件変更');
 await button(page,'取消を確定').click();
 await expect(page.locator('td.detail')).toContainText('見積条件変更');
 await expect(page.locator('td.detail')).toContainText('1,800');
 await expect(button(page,'入荷')).toHaveCount(0);
});
test('monthly totals, partner breakdown and downloadable CSV', async({page})=>{
 await login(page);
 await page.getByRole('link',{name:'月次レポート'}).click();
 await page.locator('input[type=month]').fill('2026-12');
 await button(page,'表示').click();
 await expect(page.locator('tbody tr')).toHaveCount(31);
 await button(page,'取引先別').click();
 await expect(page.locator('tbody')).toContainText('P01');
 const download=page.waitForEvent('download');
 await page.getByRole('link',{name:'CSVを保存'}).click();
 expect((await download).suggestedFilename()).toBe('partners-2026-12.csv');
 await page.setViewportSize({width:390,height:844});
 expect(await page.evaluate(()=>document.documentElement.scrollWidth)).toBeLessThanOrEqual(390);
});
test('an employee submits leave and an administrator returns it with a note',async({page,browser})=>{
 page.on('dialog',dialog=>dialog.accept());
 await login(page,'demo02');
 await page.goto('/attendance');
 await page.getByRole('link',{name:'休暇申請'}).click();
 await button(page,'＋ 新規申請').click();
 await field(page,'note').fill(code);
 await button(page,'申請する').click();
 await expect(page.locator('.success')).toContainText('申請しました');
 const manager=await browser.newPage({baseURL:'http://127.0.0.1:15184'});
 manager.on('dialog',dialog=>dialog.accept());
 await login(manager);
 await manager.goto('/leave');
 await button(manager,'承認一覧').click();
 await manager.locator('article').filter({hasText:code}).getByRole('button',{name:'内容を確認'}).click();
 await manager.getByRole('textbox',{name:/コメント/}).fill('日付をご確認ください');
 await button(manager,'差し戻す').click();
 await expect(manager.locator('.success')).toContainText('差戻し');
 await manager.close();
 await button(page,'更新').click();
 await expect(page.locator('article').filter({hasText:code})).toContainText('日付をご確認ください');
});
