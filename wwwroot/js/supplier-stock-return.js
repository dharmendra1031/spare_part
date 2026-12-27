(() => {
    const form=document.getElementById("purchase-form"),mode=document.getElementById("SupplierStock");
    if(!form||!mode)return;
    const supplier=document.getElementById("SupplierId"),reference=document.getElementById("Reference"),
        lines=document.getElementById("supplier-return-lines"),search=document.getElementById("supplier-return-search"),
        error=document.getElementById("return-error"),note=document.getElementById("Note"),save=document.getElementById("return-save");
    const fixed=(value,scale)=>{const [whole,fraction=""]=String(value).split(".");return BigInt(whole||"0")*10n**BigInt(scale)+BigInt(fraction.padEnd(scale,"0").slice(0,scale));};
    const display=n=>String(n/1000n)+"."+String(n%1000n).padStart(3,"0");
    const rounded=(rate,qty,scale)=>(fixed(rate,scale)*qty+(10n**BigInt(scale))/2n)/10n**BigInt(scale);
    const message=s=>{error.textContent=s;error.hidden=!s;};
    function update(){
        let net=0n,tax=0n,sale=0n,valid=true;
        [...lines.rows].forEach((r,i)=>{
            const qty=r.querySelector("[data-qty]");r.querySelector("[data-seq]").textContent=String(i+1);
            r.querySelector("[data-product-id]").name="Lines["+i+"].ProductId";qty.name="Lines["+i+"].Quantity";
            if(!qty.validity.valid||!/^\d+(?:\.\d{0,3})?$/.test(qty.value)){valid=false;r.querySelector("[data-line-total]").textContent="—";return;}
            const q=fixed(qty.value,3),n=rounded(r.dataset.cost,q,9),t=rounded(r.dataset.tax,q,9);
            net+=n;tax+=t;sale+=rounded(r.dataset.sale,q,3);r.querySelector("[data-line-total]").textContent=display(n+t);
        });
        for(const [key,value] of [["net",net],["tax",tax],["total",net+tax],["sale",sale]]){
            form.querySelector(".direct-totals-footer [data-"+key+"]").textContent=valid?display(value):"—";
        }
        form.querySelector("[data-return-net]").value=valid?display(net):"—";
        form.querySelector("[data-return-sale]").value=valid?display(sale):"—";
        document.getElementById("ConfirmedTotal").value=valid?display(net+tax):"0.000";
        return valid&&net+tax>0n&&lines.rows.length>0;
    }
    function reset(){lines.replaceChildren();update();message("");}
    function toggle(){
        form.querySelectorAll("[data-stock-mode]:not(#return-error)").forEach(x=>x.hidden=!mode.checked);
        reference.required=!mode.checked;note.required=mode.checked;
        document.getElementById("return-invoice-hint").hidden=mode.checked;
        document.getElementById("return-load").hidden=mode.checked;
        if(!mode.checked)reset();
        if(mode.checked)update();
    }
    const picker=createInventoryItemPicker({
        url:()=>{const u=new URL(form.dataset.productUrl,location.origin);u.searchParams.set("supplierId",supplier.value);if(reference.value.trim())u.searchParams.set("reference",reference.value.trim());return u.href;},
        describe:x=>({barcode:x.barcode,brand:x.brand,name:x.name,unit:x.unit,cost:Number(x.cost).toFixed(3),stock:x.stock,sale:x.sale,blocked:Number(x.stock)<=0,out:Number(x.stock)<=0}),
        choose:(x,close)=>{
            if([...lines.rows].some(r=>Number(r.dataset.id)===x.id))return form.dataset.duplicate;
            if(lines.rows.length>=100)return form.dataset.invalid;
            const tr=document.createElement("tr");Object.assign(tr.dataset,{row:"",id:String(x.id),cost:x.cost,tax:x.tax,sale:x.sale,stock:x.stock});
            const td=(value)=>{const c=document.createElement("td");c.textContent=value??"—";tr.append(c);return c;};
            td("").dataset.seq="";td(x.barcode);td(x.brand);td(x.name);td(x.unit);td(x.stock);
            const qcell=td(""),id=document.createElement("input"),qty=document.createElement("input");
            id.type="hidden";id.dataset.productId="";id.value=String(x.id);
            qty.type="number";qty.dataset.qty="";qty.required=true;qty.min="0.001";qty.max=x.stock;
            const pcs=String(x.unit).toUpperCase()==="PCS"||String(x.unitCode).toUpperCase()==="PCS";
            qty.step=pcs?"1":"0.001";if(pcs)qty.min="1";qty.value=pcs?"1":String(Math.min(1,Number(x.stock)));
            qcell.append(id,qty);td(Number(x.cost).toFixed(3));td(x.sale);td("0.000").dataset.lineTotal="";
            const remove=document.createElement("button");remove.type="button";remove.className="button secondary";remove.dataset.remove="";remove.textContent="×";td("").append(remove);
            lines.append(tr);update();message("");close();qty.focus();return null;
        }
    });
    function open(){if(Number(supplier.value)<=0){message(form.dataset.noSupplier);form.querySelector('[data-direct-lookup="supplier"]').click();return;}picker.open(search.value.trim());}
    document.getElementById("supplier-return-add").addEventListener("click",open);
    search.addEventListener("keydown",e=>{if(e.key==="Enter"){e.preventDefault();open();}});
    supplier.addEventListener("change",reset);reference.addEventListener("change",reset);
    mode.addEventListener("change",toggle);lines.addEventListener("input",update);
    lines.addEventListener("click",e=>{const remove=e.target.closest("[data-remove]");if(remove){remove.closest("tr").remove();update();}});
    form.addEventListener("submit",e=>{if(mode.checked&&!update()){e.preventDefault();e.stopImmediatePropagation();message(form.dataset.invalid);}},true);
    toggle();
})();
