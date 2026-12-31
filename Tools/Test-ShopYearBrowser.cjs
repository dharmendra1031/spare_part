const {chromium}=require('playwright');
const assert=require('node:assert/strict');
const fs=require('node:fs');
const path=require('node:path');
const base='http://127.0.0.1:5077';
async function main(){
 const summary=JSON.parse(fs.readFileSync(path.join(process.env.YEAR_OUTPUT,'year-summary.json'),'utf8'));
 const browser=await chromium.launch({headless:true,args:['--no-sandbox']});
 const p=await browser.newPage({viewport:{width:1440,height:900}});
 p.setDefaultTimeout(30000);
 try{
   await p.goto(base+'/Account/Login');
   await p.locator('#UserName').fill('1000');await p.locator('#Password').fill(process.env.TEST_PIN);
   await p.locator('.login-submit').click();await p.waitForURL(u=>!u.pathname.toLowerCase().includes('/account/login'));
   const branch=p.locator('#dashboard-branch');
   if(await branch.count()){
     const value=await branch.locator('option').evaluateAll(a=>a.find(x=>Number(x.value)>0)?.value);
     if(value&&await branch.inputValue()!==value){await branch.selectOption(value);await p.locator('.dashboard-branch-switch button[type=submit]').click();await p.waitForLoadState('domcontentloaded');}
   }
   const reportAmount=async label=>Number((await p.locator('.sales-detail-table tfoot tr').filter({has:p.getByText(label,{exact:true})}).locator('th.amount-cell').innerText()).replace(/,/g,''));
   for(const day of summary.Samples){
     assert((await p.goto(base+'/Reports/SalesDetail?from='+day.Date+'&to='+day.Date+'&withExpenses=true')).ok());
     assert.equal(await reportAmount('Total Sales'),day.NetSales);
     assert.equal(await reportAmount('Expense'),day.Expense);
     assert.equal(await reportAmount('Cash'),day.SaleCash);
     await p.screenshot({path:path.join(process.env.YEAR_OUTPUT,'sales-'+day.Date+'.png'),fullPage:true});
     assert((await p.goto(base+'/CashBook/Index?view=summary&date='+day.Date)).ok());
     const closing=p.locator('[data-day-closing-report]');await closing.waitFor();
     const number=async label=>Number((await closing.locator('tr').filter({has:p.getByText(label,{exact:true})}).locator('td').last().innerText()).replace(/,/g,''));
     assert.equal(await number('Total invoices'),day.InvoiceCount);
     assert.equal(await number('Net sales'),day.NetSales);
     assert.equal(await number('EXPECTED CLOSING CASH'),day.ExpectedCash);
     assert.equal(await number('ACTUAL CASH IN HAND'),day.ActualCash);
     assert.equal(await closing.getByText('Recorded cash difference to reconcile',{exact:true}).count(),0);
     await p.screenshot({path:path.join(process.env.YEAR_OUTPUT,'closing-'+day.Date+'.png'),fullPage:true});
   }
   assert((await p.goto(base+'/Reports/SalesDetail?from=2025-01-01&to=2025-12-31&withExpenses=true&view=summary')).ok());
   assert.equal(await reportAmount('Total Sales'),summary.NetSales);
   assert.equal(await reportAmount('Expense'),summary.Expenses);
   assert.equal(await reportAmount('Cash'),summary.SaleCashAfterExpenses);
   await p.screenshot({path:path.join(process.env.YEAR_OUTPUT,'year-sales-summary.png'),fullPage:true});
   console.log('PASS: Actual browser report values for 3 sample days and full-year sales summary');
 }finally{await browser.close()}
}
main().catch(e=>{console.error(e);process.exitCode=1});
