(() => {
    "use strict";
    const MAX=999999999999999999n, MAX_PRICE=999999999000n;
    function thousandths(value) {
        if(typeof value!=="string" || !/^(?:\d+(?:\.\d{0,3})?|\.\d{1,3})$/.test(value))return null;
        const [whole,part=""]=value.split(".");
        return BigInt(whole||"0")*1000n+BigInt(part.padEnd(3,"0"));
    }
    function format(value) {
        return (value/1000n).toString()+"."+(value%1000n).toString().padStart(3,"0");
    }
    function parseRow({qty,cost,price,piece}) {
        if(qty==="")return cost==="" && price===""?{empty:true}:{error:"qty-required",field:cost!==""?"cost":"price"};
        const q=thousandths(qty);
        if(q===null || q<=0n || q>MAX || (piece && q%1000n!==0n))return {error:"qty-error",field:"qty"};
        const c=cost===""?null:thousandths(cost);
        if(cost!=="" && (c===null || c>MAX))return {error:"price-error",field:"cost"};
        const p=price===""?null:thousandths(price);
        if(price!=="" && (p===null || p<=0n || p>MAX_PRICE))return {error:"price-error",field:"price"};
        const extended=c===null?null:(q*c+500n)/1000n;
        if(extended!==null && extended>MAX)return {error:"price-error",field:"cost"};
        return {q,c,p,extended};
    }
    if(typeof module!=="undefined" && module.exports)module.exports={parseRow,thousandths,format};
    if(typeof document==="undefined")return;
    const form=document.getElementById("opening-bulk");
    if(!form)return;
    const rows=[...form.querySelectorAll("[data-opening-row]")].map(el=>({
        el,qty:el.querySelector("[data-opening-qty]"),cost:el.querySelector("[data-opening-cost]"),
        price:el.querySelector("[data-opening-selling]"),piece:el.dataset.piece==="true"
    }));
    const byElement=new Map(rows.map(r=>[r.el,r]));
    const search=document.getElementById("opening-bulk-search"),brand=document.getElementById("opening-bulk-brand"),status=document.getElementById("opening-bulk-status");
    const count=document.getElementById("opening-bulk-count"),empty=document.getElementById("opening-bulk-empty"),
        save=document.getElementById("opening-bulk-save"),err=document.getElementById("opening-bulk-error"),
        hidden=document.getElementById("opening-post-lines");
    const edited=new Set();
    function values(r){return {qty:r.qty?.value??"",cost:r.cost?.value??"",price:r.price?.value??"",piece:r.piece};}
    function mark(r) {
        if(!r.qty)return;
        const v=values(r);
        if(v.qty!=="" || v.cost!=="" || v.price!=="" || [r.qty,r.cost,r.price].some(x=>x?.validity.badInput))edited.add(r);
        else edited.delete(r);
    }
    function filter(){
        const needle=search.value.trim().toLowerCase();let n=0;
        for(const r of rows){
            const visible=(!needle||r.el.dataset.search.toLowerCase().includes(needle)) &&
                (!brand.value||r.el.dataset.brand===brand.value) && (!status.value||r.el.dataset.status===status.value);
            r.el.hidden=!visible;
            if(visible){n++;const serial=r.el.querySelector("[data-opening-serial]");if(serial)serial.textContent=String(n);}
        }
        count.textContent=String(n);empty.hidden=n!==0;
    }
    function setText(id,value){const e=document.getElementById(id);if(e)e.textContent=value;}
    function totals(){
        let n=0,q=0n,c=0n,unknown=0;
        for(const r of edited){const v=parseRow(values(r));if(v.empty||v.error)continue;n++;q+=v.q;if(v.extended===null)unknown++;else c+=v.extended;}
        setText("opening-entered-count",String(n));setText("opening-entered-qty",format(q));setText("opening-entered-cost",format(c));
        setText("opening-unknown-cost",String(unknown));if(save)save.disabled=edited.size===0;
    }
    for(const r of rows)mark(r);
    search.addEventListener("input",filter);brand.addEventListener("change",filter);status.addEventListener("change",filter);
    form.addEventListener("input",e=>{
        const r=byElement.get(e.target.closest?.("[data-opening-row]"));
        if(!r)return;
        for(const input of [r.qty,r.cost,r.price])input?.setCustomValidity("");
        err.hidden=true;mark(r);totals();
    });
    form.addEventListener("keydown",e=>{
        if(e.key!=="Enter"||e.isComposing||e.ctrlKey||e.altKey||e.metaKey)return;
        const r=byElement.get(e.target.closest?.("[data-opening-row]"));
        if(!r){
            // Search and notes are inside the POST form; Enter must never post a voucher implicitly.
            if(e.target===search||e.target.id==="opening-note"){e.preventDefault();if(e.target===search)filter();}
            return;
        }
        const field=r.qty===e.target?"qty":r.cost===e.target?"cost":r.price===e.target?"price":null;
        if(!field)return;
        e.preventDefault();
        const next=rows.slice(rows.indexOf(r)+1).find(x=>!x.el.hidden&&x[field]);
        next?.[field]?.focus();
    });
    function fail(input,message){
        err.textContent=message;err.hidden=false;
        if(input){
            search.value="";brand.value="";status.value="";filter();
            input.setCustomValidity(message);input.reportValidity();input.focus();
        }
    }
    function postField(name,value){
        const input=document.createElement("input");input.type="hidden";input.name=name;input.value=value;hidden.append(input);
    }
    form.addEventListener("submit",e=>{
        if(!save || form.dataset.submitting){e.preventDefault();return;}
        hidden.replaceChildren();
        if(!document.getElementById("opening-note")?.reportValidity()){e.preventDefault();return;}
        const pending=[];
        for(const r of edited){
            for(const i of [r.qty,r.cost,r.price])i?.setCustomValidity("");
            const bad=[r.qty,r.cost,r.price].find(i=>i?.validity.badInput);
            if(bad){e.preventDefault();fail(bad,form.dataset.priceError);return;}
            const v=parseRow(values(r));
            if(v.error){e.preventDefault();fail(r[v.field],form.dataset[v.error.replace(/-([a-z])/g,(_,x)=>x.toUpperCase())]);return;}
            if(!v.empty)pending.push({r,v});
        }
        if(!pending.length){e.preventDefault();fail(null,form.dataset.emptyError);return;}
        pending.forEach(({r,v},i)=>{
            postField(`Lines[${i}].ProductId`,r.el.dataset.productId);
            postField(`Lines[${i}].Quantity`,format(v.q));
            if(v.c!==null)postField(`Lines[${i}].UnitCost`,format(v.c));
            if(v.p!==null){postField(`Lines[${i}].NewSellingPrice`,format(v.p));postField(`Lines[${i}].ExpectedSellingPrice`,r.el.dataset.selling);}
        });
    });
    filter();totals();
})();
