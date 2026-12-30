
const { chromium } = require('playwright');
const fs = require('node:fs');
const path = require('node:path');
const assert = require('node:assert/strict');
const root = process.env.DEMO_OUTPUT;
const base = 'http://127.0.0.1:5077';
const size = { width: 1440, height: 900 };
const scenes = [];
let browser, state, invoiceId, invoiceNo, currentPage;
const out = name => path.join(root, name);
const sleep = (page, ms=1600) => page.waitForTimeout(ms);
for (const dir of ['raw','diagnostics','final']) fs.mkdirSync(out(dir),{recursive:true});

async function safe(page,url) {
  const response = await page.goto(base + url, {waitUntil:'domcontentloaded'});
  assert(response && response.ok(), 'Page unavailable '+url+' '+response?.status());
  await page.locator('body').waitFor({state:'visible'});
  await page.waitForTimeout(400);
  const text = await page.locator('body').innerText();
  assert(!/Anwaar\s*Babjee|Anwar\s*Babjee|Bait\s*Batariyat|شركة انوار بابجي/i.test(text), 'Client branding detected');
  assert(!/Unable to sign in|Access denied|An unhandled exception|Internal Server Error/i.test(text), 'Unauthenticated or server error on '+url);
  assert(!page.url().includes('/Account/Login'),'Login required on '+url);
}
async function pause(page,ms=2200) { await sleep(page,ms); }
async function scene(index, title, action, essential=true) {
  const context = await browser.newContext({viewport:size, deviceScaleFactor:1, storageState:state, recordVideo:{dir:out('raw'), size}});
  const page = await context.newPage(); currentPage=page;
  const video=page.video();
  page.setDefaultTimeout(15000);
  let ok=false;
  try {
    await action(page);
    await pause(page,1500);
    const text=await page.locator('body').innerText();
    assert(!/Anwaar\s*Babjee|Anwar\s*Babjee|Bait\s*Batariyat|شركة انوار بابجي/i.test(text),'Client branding detected');
    await page.screenshot({path:out('diagnostics/'+index+'-verified.png')});
    state=await context.storageState(); ok=true;
  } catch(e) {
    console.log('SCENE '+index+' '+title+' did not complete: '+String(e.message).slice(0,700));
    try { await page.screenshot({path:out('diagnostics/'+index+'-failure.png')}); } catch {}
    if (essential) throw e;
  } finally {
    await context.close();
    if(ok){
      const file='scene-'+index+'.webm';
      await video.saveAs(out('raw/'+file));
      scenes.push({file,title});
      fs.writeFileSync(out('scenes.json'),JSON.stringify(scenes,null,2));
      console.log('RECORDED: '+title);
    }
    if(video) try { await video.delete(); } catch {}
  }
}

async function pickProduct(page,query, openButton) {
  await page.locator(openButton).click();
  await page.locator('#pos-product-search-dialog').waitFor({state:'visible'});
  await page.locator('#sale-catalog-grid [data-product-id]').first().waitFor();
  await pause(page,1600);
  await page.locator('#pos-product-query').fill(query);
  const card=page.locator('#sale-catalog-grid [data-product-id]').filter({hasText:query}).first();
  await card.waitFor({state:'visible'});
  await pause(page,1300);
  await card.click();
  await page.locator('#pos-product-search-dialog').waitFor({state:'hidden'});
}
async function branchSelection(page) {
  const select=page.locator('#dashboard-branch');
  if(await select.count()){
    const value=await select.locator('option').evaluateAll(a=>a.find(x=>Number(x.value)>0)?.value);
    if(value && await select.inputValue()!==value){
      await select.selectOption(value);
      await page.locator('.dashboard-branch-switch button[type=submit]').click();
      await page.waitForLoadState('domcontentloaded');
    }
  }
}
async function select2(page,select,term){
  const container=page.locator(select+' + span.select2 .select2-selection');
  await container.click();
  const search=page.locator('.select2-container--open .select2-search__field').last();
  await search.fill(term);
  const row=page.locator('.select2-results__option').filter({hasText:term}).first();
  await row.waitFor();
  await row.click();
}
(async()=>{
  browser=await chromium.launch({headless:true,args:['--no-sandbox']});
  try {
    const auth=await browser.newContext({viewport:size});
    const page=await auth.newPage();
    await page.goto(base+'/Account/Login');
    await page.locator('#UserName').fill('1000');
    await page.locator('#Password').fill(process.env.DEMO_PIN);
    await page.locator('.login-submit').click();
    await page.waitForURL(url=>!url.pathname.toLowerCase().includes('/account/login'),{timeout:20000});
    await page.locator('h1').first().waitFor();
    assert(!page.url().includes('/Account/Login'),'Demo login failed');
    await branchSelection(page);
    state=await auth.storageState();await auth.close();

    await scene(1,'Dashboard and battery catalogue',async page=>{
      await safe(page,'/');await pause(page,2200);
      await safe(page,'/Masters');await pause(page,1500);
      await safe(page,'/Products');
      await page.getByText('N70',{exact:true}).first().waitFor();await pause(page,2700);
    });

    await scene(2,'Opening stock and inventory control',async page=>{
      await safe(page,'/Inventory/OpeningStockBulk');
      const rows=page.locator('tr[data-opening-row][data-status=new]');
      assert(await rows.count()>=6,'Demo battery masters missing');
      for(let i=0;i<await rows.count();i++){
        const row=rows.nth(i);
        const qty=row.locator('[data-opening-qty]'),cost=row.locator('[data-opening-cost]');
        const value=await cost.getAttribute('placeholder');
        await qty.fill(String(10+i*2));
        if(value && /^\d+(\.\d+)?$/.test(value))await cost.fill(value);
        await sleep(page,190);
      }
      await page.locator('#opening-note').fill('Demo opening quantities');
      await page.locator('#opening-bulk-save').waitFor({state:'visible'});
      await pause(page,2000);
      const post=page.waitForResponse(r=>r.request().method()==='POST'&&r.url().includes('/Inventory/OpeningStockBulk'),{timeout:30000});
      await page.locator('#opening-bulk-save').click();
      const response=await post;assert(response.status()<400,'Opening stock submission failed');
      await page.waitForLoadState('domcontentloaded');await pause(page,1300);
      await safe(page,'/Inventory/OpeningStockBulk');
      assert(await page.locator('tr[data-opening-row][data-status=posted]').count()>=6,'Opening stock not posted');
      await pause(page,1600);
      await safe(page,'/Inventory');await pause(page,2700);
    });

    await scene(3,'POS sale with old battery exchange',async page=>{
      await safe(page,'/Sales/Create');
      if(await page.locator('#counter-setup-id').count()){
        const value=await page.locator('#counter-setup-id option').evaluateAll(a=>a.find(x=>x.value)?.value);
        await page.locator('#counter-setup-id').selectOption(value);
        await page.getByRole('button',{name:'Use counter',exact:true}).click();
        await page.waitForLoadState('domcontentloaded');
      }
      await page.locator('#sales-form').waitFor();
      await pause(page,2000);
      await pickProduct(page,'N70','#pos-open-product-search');
      await page.locator('#sale-lines [data-qty]').first().waitFor();
      await page.locator('#pos-exchange-enabled').check();
      await page.locator('#pos-exchange-brand').fill('VoltPro');
      await page.locator('#pos-exchange-model').fill('N70');
      await page.locator('#pos-exchange-rate').fill('4.000');
      await pause(page,1600);
      const cash=page.locator('#sale-payment-options [data-cash-method=true]');
      if(await cash.isVisible()) await cash.click();
      const total=await page.locator('#sale-total').inputValue();
      if(await page.locator('#counter-received').isVisible()) await page.locator('#counter-received').fill(total);
      await pause(page,1600);
      assert(Number(total)>0,'Invalid sale total');
      const save=page.locator('#sale-save');
      await save.waitFor({state:'visible'});
      const result=page.waitForResponse(r=>r.request().method()==='POST'&&new URL(r.url()).pathname.toLowerCase().endsWith('/sales/create'),{timeout:30000});
      await save.click();
      const response=await result;const data=await response.json();
      assert(response.ok() && data.id && data.invoiceUrl,'POS sale not confirmed: '+JSON.stringify(data.errors||[]));
      invoiceId=data.id;
      await pause(page,1600);
      await safe(page,new URL(data.invoiceUrl,base).pathname+new URL(data.invoiceUrl,base).search);
      const heading=await page.locator('.page-heading h1').first().innerText();
      invoiceNo=heading.replace(/^Sales invoice\s+/i,'').trim();
      assert(invoiceNo && /\d/.test(invoiceNo),'Invoice number missing: '+heading);
      console.log('Verified posted invoice '+invoiceNo);
      await pause(page,3500);
      fs.writeFileSync(out('final/verified-sale.json'),JSON.stringify({sampleData:true,invoiceNo,invoiceId,netPayable:total,source:'actual posted ERP transaction'},null,2));
    });

    await scene(4,'Old battery register and stock ledger',async page=>{
      await safe(page,'/OldBatteryReturns/Index?invoiceId='+invoiceId);
      await page.locator('.ob-invoice-link').filter({hasText:invoiceNo}).first().waitFor();
      await pause(page,3000);
      await safe(page,'/Inventory');await pause(page,2200);
      await safe(page,'/Inventory/Ledger');await pause(page,2000);
    });

    await scene(5,'Battery replacement workflow',async page=>{
      await safe(page,'/BatteryReplacement/Create');await page.locator('#replacement-form').waitFor();
      await select2(page,'#br-invoice',invoiceNo);
      await pause(page,1500);
      await pickProduct(page,'N100','#br-search');
      await page.locator('#br-lines tr').first().waitFor();
      const old=page.locator('#br-lines [data-field=OldProductId]').first();
      if(!(await old.inputValue())){
        const selector='#br-lines [data-field=OldProductId]';
        await select2(page,selector,'N70');
      }
      await page.locator('#br-lines [data-field=Reason]').first().selectOption('1');
      await page.locator('#br-note').fill('Demo battery replacement');
      await pause(page,2500);
      const response=page.waitForResponse(r=>r.request().method()==='POST'&&r.url().includes('/BatteryReplacement/Create'),{timeout:30000});
      await page.locator('.br-save').click();
      assert((await response).status()<400,'Replacement submission failed');
      await page.waitForLoadState('domcontentloaded'); await pause(page,1800);
      await safe(page,'/BatteryReplacement/Index');await pause(page,2500);
    },false);

    await scene(6,'Purchases, customer accounts and expenses',async page=>{
      await safe(page,'/Purchase/Direct');await pause(page,2000);
      await safe(page,'/Customers');await pause(page,2000);
      await safe(page,'/Expenses');await pause(page,2000);
    },false);

    await scene(7,'Sales reports and updated dashboard',async page=>{
      await safe(page,'/Sales');await page.getByText(invoiceNo,{exact:true}).first().waitFor();await pause(page,2200);
      await safe(page,'/Reports/SalesDetail?view=details');await pause(page,2700);
      await safe(page,'/');await pause(page,2800);
    });
    console.log('Actual screen recordings:',scenes.map(x=>x.title).join(' | '));
  } finally { await browser.close(); }
})().catch(e=>{console.error(String(e.message).slice(0,1000));process.exitCode=1});
