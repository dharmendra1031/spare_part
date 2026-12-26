const assert=require("node:assert/strict");
const {parseRow,thousandths,format}=require("../wwwroot/js/opening-stock-bulk.js");
const row=(qty,cost="",price="",piece=true)=>parseRow({qty,cost,price,piece});
assert.deepEqual(row(""),{empty:true});
assert.equal(row("","1").error,"qty-required");
assert.equal(row("0").error,"qty-error");
assert.equal(row("1.5").error,"qty-error");
assert.equal(row("1.5","","",false).q,1500n);
assert.equal(row("2").extended,null);
assert.equal(row("2","0").extended,0n);
assert.equal(row("2","3.125","9").extended,6250n);
assert.equal(row("0.001","0.500","",false).extended,1n);
assert.equal(row("1","1.0001").error,"price-error");
assert.equal(row("1","","0").error,"price-error");
assert.equal(row("2","999999999999999.999").error,"price-error");
assert.equal(row("1e3").error,"qty-error");
assert.equal(format(thousandths("999999999999999.999")),"999999999999999.999");
console.log("PASS: bulk opening quantity validation, optional prices, and exact cost totals.");

 // Exercise the actual keydown listener with a minimal DOM: Enter on Search must not submit.
const vm=require("node:vm"),fs=require("node:fs");
const listeners={},element={addEventListener(){},value:"",textContent:"",hidden:false};
const search={...element,id:"opening-bulk-search",closest(){return null;}};
const note={...element,id:"opening-note",closest(){return null;}};
const form={querySelectorAll(){return [];},addEventListener(event,handler){listeners[event]=handler;}};
const document={getElementById(id){return id==="opening-bulk"?form:id===search.id?search:id===note.id?note:element;}};
vm.runInNewContext(fs.readFileSync(require.resolve("../wwwroot/js/opening-stock-bulk.js"),"utf8"),{document,ErpFils:require("../wwwroot/js/fils.js")});
for(const target of [search,note]){
    let blocked=false;listeners.keydown({target,key:"Enter",preventDefault(){blocked=true;}});
    assert.equal(blocked,true);
}
console.log("PASS: Search and Notes Enter do not submit an opening voucher.");
