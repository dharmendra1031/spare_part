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
        assert.equal(await dialog.locator('#pos-invoice-name,#pos-invoice-mobile').count(),0);
        assert.equal(await dialog.locator('#pos-invoice-brand').count(),1);
        const fromDate=dialog.locator('.erp-date-field:has(#pos-invoice-from) [data-date-display]');
        await fromDate.fill('31-12-2026');
        assert.equal(await p.locator('#pos-invoice-from').inputValue(),'2026-12-31');
        await fromDate.fill('');
        assert.equal(await p.locator('#pos-invoice-from').inputValue(),'');
        const row=dialog.locator('tr[data-invoice-extras="true"]').filter({hasText:process.env.TEST_INVOICE});
        // Search exact invoice; editor must stay in the existing popup.
        await p.locator('#pos-invoice-query').fill(process.env.TEST_INVOICE);
        await p.locator('#pos-invoice-brand').fill('CI Battery');
        await p.locator('#pos-invoice-part').fill('CI-BAT50');
        await p.locator('#pos-invoice-search').click();await row.waitFor();
        assert.equal(await row.locator('.pos-history-item').nth(0).innerText(),'CI Battery');
        assert.equal(await row.locator('.pos-history-item').nth(1).innerText(),'CI-BAT50');
        const headers=await dialog.locator('[data-pos-history-list] th').allTextContents();
        assert(headers.includes('Brand')&&headers.includes('Part no.')&&!headers.includes('Customer')&&!headers.includes('Mobile'));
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
        const scroll=dialog.locator('#pos-invoice-results');
        assert(await scroll.evaluate(e=>e.scrollWidth>e.clientWidth));
        assert(await table.evaluate(e=>getComputedStyle(e).overflowY==='visible'));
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
        assert.equal(await reportAmount('Total Sales'),95);
        assert.equal(await reportAmount('Expense'),16,'Commission and old battery must be included once');
        assert.equal(await reportAmount('Cash'),29);
        assert((await p.goto(base+'/Reports/SalesDetail'+period+'&withExpenses=true&view=summary')).ok());
        assert.equal(await reportAmount('Expense'),16);
        assert.equal(await reportAmount('Cash'),29);
        console.log('PASS actual sales reports: linked commission once, period commission 5, net sales after expenses 79.');
        // Full-period GET reports must allow a future end date; no future-day posting.
        const tomorrow=new Date(Date.now()+3*3600000+86400000).toISOString().slice(0,10);
        const futurePeriod='from='+today+'&to='+tomorrow;
        for(const route of ['/CostReports/Profit?view=summary','/CostReports/Profit?view=details',
            '/Reports/SalesDetail?view=summary&withExpenses=true','/Reports/ProductMovement?mode=fast&view=summary',
            '/Reports/ProductMovement?mode=slow&view=details','/Reports/Index?kind=daily-sales&view=summary',
            '/BusinessProfit/Index?view=summary','/Sales/Statement?view=details','/Audit/Index?']){
            const url=base+route+(route.endsWith('?')?'':'&')+futurePeriod;
            const response=await p.goto(url);
            assert(response.ok(),route+' HTTP '+response.status());
            assert.equal(await p.locator('input[type=date][name=to]').inputValue(),tomorrow);
        }
        assert((await p.goto(base+'/CostReports/Profit?view=summary&'+futurePeriod)).ok());
        const profitUrl=p.url();
        await p.locator('.erp-date-field:has(input[name=to]) [data-date-display]').fill('01-01-1900');
        await p.locator('.erp-date-field:has(input[name=to]) [data-date-display]').press('Tab');
        await p.waitForTimeout(400);
        assert.equal(p.url(),profitUrl,'Invalid reversed range must stay on report form');
        assert.equal(await p.locator('input[type=date][name=to]').evaluate(el=>el.validity.valid),false);
        const futureClose=await p.request.get(base+'/CashBook/Index?view=summary&date='+tomorrow);
        assert.equal(futureClose.status(),400,'Future closing remains blocked');
        console.log('PASS date ranges: future end for historical reports, reversed input blocked, future closing remains protected.');
        // HTML page navigations get a styled error without changing the actual status.
        for(const [route,status] of [
            ['/CostReports/Profit?from='+tomorrow+'&to='+today,400],
            ['/missing-error-page-check',404],
            ['/Account/Denied',403],
            ['/Home/Error',500]
        ]){
            const response=await p.goto(base+route);
            assert.equal(response.status(),status,route);
            await p.locator('.error-card').waitFor();
            assert.match(await p.locator('.error-badge').innerText(),new RegExp('HTTP '+status));
            assert(await p.getByRole('button',{name:'Go back'}).isVisible());
            assert(await p.locator('.error-actions a').isVisible());
        }
        await p.screenshot({path:process.env.TEST_OUTPUT+'/error-page-desktop.png'});
        await p.setViewportSize({width:390,height:844});
        await p.context().addCookies([{name:'.AspNetCore.Culture',value:'c=ar-KW|uic=ar-KW',url:base}]);
        assert.equal((await p.goto(base+'/missing-error-page-check')).status(),404);
        assert.equal(await p.locator('html').getAttribute('dir'),'rtl');
        assert(await p.evaluate(()=>document.documentElement.scrollWidth<=document.documentElement.clientWidth+1));
        await p.screenshot({path:process.env.TEST_OUTPUT+'/error-page-arabic-mobile.png'});
        await p.context().addCookies([{name:'.AspNetCore.Culture',value:'c=en-KW|uic=en-KW',url:base}]);
        await p.setViewportSize({width:1440,height:900});
        const ajaxError=await p.request.get(base+'/CostReports/Profit?from='+tomorrow+'&to='+today,{headers:{Accept:'application/json','X-Requested-With':'XMLHttpRequest'}});
        assert.equal(ajaxError.status(),400);
        assert(!(await ajaxError.text()).includes('error-card'),'AJAX must retain non-HTML error response');
        console.log('PASS error pages: 400/403/404/500 status, Arabic mobile, unchanged AJAX response.');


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
        // Direct read-only Day Closing modal keeps the POS transaction intact.
        assert((await p.goto(base+'/Sales/Create')).ok());
        const posUrl=p.url(), token=await p.locator('#sales-form input[name="Token"]').inputValue();
        await p.locator('#pos-day-closing-open').click();
        const dayModal=p.locator('#pos-day-closing-dialog');
        await dayModal.locator('[data-day-closing-popup-content="true"]').waitFor();
        assert(await dayModal.isVisible());
        assert.equal(await dayModal.locator('[data-closing-section]').count(),5);
        const expectedRow=dayModal.locator('tr').filter({has:p.getByText('EXPECTED CLOSING CASH',{exact:true})});
        assert.equal(Number((await expectedRow.locator('td').last().innerText()).replace(/,/g,'')),129);
        assert.equal(await dayModal.locator('a').filter({hasText:'PDF'}).getAttribute('target'),'_blank');
        assert.equal(p.url(),posUrl);
        assert.equal(await p.locator('#sales-form input[name="Token"]').inputValue(),token);
        const singleScroll=()=>dayModal.locator('[data-day-closing-report]').evaluate(el=>el.scrollHeight<=el.clientHeight+1);
        assert(await singleScroll(),'Day Closing table must not have its own vertical scrollbar');
        await p.screenshot({path:process.env.TEST_OUTPUT+'/pos-day-closing.png'});
        await p.setViewportSize({width:390,height:844});
        assert(await dayModal.isVisible());
        assert(await p.evaluate(()=>document.documentElement.scrollWidth<=document.documentElement.clientWidth+1));
        assert(await singleScroll(),'Mobile should also have one vertical scroll');
        await p.keyboard.press('Escape');
        await dayModal.waitFor({state:'hidden'});
        await p.setViewportSize({width:1440,height:900});
        await p.locator('#pos-day-closing-open').click();
        await dayModal.locator('[data-day-closing-popup-content="true"]').waitFor();
        await p.locator('#pos-day-closing-close').click();
        assert.equal(await p.locator('#sales-form input[name="Token"]').inputValue(),token);
        console.log('PASS direct Day Closing popup: same five-section report, 129 KD, PDF link, mobile, close and reopen without losing current POS.');
        // Actual POS uses one quantity field in the existing panel, including the empty-cart cash purchase.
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
        // A historical posted closure is changed by a late cash entry, not by KNET.
        const paidDate='2020-12-29';
        assert((await p.goto(base+'/CashBook/Index?view=summary&date='+paidDate)).ok());
        await closing.waitFor();
        assert.equal(await number('Total operating expenses (excluding battery & commission)'),13);
        assert.equal(await number('Less: cash operating expenses'),10);
        assert.equal(await number('EXPECTED CLOSING CASH'),90);
        assert.match(await closing.locator('tr').filter({has:p.getByText('ACTUAL CASH IN HAND',{exact:true})}).locator('td').last().innerText(),/—/);
        assert.equal(await closing.getByText('Recorded cash difference to reconcile',{exact:true}).count(),0);
        assert((await p.goto(base+'/CashBook/Index?date='+paidDate)).ok());
        await p.locator('#counted').waitFor();
        assert.equal(Number(await p.locator('input[name="ConfirmedExpected"]').inputValue()),90);
        await p.locator('#counted').fill('90.000');
        await p.locator('#close-note').fill('CI historical payment correction');
        await p.locator('form:has(#counted) input[name="Confirmed"]').check();
        await Promise.all([p.waitForNavigation(),p.getByRole('button',{name:'Post revised closing',exact:true}).click()]);
        await p.getByRole('heading',{name:'Closing history'}).waitFor();
        assert((await p.goto(base+'/CashBook/Index?view=summary&date='+paidDate)).ok());
        assert.equal(await number('EXPECTED CLOSING CASH'),90);
        assert.equal(await number('ACTUAL CASH IN HAND'),90);
        assert.equal(await number('CASH DIFFERENCE'),0);
        await p.screenshot({path:process.env.TEST_OUTPUT+'/backdated-expense-day-closing.png',fullPage:true});
        console.log('PASS historical Day Closing: cash 10, KNET 3, expected 90, old close marked changed and revised through existing UI.');
        const commissionDay='2020-12-28';
        assert((await p.goto(base+'/CashBook/Index?view=summary&date='+commissionDay)).ok());
        assert.equal(await number('Total invoices'),1);
        assert.equal(await number('Gross sales'),50);
        assert.equal(await number('Less: commission cash'),4);
        assert.equal(await number('Less: old battery cash'),6);
        assert.equal(await number('EXPECTED CLOSING CASH'),90);
        assert.equal(await closing.getByText('Recorded cash difference to reconcile',{exact:true}).count(),0);
        const cashier=closing.locator('tr').filter({has:p.getByText('1000',{exact:true})});
        assert.equal(Number((await cashier.locator('td').last().innerText()).replace(/,/g,'')),4);
        assert((await p.goto(base+'/Reports/SalesDetail?from='+commissionDay+'&to='+commissionDay+'&withExpenses=true')).ok());
        assert.equal(await reportAmount('Total Sales'),50);
        assert.equal(await reportAmount('Expense'),10);
        assert.equal(await reportAmount('Credit / advances / adjustments'),50);
        assert.equal(await reportAmount('Cash'),-10);
        assert((await p.goto(base+'/OldBatteryReturns/Report?period=range&source=cash&view=details&from='+commissionDay+'&to='+commissionDay)).ok());
        assert.match(await p.locator('.ob-table tbody').innerText(),/6\.000/);
        console.log('PASS historical commission and old battery payout in Day Closing, Sales with Expenses and Old Battery Report; due unchanged.');
        const footerDay='2020-12-27';
        assert((await p.goto(base+'/Reports/SalesDetail?from='+footerDay+'&to='+footerDay+'&withExpenses=true')).ok());
        assert.equal(await reportAmount('Battery Sub Total'),50);
        assert.equal(await reportAmount('Others Subtotal'),0);
        assert.equal(await reportAmount('Total Sales'),50);
        assert.equal(await reportAmount('KNET Amount'),10);
        assert.equal(await reportAmount('WAMD'),20);
        assert.equal(await reportAmount('Expense'),5);
        assert.equal(await reportAmount('Cash portion of expense'),3);
        assert.equal(await reportAmount('Cash'),17);
        assert.equal(await p.getByText('Credit / advances / adjustments',{exact:true}).count(),0);
        await p.screenshot({path:process.env.TEST_OUTPUT+'/sales-expense-footer.png',fullPage:true});
        console.log('PASS actual approved footer: WAMD split, all expense modes total, cash only deducted.');




    }finally{await browser.close();}
}
main().catch(e=>{console.error(e);process.exitCode=1});
