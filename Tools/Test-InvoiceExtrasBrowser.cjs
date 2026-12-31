const {chromium}=require('playwright');
const assert=require('node:assert/strict');
const base='http://127.0.0.1:5077';
async function main(){
    const browser=await chromium.launch({headless:true,args:['--no-sandbox']});
    const p=await browser.newPage({viewport:{width:1440,height:900}});
    p.setDefaultTimeout(20000);
    try{
        await p.goto(base+'/Account/Login');
        await p.locator('#UserName').fill('1000');await p.locator('#Password').fill(process.env.TEST_PIN);
        await p.locator('.login-submit').click();await p.waitForURL(u=>!u.pathname.toLowerCase().includes('/account/login'));
        const branch=p.locator('#dashboard-branch');
        if(await branch.count()){
            const value=await branch.locator('option').evaluateAll(a=>a.find(x=>Number(x.value)>0)?.value);
            if(value&&await branch.inputValue()!==value){await branch.selectOption(value);await p.locator('.dashboard-branch-switch button[type=submit]').click();await p.waitForLoadState('domcontentloaded');}
        }
        assert((await p.goto(base+'/Sales/Create')).ok());
        if(await p.locator('#counter-setup-id').count()){
            const value=await p.locator('#counter-setup-id option').evaluateAll(a=>a.find(x=>x.value)?.value);
            await p.locator('#counter-setup-id').selectOption(value);await p.getByRole('button',{name:'Use counter',exact:true}).click();await p.waitForLoadState('domcontentloaded');
        }
        await p.locator('#pos-find-invoice').click();
        const dialog=p.locator('#pos-invoice-dialog');await dialog.waitFor();
        const row=dialog.locator('tr[data-invoice-extras="true"]').filter({hasText:process.env.TEST_INVOICE});
        // Search exact invoice; editor must stay in the existing popup.
        await p.locator('#pos-invoice-query').fill(process.env.TEST_INVOICE);
        await p.locator('#pos-invoice-search').click();await row.waitFor();
        assert(await row.locator('[data-history-battery]').isChecked());
        assert(await row.locator('[data-history-battery]').isDisabled(),'Persisted receipt must not silently be unchecked');
        assert(!(await row.locator('[data-history-battery-price]').isDisabled()),'Existing price must be editable');
        assert.equal(await row.locator('[data-history-battery-price]').inputValue(),'4.000');
        assert.equal(await row.locator('[data-history-battery-mode]').inputValue(),'0');
        await row.locator('[data-history-battery-price]').fill('6.000');
        assert.match(await row.locator('[data-history-settlement-amount]').innerText(),/Refund 2\.000 KD/);
        assert.match(await row.locator('[data-history-settlement-mode] option:checked').innerText(),/Cash/i);
        await row.locator('[data-history-commission]').fill('2.000');
        assert.match(await row.locator('[data-history-commission-mode] option:checked').innerText(),/Cash/i);
        const save=async()=>{
            const response=p.waitForResponse(r=>r.request().method()==='POST' && r.url().includes('/Sales/SaveInvoiceExtras'));
            await row.locator('[data-history-extras-save]').click();
            const result=await response;const json=await result.json();assert(result.ok()&&json.saved,JSON.stringify(json));
            await p.waitForFunction(()=>!document.getElementById('pos-invoice-results').inert);
            await row.waitFor();
        };
        await save();
        assert.equal(await row.getAttribute('data-total'),'44.000');
        assert.equal(await row.getAttribute('data-paid'),'44.000');
        assert.equal(await row.locator('[data-history-battery-price]').inputValue(),'6.000');
        assert.equal(await row.locator('[data-history-commission]').inputValue(),'2.000');
        await p.screenshot({path:process.env.TEST_OUTPUT+'/invoice-extras-adjust.png'});
        const cashId=await row.locator('[data-history-battery-mode] option').filter({hasText:/^Cash$/i}).getAttribute('value');
        await row.locator('[data-history-battery-mode]').selectOption(cashId);
        assert.match(await row.locator('[data-history-settlement-amount]').innerText(),/Collect 6\.000 KD/);
        await save();
        assert.equal(await row.getAttribute('data-total'),'50.000');
        assert.equal(await row.getAttribute('data-paid'),'50.000');
        assert.equal(await row.locator('[data-history-battery-mode]').inputValue(),cashId);
        assert.equal(await row.locator('[data-history-battery-price]').inputValue(),'6.000');
        const id=await row.getAttribute('data-invoice-id');
        // Narrow windows scroll the table inside the existing popup.
        await p.setViewportSize({width:390,height:844});
        assert(await dialog.isVisible());
        const table=dialog.locator('[data-pos-history-list]');
        assert(await table.evaluate(e=>e.scrollWidth>e.clientWidth));
        assert(await p.evaluate(()=>document.documentElement.scrollWidth<=document.documentElement.clientWidth+1));
        await p.setViewportSize({width:1440,height:900});
        await p.screenshot({path:process.env.TEST_OUTPUT+'/invoice-extras-cash.png'});
        await p.goto(base+'/Sales/Details/'+id);
        assert(!(await p.locator('body').innerText()).includes('Referral commission'),'Commission leaked onto the invoice details');
        await p.goto(base+'/OldBatteryReturns/Index?invoiceId='+id);
        assert.match(await p.locator('.ob-table tbody').innerText(),/6\.000/);
        assert.match(await p.locator('.ob-table tbody').innerText(),/Cash purchase/i);
        console.log('PASS actual MVC popup: existing tick/price, Cash default, delta, change to separate purchase, commission hidden, mobile local scrolling, history value.');
    }finally{await browser.close();}
}
main().catch(e=>{console.error(e);process.exitCode=1});
