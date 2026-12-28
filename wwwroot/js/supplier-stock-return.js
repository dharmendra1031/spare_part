(() => {
    const form=document.getElementById("purchase-form"),mode=document.getElementById("SupplierStock");
    if(!form||!mode)return;
    const supplier=document.getElementById("SupplierId"),reference=document.getElementById("Reference"),
        lines=document.getElementById("supplier-return-lines"),search=document.getElementById("supplier-return-search"),
        error=document.getElementById("return-error"),note=document.getElementById("Note"),entry=document.getElementById("purchase-entry");
    const rows=()=>Array.from(lines.querySelectorAll("[data-row]"));
    let pendingScan=null;const cancelScan=()=>{pendingScan?.abort();pendingScan=null;};
    const fixed=(value,scale)=>{const [whole,fraction=""]=String(value).split(".");return BigInt(whole||"0")*10n**BigInt(scale)+BigInt(fraction.padEnd(scale,"0").slice(0,scale));};
    const display=n=>String(n/1000n)+"."+String(n%1000n).padStart(3,"0");
    const rounded=(rate,qty,scale)=>(fixed(rate,scale)*qty+(10n**BigInt(scale))/2n)/10n**BigInt(scale);
    const message=s=>{error.textContent=s;error.hidden=!s;};
    function update(){
        let net=0n,tax=0n,sale=0n,valid=true;
        rows().forEach((r,i)=>{
            const qty=r.querySelector("[data-qty]");r.querySelector("[data-seq]").textContent=String(i+1);
            r.querySelector("[data-product-id]").name="Lines["+i+"].ProductId";qty.name="Lines["+i+"].Quantity";
            if(!qty.validity.valid||!/^\d+(?:\.\d{0,3})?$/.test(qty.value)){valid=false;r.querySelector("[data-line-total]").textContent="—";return;}
            const q=fixed(qty.value,3),n=rounded(r.dataset.cost,q,9),t=rounded(r.dataset.tax,q,9);
            net+=n;tax+=t;sale+=rounded(r.dataset.sale,q,3);r.querySelector("[data-line-total]").textContent=display(n+t);
        });
        for(const [key,value] of [["net",net],["tax",tax],["total",net+tax],["sale",sale]]){
            form.querySelector(".direct-totals-footer [data-"+key+"]").textContent=valid?display(value):"—";
        }
        form.querySelector("[data-return-net]").value=valid?display(net):"—";const credit=form.querySelector("[data-return-credit]");if(credit)credit.value=valid?display(net+tax):"—";
        form.querySelector("[data-return-sale]").value=valid?display(sale):"—";
        document.getElementById("ConfirmedTotal").value=valid?display(net+tax):"0.000";
        entry.querySelector("[data-entry-seq]").textContent=String(rows().length+1);
        const full=rows().length>=100;search.disabled=full;entry.querySelector("[data-entry-search]").disabled=full;
        return valid&&net+tax>0n&&rows().length>0;
    }
    function reset(){cancelScan();lines.replaceChildren();search.value="";const brand=document.querySelector("[data-picker-brand-filter]");if(brand)brand.value="";update();message("");}
    function toggle(){
        form.querySelectorAll("[data-stock-mode]:not(#return-error)").forEach(x=>x.hidden=!mode.checked);
        reference.required=!mode.checked;note.required=mode.checked;
        document.getElementById("return-invoice-hint").hidden=mode.checked;
        document.getElementById("return-load").hidden=mode.checked;
        form.querySelectorAll("[data-return-save]").forEach(x=>x.disabled=!mode.checked);
        if(!mode.checked)reset();
        if(mode.checked)update();
    }
    function productUrl(){const u=new URL(form.dataset.productUrl,location.origin);u.searchParams.set("supplierId",supplier.value);if(reference.value.trim())u.searchParams.set("reference",reference.value.trim());return u;}
    const eligible=x=>Number(x.stock)>0&&Number(x.cost)>0;
    function choose(x,close){
            if(!eligible(x))return form.dataset.missingCost;

            if(rows().some(r=>Number(r.dataset.id)===x.id))return form.dataset.duplicate;
            if(rows().length>=100)return form.dataset.invalid;
            const tr=document.createElement("div");tr.className="transaction-item-row";Object.assign(tr.dataset,{row:"",id:String(x.id),cost:x.cost,tax:x.tax,sale:x.sale,stock:x.stock});
            const td=(value,tag="span")=>{const c=document.createElement(tag);c.textContent=value??"—";tr.append(c);return c;};
            td("").dataset.seq="";td(x.barcode).dir="ltr";td(x.brand);td(x.name).dataset.itemName="";td(x.unit);td(x.stock);
            const qcell=td("","div"),id=document.createElement("input"),qty=document.createElement("input");
            id.type="hidden";id.dataset.productId="";id.value=String(x.id);
            qty.type="number";qty.dataset.qty="";qty.required=true;qty.min="0.001";qty.max=x.stock;
            const pcs=String(x.unit).toUpperCase()==="PCS"||String(x.unitCode).toUpperCase()==="PCS";
            qty.step=pcs?"1":"0.001";if(pcs)qty.min="1";qty.value=pcs?"1":String(Math.min(1,Number(x.stock)));
            qcell.className="field";qty.setAttribute("aria-label",form.dataset.returnQty||"Return Qty");qcell.append(id,qty);td(Number(x.cost).toFixed(3));td(x.sale);td("0.000").dataset.lineTotal="";
            const remove=document.createElement("button");remove.type="button";remove.className="button secondary item-remove";remove.setAttribute("aria-label",form.dataset.remove||"Remove");remove.dataset.remove="";remove.textContent="×";td("","div").append(remove);
            lines.append(tr);search.value="";update();message("");close();qty.focus();return null;
    }
    const picker=createInventoryItemPicker({
        url:()=>productUrl().href,
        describe:x=>({barcode:x.barcode,brand:x.brand,name:x.name,unit:x.unit,cost:Number(x.cost)>0?Number(x.cost).toFixed(3):"—",stock:x.stock,sale:x.sale,
          blocked:!eligible(x),blockedMessage:Number(x.stock)>0?form.dataset.missingCost:null,out:Number(x.stock)<=0}),
        choose
    });
    function open(){cancelScan();if(Number(supplier.value)<=0){message(form.dataset.noSupplier);form.querySelector('[data-direct-lookup="supplier"]').click();return;}picker.open(search.value.trim());}
    document.getElementById("supplier-return-add").addEventListener("click",open);
    async function scan(){
        const term=search.value.trim();
        if(!term||form.dataset.barcodeEnabled!=="true"||Number(supplier.value)<=0||term.length>64){open();return;}
        if(pendingScan){message(form.dataset.scanPending);return;}
        const ctrl=new AbortController();pendingScan=ctrl;
        const u=productUrl();u.searchParams.set("q",term);u.searchParams.set("exactBarcode","true");
        try{
            const res=await fetch(u,{signal:ctrl.signal,cache:"no-store",headers:{Accept:"application/json"}});
            if(!res.ok||res.redirected)throw Error("lookup");
            const data=await res.json();
            if(pendingScan!==ctrl||!mode.checked||search.value.trim()!==term)return;
            if(data.items.length===1&&data.items[0].barcode===term&&eligible(data.items[0])){
                const problem=choose(data.items[0],()=>{});if(problem)message(problem);
            }else picker.open(term);
        }catch(e){if(pendingScan===ctrl&&e.name!=="AbortError")picker.open(term);}
        finally{if(pendingScan===ctrl)pendingScan=null;}
    }
    search.addEventListener("keydown",e=>{if(e.key==="Enter"&&!e.isComposing){e.preventDefault();scan();}});
    supplier.addEventListener("change",reset);reference.addEventListener("change",reset);
    mode.addEventListener("change",toggle);lines.addEventListener("input",update);
    lines.addEventListener("click",e=>{const remove=e.target.closest("[data-remove]");if(remove){remove.closest("[data-row]").remove();update();}});
    form.addEventListener("submit",e=>{if(mode.checked&&(pendingScan||!update())){e.preventDefault();e.stopImmediatePropagation();message(pendingScan?form.dataset.scanPending:form.dataset.invalid);}},true);
    toggle();
})();
