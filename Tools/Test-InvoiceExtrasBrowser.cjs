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
        const fromDate=dialog.locator('.erp-date-field:has(#pos-invoice-from) [data-date-display]');
        await fromDate.fill('31-12-2026');
        assert.equal(await p.locator('#pos-invoice-from').inputValue(),'2026-12-31');
        await fromDate.fill('');
        assert.equal(await p.locator('#pos-invoice-from').inputValue(),'');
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
        await row.locator('[data-pos-invoice-id]').click();
        const boundCommission=p.locator('[data-bound-commission]');
        await boundCommission.waitFor();
        assert.match(await boundCommission.innerText(),/Referral commission/);
        assert.match(await boundCommission.innerText(),/2\.000/);
        assert(await boundCommission.locator("p").evaluate(el=>parseFloat(getComputedStyle(el).fontSize)>=20 && Number(getComputedStyle(el).fontWeight)>=750));
        await boundCommission.scrollIntoViewIfNeeded();
        await p.screenshot({path:process.env.TEST_OUTPUT+'/bound-invoice-commission.png'});
        await p.setViewportSize({width:390,height:844});
        assert(await boundCommission.isVisible());
        assert(await p.evaluate(()=>document.documentElement.scrollWidth<=document.documentElement.clientWidth+1));
        await p.setViewportSize({width:1440,height:900});
        await p.locator('[data-history-resume]').click();
        await p.goto(base+'/Sales/Details/'+id);
        assert(!(await p.locator('body').innerText()).includes('Referral commission'),'Commission leaked onto the invoice details');
        await p.goto(base+'/OldBatteryReturns/Index?invoiceId='+id);
        assert.match(await p.locator('.ob-table tbody').innerText(),/6\.000/);
        assert.match(await p.locator('.ob-table tbody').innerText(),/Paid purchase/i);
        console.log('PASS actual MVC popup: existing tick/price, Cash default, delta, change to separate purchase, commission hidden, mobile local scrolling, history value.');
        // The same transactions must reconcile in the existing day close, not in a new posting flow.
        const today=new Date(Date.now()+3*3600000).toISOString().slice(0,10);
        const period='?from='+today+'&to='+today;
        assert((await p.goto(base+'/Reports/SalesDetail'+period)).ok());
        const sold=p.locator('.sales-detail-table tbody tr').filter({has:p.locator('a[href$="/Sales/Details/'+id+'"]')}).filter({hasText:/2\.000/});
        assert.equal(await sold.count(),1,'Commission appears once on the linked invoice');
        assert.match(await sold.innerText(),/Commission/);
        const reportAmount=async label=>Number((await p.locator('.sales-detail-table tfoot tr').filter({has:p.getByText(label,{exact:true})}).locator('th.amount-cell').innerText()).replace(/,/g,''));
        assert.equal(await reportAmount('Commission paid (period)'),5);
        assert((await p.goto(base+'/Reports/SalesDetail'+period+'&withExpenses=true')).ok());
        assert.equal(await reportAmount('Less: commission'),5);
        assert.equal(await reportAmount('Sales after deductions'),79,'Commission must be deducted once');
        assert((await p.goto(base+'/Reports/SalesDetail'+period+'&withExpenses=true&view=summary')).ok());
        assert.match(await p.locator('.sales-detail-meta').filter({hasText:/Commission/}).innerText(),/5\.000/);
        console.log('PASS actual sales reports: linked commission once, period commission 5, net sales after expenses 79.');
        assert((await p.goto(base+'/CashBook/Index?date='+today)).ok());
        const closeDate=p.locator('.erp-date-field:has(input[name=date]) [data-date-display]');
        assert.equal(await closeDate.inputValue(),today.split('-').reverse().join('-'));
        assert.equal(await p.locator('input[name=date]').first().inputValue(),today);
        console.log('PASS actual POS invoice date and Cash Book date format / ISO value.');
        assert.equal(await p.locator('#opening').inputValue(),'0.000');
        assert.equal(await p.locator('form:has(#opening) input[name="Confirmed"]').isChecked(),false);
        await p.locator('#opening').fill('100.000');
        assert.equal(await p.locator('#open-note').evaluate(el=>el.required),false);
        assert.equal(await p.locator('#open-note').inputValue(),'');
        await p.locator('form:has(#opening) input[name="Confirmed"]').check();
        await p.getByRole('button',{name:'Post opening',exact:true}).click();
        await p.locator('#counted').waitFor();
        const expected=p.locator('input[name="ConfirmedExpected"]');
        assert.equal(Number(await expected.inputValue()),129,'Cash-only expected closing must be 129 KD');
        await p.locator('#counted').fill('129.000');
        assert.equal(await p.locator('#close-note').evaluate(el=>el.required),true);
        await p.locator('form:has(#counted) input[name="Confirmed"]').check();
        const missingReason=await p.locator('form:has(#counted)').evaluate(async form=>{
            const data=new FormData(form);data.delete('Note');
            return (await fetch(form.action,{method:'POST',body:data})).status;
        });
        assert.equal(missingReason,400,'Closing must still reject a missing reason');
        await p.locator('#close-note').fill('CI actual closing cash');
        await p.getByRole('button',{name:'Post closing',exact:true}).click();
        await p.getByRole('heading',{name:'Closing history'}).waitFor();
        assert((await p.goto(base+'/CashBook/Index?view=summary&date='+today)).ok());
        const closing=p.locator('[data-day-closing-report]');await closing.waitFor();
        assert.equal(await closing.locator('[data-closing-section]').count(),5);
        const number=async label=>Number((await closing.locator('tr').filter({has:p.getByText(label,{exact:true})}).locator('td').last().innerText()).replace(/,/g,''));
        assert.equal(await number('Total invoices'),4);
        assert.equal(await number('Gross sales'),190);
        assert.equal(await number('Net sales'),95);
        assert.equal(await number('Cash received (net)'),45);
        assert.equal(await number('Total net collection'),50);
        assert.equal(await number('Less: old battery cash'),11);
        assert.equal(await number('Less: commission cash'),5);
        assert.equal(await number('EXPECTED CLOSING CASH'),129);
        assert.equal(await number('ACTUAL CASH IN HAND'),129);
        assert.equal(await number('CASH DIFFERENCE'),0);
        assert.equal(await closing.getByText('Recorded cash difference to reconcile',{exact:true}).count(),0);
        await p.screenshot({path:process.env.TEST_OUTPUT+'/day-closing-report.png',fullPage:true});
        console.log('PASS day closing actual SQL and MVC: 4 invoices, gross 190, returns 95, net collections 50, cash 45, old battery 11, commission 5, expected/count 129, zero difference.');
        // Actual POS uses one quantity field in the existing panel, including the empty-cart cash purchase.
        assert((await p.goto(base+'/Sales/Create')).ok());
        await p.locator('#pos-exchange-enabled').check();
        const quantity=p.locator('#pos-exchange-quantity');
        assert.equal(await quantity.inputValue(),'1');
        await quantity.fill('3');await p.locator('#pos-exchange-rate').fill('5.000');
        await p.locator('#pos-exchange-brand').fill('CI multi old battery');
        await p.waitForFunction(()=>document.getElementById('sale-total').value==='15.000');
        const reply=p.waitForResponse(r=>r.request().method()==='POST'&&r.url().includes('/Sales/BuyOldBattery'));
        await p.locator('#sale-save').click();
        const payout=await reply;const receipt=await payout.json();assert(payout.ok()&&receipt.id,JSON.stringify(receipt));
        await p.waitForFunction(()=>document.getElementById('pos-exchange-quantity').value==='1');
        await p.goto(base+'/OldBatteryReturns/Index');
        const multi=p.locator('.ob-table tbody tr').filter({hasText:receipt.number});await multi.waitFor();
        assert.match(await multi.innerText(),/15\.000/);
        console.log('PASS actual POS: 3 old batteries × 5 KD, one 15 KD receipt; default restored.');

    }finally{await browser.close();}
}
main().catch(e=>{console.error(e);process.exitCode=1});
