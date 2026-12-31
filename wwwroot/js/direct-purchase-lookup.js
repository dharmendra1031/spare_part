(() => {
    const dialog=document.getElementById("direct-lookup-dialog"),form=document.getElementById("purchase-form");
    if(!dialog||!form)return;
    const el=key=>dialog.querySelector(key),query=el("[data-direct-query]"),body=el("[data-direct-results]"),
        status=el("[data-direct-status]"),prev=el("[data-direct-prev]"),next=el("[data-direct-next]"),
        mobileHead=el("[data-direct-mobile-head]"),title=document.getElementById("direct-lookup-title");
    let kind="store",page=1,request=null,opener=null;
    const invoiceUrl=dialog.dataset.invoiceUrl,invoiceHeads=Array.from(dialog.querySelectorAll?.("[data-direct-invoice-head]")||[]);
    const field=id=>document.getElementById(id);
    const invoiceFilters=el("[data-direct-invoice-filters]"),invoiceFields={partNo:field("direct-invoice-part"),from:field("direct-invoice-from"),to:field("direct-invoice-to")};
    function choose(row){
        if(!Number.isInteger(row.id)||row.id<=0)return;
        if(kind==="source"){
            const url=new URL(dialog.dataset.url,location.href);
            if(url.origin!==location.origin)return;
            url.searchParams.set("id",String(row.id));
            location.assign(url.href);return;
        }
        if(kind==="store"){
            field("DirectStoreId").value=String(row.id);
            field("direct-store-code").value=row.code??"";
            field("direct-store-name").value=row.name??"";
            const number=field("direct-transaction-number");
            if(number&&number.dataset.fixedNumber!=="true")number.value=row.nextInvoice??number.dataset.unconfigured;
        }else if(kind==="invoice"){
            const reference=field("Reference");
            if(!reference||!row.code)return;
            reference.value=row.code;
            reference.dispatchEvent(new Event("change",{bubbles:true}));
            dialog.close();
            if(!field("SupplierStock")?.checked)form.requestSubmit(field("return-load"));
            return;
        }else{
            const changed=field("SupplierId").value!==String(row.id);
            field("SupplierId").value=String(row.id);
            field("direct-supplier-code").value=row.code??"";
            field("direct-supplier-name").value=row.name??"";
            field("direct-supplier-mobile").value=row.mobile??"";
            if(changed){
                if(invoiceUrl&&field("Reference"))field("Reference").value="";
                field("SupplierId").dispatchEvent?.(new Event("change",{bubbles:true}));
            }
        }
        dialog.close();
    }
    async function load(){
        if(kind==="invoice" && Object.values(invoiceFields).some(input=>input && window.DateFields?.valid(input)===false))return;
        request?.abort();
        const controller=new AbortController();request=controller;
        body.replaceChildren();prev.disabled=next.disabled=true;status.hidden=false;status.textContent=dialog.dataset.loading;
        el("[data-direct-page]").textContent=String(page);
        try{
            const url=new URL(kind==="invoice"?invoiceUrl:dialog.dataset.url,location.href);
            if(kind==="invoice"){
                url.searchParams.set("supplierId",field("SupplierId").value);
                for(const [key,input] of Object.entries(invoiceFields))if(input&&input.value.trim())url.searchParams.set(key,input.value.trim());
            }else if(kind==="source")url.searchParams.set("lookup","true");
            else url.searchParams.set("kind",kind);
            url.searchParams.set("q",query.value.trim());url.searchParams.set("page",String(page));
            const res=await fetch(url,{signal:controller.signal,cache:"no-store",headers:{"Accept":"application/json"}});
            if(!res.ok||res.redirected)throw Error();
            const data=await res.json();
            if(request!==controller||!dialog.open)return;
            if(!Array.isArray(data.items))throw Error();
            for(const item of data.items){
                const tr=document.createElement("tr"),code=document.createElement("td"),button=document.createElement("button"),name=document.createElement("td");
                button.type="button";button.className="button secondary";button.textContent=item.code??"";code.append(button);
                name.textContent=item.name??"";tr.append(code,name);
                if(kind==="supplier"){const mobile=document.createElement("td");mobile.textContent=item.mobile??"";mobile.dir="ltr";tr.append(mobile);}
                if(kind==="invoice"||kind==="source"){for(const value of [item.date,item.total]){const cell=document.createElement("td");cell.textContent=value??"";cell.dir="ltr";tr.append(cell);}}
                tr.addEventListener("click",()=>choose(item));body.append(tr);
            }
            status.hidden=data.items.length>0;status.textContent=dialog.dataset.empty;
            prev.disabled=page<=1;next.disabled=!data.hasMore;
        }catch{
            if(request!==controller||controller.signal.aborted)return;
            status.hidden=false;status.textContent=dialog.dataset.error;prev.disabled=page<=1;
        }
    }
    form.querySelectorAll("[data-direct-lookup]").forEach(button=>button.addEventListener("click",()=>{
        const target=button.dataset.directLookup;
        if(target==="invoice"&&Number(field("SupplierId").value)<=0){form.querySelector('[data-direct-lookup="supplier"]').click();return;}
        kind=target;opener=button;page=1;query.value="";
        if(invoiceFilters)invoiceFilters.hidden=kind!=="invoice";
        for(const input of Object.values(invoiceFields))if(input){input.value="";window.DateFields?.refresh(input, true);}
        mobileHead.hidden=kind!=="supplier";invoiceHeads.forEach(x=>x.hidden=kind!=="invoice"&&kind!=="source");
        const codeHead=el("[data-direct-code-head]"),nameHead=el("[data-direct-name-head]");
        if(codeHead)codeHead.textContent=kind==="source"?dialog.dataset.sourceNumber:kind==="invoice"?dialog.dataset.invoiceNumber:dialog.dataset.codeLabel;
        if(nameHead)nameHead.textContent=kind==="source"?dialog.dataset.sourceSupplier:kind==="invoice"?dialog.dataset.invoiceReference:dialog.dataset.nameLabel;
        const amountHead=el("[data-direct-amount-head]");if(amountHead){amountHead.dataset.defaultLabel??=amountHead.textContent;amountHead.textContent=kind==="source"?dialog.dataset.sourceDetails:amountHead.dataset.defaultLabel;}
        title.textContent=kind==="source"?dialog.dataset.sourceTitle:kind==="invoice"?dialog.dataset.invoiceTitle:kind==="supplier"?dialog.dataset.supplierTitle:dialog.dataset.storeTitle;
        dialog.showModal();query.focus();load();
    }));
    el("[data-direct-close]").addEventListener("click",()=>dialog.close());
    el("[data-direct-go]").addEventListener("click",()=>{page=1;load();});
    for(const input of [query,...Object.values(invoiceFields)].filter(Boolean))input.addEventListener("keydown",event=>{if(event.key==="Enter"){event.preventDefault();page=1;load();}});
    prev.addEventListener("click",()=>{if(page>1){page--;load();}});
    next.addEventListener("click",()=>{if(!next.disabled){page++;load();}});
    dialog.addEventListener("close",()=>{request?.abort();opener?.focus();});
    if(invoiceUrl)field("Reference")?.addEventListener("keydown",e=>{
        if(e.key!=="Enter"||e.isComposing)return;
        e.preventDefault();
        if(field("SupplierStock")?.checked){field("supplier-return-search")?.focus();return;}
        if(Number(field("SupplierId").value)<=0){form.querySelector('[data-direct-lookup="supplier"]').click();return;}
        if(!field("Reference").value.trim()){form.querySelector('[data-direct-lookup="invoice"]').click();return;}
        form.requestSubmit(field("return-load"));
    });
    form.addEventListener("submit",event=>{
        if(!field("SupplierId")||!field("DirectStoreId"))return;
        if(Number(field("SupplierId").value)>0&&Number(field("DirectStoreId").value)>0)return;
        event.preventDefault();event.stopImmediatePropagation();
        form.querySelector('[data-direct-lookup="'+(Number(field("DirectStoreId").value)>0?"supplier":"store")+'"]').click();
    },true);
})();
