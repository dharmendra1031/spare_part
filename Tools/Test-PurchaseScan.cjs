// Node-only regression checks for the real purchase scripts with simulated DOM and HTTP.
const assert=require('node:assert/strict');let n=0;function eq(a,b){assert.equal(a,b);n++}
class El{
 constructor(){this.children=[];this.dataset={};this.value='';this.dict={};this.isConnected=true}
 querySelector(k){return this.dict[k]??=new El}
 querySelectorAll(k){return k==='[data-purchase-line]'?this.children:[]}
 addEventListener(k,fn){if(k==="close")this.closeHandler=fn;else this[k]=fn}
 insertAdjacentHTML(){this.lastElementChild=new El;this.children.push(this.lastElementChild);this.lastElementChild.querySelector('input[name$=".Discount"]').value='0'}
 replaceChildren(o){this.children=[];if(o)this.value=o.value}
 showModal(){this.open=true}
 close(){this.open=false;this.closeHandler?.()}

 setCustomValidity(){} dispatchEvent(){} focus(){} select(){} matches(){return false}
}
let root=new El,id=k=>root.querySelector(k),lines=id('purchase-lines'),form=new El,entry=id('purchase-entry').querySelector('[data-entry-barcode]'),error=form.querySelector('[data-product-grid-error]');
id('purchase-entry').dataset.limit='100 products maximum';
lines.closest=()=>form;lines.dataset={url:'/lookup',source:'PurchaseProduct',barcodeEnabled:'true',duplicate:'duplicate',error:'error',required:'required'};
id('purchase-template').innerHTML='__index__';
global.document={getElementById:k=>k==='purchase-add'?null:id(k),querySelector:()=>lines};
global.location={href:'https://test.invalid'};global.MutationObserver=class{observe(){}};global.Option=class{constructor(t,v){this.value=v}};
global.window={};
const failures=[];
document.createElement=()=>new El();
El.prototype.setAttribute=function(){};
El.prototype.append=function(el){this.children.push(el)};
El.prototype.after=function(el){failures.push(el)};
El.prototype.remove=function(){failures.splice(failures.indexOf(this),1)};
require('../wwwroot/js/purchase.js');
require('../wwwroot/js/transaction-products.js');
const calls=[];
let fail='';
global.fetch=async url=>{
  const code=url.searchParams.get('q');
  calls.push(code);
  if(code===fail)throw Error('Offline');
  return {ok:true,json:async()=>({items:[{id:Number(code),barcode:code,name:'Battery',unit:'PCS',rate:'33.125'}]})};
};
function scan(code){
  entry.value=code;
  return entry.keydown({key:'Enter',preventDefault(){},stopPropagation(){}});
}
function blocked(){
  let stopped=false;
  form.submit({preventDefault(){stopped=true},stopImmediatePropagation(){}});
  return stopped;
}
const codes=()=>lines.children.map(row=>row.querySelector('[data-item-barcode]').value);
async function test(){
  const first=scan('111');
  scan('222');
  eq(blocked(),true);
  await first;
  assert.deepEqual(calls,['111','222']);
  assert.deepEqual(codes(),calls);
  eq(blocked(),false);
  fail='2222';
  const pair=scan('777');
  scan('2222');
  await pair;
  eq(failures.length,1);
  await scan('888');
  eq(blocked(),true);
  failures[0].children[1].click();
  eq(blocked(),false);
  const next=scan('333');
  entry.value='44';
  await next;
  eq(entry.value,'44');
  eq(blocked(),true);
  fail='444';
  const offline=scan('444');
  scan('555');
  await offline;
  eq(codes().at(-1),'555');
  eq(failures.length,1);
  eq(blocked(),true);
  fail='';
  failures[0].children[0].click();
  eq(blocked(),true);
  await new Promise(resolve=>setImmediate(resolve));
  eq(codes().at(-1),'444');
  eq(blocked(),false);
  const duplicate=scan('111');
  scan('666');
  await duplicate;
  eq(codes().length,8);
  eq(blocked(),true);
  failures[0].children[1].click();
  eq(blocked(),false);
  const batch=scan('1000');
  for(let i=1;i<=92;i++)scan(String(1000+i));
  await batch;
  eq(codes().length,100);
  eq(codes().at(-1),'1091');
  eq(blocked(),true);
  failures[0].children[1].click();
  eq(blocked(),false);
  console.log('Purchase scan checks passed:',n+2);
  // Verify the new purchase lookup sends the current store, displays zero stock
  // visibly and deliberately permits replenishment with a single row click.
  lines.children=[];
  const dialog=id('transaction-product-dialog'), results=dialog.querySelector('[data-picker-results]');
  dialog.dataset.pickerStock='true';dialog.dataset.pickerBrand='true';dialog.dataset.outOfStock='Out of stock';
  id('DirectStoreId').value='2';entry.value='';
  let requested;
  global.fetch=async url=>{
    requested=url;
    return {ok:true,json:async()=>({hasMore:false,items:[{id:700,barcode:'700',brand:'ACME',name:'55D23L',unit:'PCS',rate:'30.000',costPrice:'30.000',availableStock:'0.000',salePrice:'35.000'}]})};
  };
  id('purchase-entry').querySelector('[data-entry-search]').click();
  await new Promise(resolve=>setImmediate(resolve));
  eq(requested.searchParams.get('storeId'),'2');
  eq(requested.searchParams.get('includeStock'),'true');
  eq(results.children.length,1);
  const item=results.children[0];
  eq(item.children[5].textContent,'30.000');
  eq(item.children[6].textContent,'0.000 · Out of stock');
  eq(item.children[6].className,'purchase-out-of-stock');
  eq(item.children[7].textContent,'35.000');
  item.click();
  eq(lines.children.length,1);
  eq(codes()[0],'700');
  eq(dialog.open,false);
  console.log('Purchase stock popup: selected store, cost, selling, zero stock, one-click replenishment PASS');
  lines.children=[];
  lines.dataset.source='QuoteProduct';id('DirectStoreId').value='';
  id('purchase-entry').querySelector('[data-entry-search]').click();
  await new Promise(resolve=>setImmediate(resolve));
  eq(requested.searchParams.get('includeStock'),'true');
  eq(requested.searchParams.has('storeId'),false);
  const quote=results.children[0];eq(quote.children.length,8);
  eq(quote.children[5].textContent,'30.000');
  eq(quote.children[6].textContent,'0.000 · Out of stock');
  eq(quote.children[7].textContent,'35.000');
  quote.click();eq(lines.children.length,1);eq(dialog.open,false);
  console.log('Sales quotation popup: active store, authorized cost, one-click zero-stock quote PASS');
}
test().catch(e=>{console.error(e);process.exitCode=1});
