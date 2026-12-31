(() => {
    function initializePosInvoiceHistory(){
    const dialog=document.getElementById("pos-invoice-dialog");
    if(!dialog)return;
    const open=document.getElementById("pos-find-invoice"), close=document.getElementById("pos-invoice-close");
    const quick=document.getElementById("pos-previous-query");
    const query=document.getElementById("pos-invoice-query"), search=document.getElementById("pos-invoice-search");
    const customer=document.getElementById("pos-invoice-name"),mobile=document.getElementById("pos-invoice-mobile");
    const extraFields={partNo:document.getElementById("pos-invoice-part"),serialNo:document.getElementById("pos-invoice-serial"),
        from:document.getElementById("pos-invoice-from"),to:document.getElementById("pos-invoice-to")};
    const results=document.getElementById("pos-invoice-results"),message=document.getElementById("pos-invoice-message");
    const form=document.getElementById("sales-form"),catalog=document.getElementById("sale-catalog");
    const slots=["customer","lines","summary"].map(name=>({name,node:document.getElementById("pos-historical-"+name)}));
    const number=document.getElementById("pos-current-invoice-number"),count=document.getElementById("sale-count");
    if(!form||!number||!count||!open||form.dataset.historyReady==="true")return;
    form.dataset.historyReady="true";
    let request,sequence=0,page=1,lastQuery={},previousNumber="",previousCount="",postedNotice="",saving=false;
    let hidden=new Map(), priorCatalogInert=false;
    function hide(node){if(!node||hidden.has(node))return;hidden.set(node,{hidden:node.hidden,inert:node.inert});node.hidden=true;node.inert=true;}
    function bindInvoice(fragment){
        if(form.isConnected===false || form.dataset.submitting || slots.some(s=>!s.node))return false;
        const templates=slots.map(s=>fragment.querySelector("template[data-history-"+s.name+"]"));
        if(templates.some(t=>!t))return false;
        const invoice=fragment.querySelector("template[data-history-number]"),items=fragment.querySelector("template[data-history-count]");
        if(!invoice||!items)return false;
        if(form.dataset.historyBound!=="true"){
            previousNumber=number.textContent;previousCount=count.textContent;priorCatalogInert=catalog?.inert??false;
            form.dataset.historyBound="true";
            hide(form.querySelector(".pos-customer-fields"));
            hide(form.querySelector(".pos-sale-type"));
            hide(form.querySelector(".pos-cart-head"));hide(document.getElementById("sale-lines"));
            for(const node of [...slots[2].node.parentElement.children])if(!slots.some(slot=>slot.node===node)&&!node.classList.contains("pos-panel-heading"))hide(node);
            if(catalog)catalog.inert=true;
        }
        slots.forEach((s,i)=>{s.node.replaceChildren(templates[i].content.cloneNode(true));s.node.hidden=false;});
        number.textContent=invoice.content.textContent.trim();count.textContent=items.content.textContent.trim();
        if(postedNotice){const notice=document.createElement("p");notice.className="notice";notice.setAttribute("role","status");notice.textContent=postedNotice;slots[2].node.prepend(notice);postedNotice="";}
        dialog.close();slots[0].node.querySelector("[data-history-resume]")?.focus();return true;
    }
    function resume(){
        if(form.dataset.historyBound!=="true")return;
        for(const slot of slots){slot.node.hidden=true;slot.node.replaceChildren();}
        for(const [node,prior] of hidden){node.hidden=prior.hidden;node.inert=prior.inert;}hidden.clear();
        number.textContent=previousNumber;count.textContent=previousCount;
        if(catalog)catalog.inert=priorCatalogInert;
        delete form.dataset.historyBound;
        form.dispatchEvent(new Event("input",{bubbles:true}));
        (quick||open).focus();
    }
    slots[0].node?.addEventListener("click",e=>{
        if(e.target.closest("[data-history-resume]"))resume();
        else if(e.target.closest("[data-history-find]"))openLookup();
    });
    form?.addEventListener("submit",e=>{if(form.dataset.historyBound==="true"){e.preventDefault();e.stopImmediatePropagation();}},true);
    form?.addEventListener("keydown",e=>{if(form.dataset.historyBound==="true" && /^F\d+$/.test(e.key)){e.preventDefault();e.stopImmediatePropagation();}},true);
    function status(text){message.textContent=text;message.hidden=!text;}
    async function load(kind,params,autoOpen=false){
        request?.abort();request=new AbortController();const seq=++sequence;
        results.replaceChildren();status(dialog.dataset.loading);
        try {
            const url=new URL(kind==="list"?dialog.dataset.searchUrl:dialog.dataset.detailUrl,location.origin);
            for(const [key,value] of Object.entries(params))url.searchParams.set(key,String(value));
            const response=await fetch(url,{headers:{Accept:"text/html"},signal:request.signal,cache:"no-store"});
            if(!response.ok || response.redirected)throw Error("invoice");
            const html=await response.text();
            if(seq!==sequence || form.isConnected===false || !dialog.open)return;
            // Razor encodes invoice/customer data. Only accept the expected same-origin partial.
            const template=document.createElement("template");template.innerHTML=html;
            if(!template.content.querySelector(kind==="list"?"[data-pos-history-list]":"[data-pos-history-detail]"))throw Error("invoice");
            if(kind==="list"&&autoOpen&&params.invoiceNo&&!template.content.querySelector('[data-invoice-extras="true"]')){
                const exact=[...template.content.querySelectorAll("[data-pos-invoice-number]")].filter(b=>b.dataset.posInvoiceNumber.trim().toUpperCase()===params.invoiceNo.trim().toUpperCase());
                if(exact.length===1){await load("detail",{id:exact[0].dataset.posInvoiceId});return;}
            }
            if(kind==="detail"&&bindInvoice(template.content))return;
            results.replaceChildren(template.content);status("");
        }catch(e){if(seq===sequence && e.name!=="AbortError" && dialog.open)status(dialog.dataset.error);}
    }
    function find(wanted=1,autoOpen=false){
        if(saving || Object.values(extraFields).some(input=>input && window.DateFields?.valid(input)===false))return;
        page=wanted;
        lastQuery={invoiceNo:query.value.trim(),customerName:customer.value.trim(),mobileNo:mobile.value.trim()};
        for(const [key,field] of Object.entries(extraFields))if(field)lastQuery[key]=field.value.trim();
        load("list",{...lastQuery,page},autoOpen);
    }
    function restore(wanted){
        query.value=lastQuery.invoiceNo;
        customer.value=lastQuery.customerName;
        mobile.value=lastQuery.mobileNo;
        for(const [key,field] of Object.entries(extraFields))if(field){field.value=lastQuery[key]||"";window.DateFields?.refresh(field, true);}
        find(wanted);
    }
    function openLookup(){
        if(form.isConnected===false || form.dataset.submitting)return;
        const term=quick?.value.trim()||"";
        const phone=/^[0-9]{8}$/.test(term);
        query.value=phone?"":term;
        mobile.value=phone?term:"";
        customer.value="";
        for(const field of Object.values(extraFields))if(field){field.value="";window.DateFields?.refresh(field, true);}
        dialog.showModal();find(1,true);query.focus();
    }
    if(open.posHistoryHandler)open.removeEventListener("click",open.posHistoryHandler);
    open.posHistoryHandler=openLookup;
    open.addEventListener("click",openLookup);
    // Reuse the same branch-authorized historical invoice renderer from customer quick views.
    form.addEventListener("pos:bind-invoice",e=>{
        const id=e.detail?.id;
        if(form.isConnected===false || form.dataset.submitting || !Number.isSafeInteger(id) || id<=0)return;
        postedNotice=typeof e.detail?.notice==="string"?e.detail.notice:"";
        if(!dialog.open)dialog.showModal();
        load("detail",{id});
    });

    quick?.addEventListener("keydown",e=>{if(e.key==="Enter"){e.preventDefault();e.stopPropagation();if(!e.repeat)openLookup();}});
    close.addEventListener("click",()=>{if(!saving)dialog.close();});
    dialog.addEventListener("cancel",e=>{if(saving)e.preventDefault();});
    dialog.addEventListener("close",()=>{++sequence;request?.abort();results.replaceChildren();status("");if(form?.dataset.historyBound==="true")slots[0].node.querySelector("[data-history-resume]")?.focus();else (quick||open).focus();});
    search.addEventListener("click",()=>find(1,true));
    for(const field of [query,customer,mobile,...Object.values(extraFields)].filter(Boolean))field.addEventListener("keydown",e=>{if(e.key==="Enter"){e.preventDefault();find(1,true);}});
    // Calculate the exact three-decimal payment difference for the selected
    // line (matching SQL discount and VAT rounding). This is only a preview;
    // Save confirms this amount and the server independently recalculates it.
    function settlementAmount(row){
        const battery=row.querySelector("[data-history-battery]");
        if(!battery?.checked)return 0n;
        const line=row.querySelector("[data-history-battery-line]");
        const selected=line?.tagName==="SELECT"?line.selectedOptions[0]:line;
        if(!selected?.value)return null;
        const money=value=>globalThis.ErpFils.pos(value||"0");
        const original=money(row.dataset.originalCredit);
        const price=money(row.querySelector("[data-history-battery-price]").value);
        const mode=row.querySelector("[data-history-battery-mode]").value;
        if(price===null||original===null||!mode)return null;
        const revised=mode==="0"?price:0n;
        if(original===revised)return 0n;
        const net=money(selected.dataset.net),tax=money(selected.dataset.tax),rate=money(selected.dataset.rate);
        const total=money(row.dataset.total),paid=money(row.dataset.paid);
        if(net===null||tax===null||rate===null||total===null||paid===null)return null;
        const newNet=net+original-revised;
        if(newNet<0n)return null;
        const newTax=(newNet*rate+50000n)/100000n;
        const newTotal=total-net-tax+newNet+newTax;
        if(newTotal<=0n)return null;
        return paid===total||paid>newTotal?newTotal-paid:0n;
    }
    function updateExtras(row){
        if(!row||row.dataset.locked==="true")return;
        const battery=row.querySelector("[data-history-battery]");
        const price=row.querySelector("[data-history-battery-price]");
        const mode=row.querySelector("[data-history-battery-mode]");
        const line=row.querySelector("select[data-history-battery-line]");
        const commission=row.querySelector("[data-history-commission]");
        const commissionMode=row.querySelector("[data-history-commission-mode]");
        if(battery&&row.dataset.batteryLocked!=="true"){
            price.disabled=!battery.checked;
            mode.disabled=!battery.checked;
            if(line){line.hidden=!battery.checked;line.disabled=!battery.checked;}
        }
        if(commission&&commissionMode)commissionMode.disabled=!(Number(commission.value)>0);
        const settlement=row.querySelector("[data-history-settlement]");
        const delta=settlementAmount(row);
        if(settlement){
            settlement.hidden=delta===null||delta===0n;
            if(!settlement.hidden){
                const label=delta<0n?dialog.dataset.extrasRefund:dialog.dataset.extrasCollect;
                settlement.querySelector("[data-history-settlement-amount]").textContent=label+" "+globalThis.ErpFils.format(delta<0n?-delta:delta)+" KD";
            }
        }
    }
    function extrasChanged(e){
        if(e.target.matches("[data-history-battery],[data-history-battery-price],[data-history-battery-mode],[data-history-battery-line],[data-history-commission]"))
            updateExtras(e.target.closest("[data-invoice-extras]"));
    }
    results.addEventListener("input",extrasChanged);
    results.addEventListener("change",extrasChanged);
    async function saveExtras(row,button){
        if(saving||!row||row.dataset.locked==="true")return;
        const token=form.querySelector('input[name="__RequestVerificationToken"]')?.value;
        if(!token){status(dialog.dataset.extrasError);return;}
        const battery=row.querySelector("[data-history-battery]");
        const price=row.querySelector("[data-history-battery-price]");
        const commission=row.querySelector("[data-history-commission]");
        const line=row.querySelector("[data-history-battery-line]");
        const mode=row.querySelector("[data-history-battery-mode]");
        const commissionMode=row.querySelector("[data-history-commission-mode]");
        const delta=settlementAmount(row);
        const settlementMode=row.querySelector("[data-history-settlement-mode]");
        if(delta===null || (delta!==0n&&!settlementMode?.value) || (battery.checked&&!price.checkValidity()) || (commission&&!commission.checkValidity()) ||
          (battery.checked&&!line?.value) || (battery.checked&&Number(price.value)>0&&!mode.value) ||
          (commission&&Number(commission.value)>0&&!commissionMode.value)){
            status(dialog.dataset.extrasError);return;
        }
        const data=new FormData();
        data.set("__RequestVerificationToken",token);
        data.set("InvoiceId",row.dataset.invoiceId);data.set("Version",row.dataset.version);
        data.set("ExpectedTotal",row.dataset.total);data.set("ExpectedPaid",row.dataset.paid);
        data.set("ExpectedSettlement",globalThis.ErpFils.format(delta));
        if(delta!==0n)data.set("SettlementPaymentTypeId",settlementMode.value);
        data.set("OldBatteryReceived",String(battery.checked));
        data.set("OldBatteryPrice",battery.checked?(price.value||"0"):"0");
        if(battery.checked&&line?.value)data.set("OldBatteryLineId",line.value);
        if(battery.checked&&mode.value)data.set("OldBatteryPaymentTypeId",mode.value);
        if(commission){data.set("Commission",commission.value||"0");if(commissionMode.value)data.set("CommissionPaymentTypeId",commissionMode.value);}
        saving=true;button.disabled=true;results.inert=true;close.disabled=true;search.disabled=true;
        status(dialog.dataset.loading);
        try{
            const response=await fetch(dialog.dataset.extrasUrl,{method:"POST",body:data,headers:{Accept:"application/json"}});
            const json=await response.json();
            if(!response.ok||!json.saved){status(json.message||dialog.dataset.extrasError);return;}
            // Keep the same list/pagination and load authoritative new amounts.
            await load("list",{...lastQuery,page});
            status(json.message);
        }catch{status(dialog.dataset.extrasUncertain);}
        finally{saving=false;button.disabled=false;results.inert=false;close.disabled=false;search.disabled=false;}
    }
    results.addEventListener("click",e=>{
        const save=e.target.closest("[data-history-extras-save]");
        if(save){saveExtras(save.closest("[data-invoice-extras]"),save);return;}
        if(saving)return;
        const item=e.target.closest("[data-pos-invoice-id]"),next=e.target.closest("[data-pos-history-page]");
        if(item)load("detail",{id:item.dataset.posInvoiceId});
        else if(next&&!next.disabled){restore(Number(next.dataset.posHistoryPage));}
        else if(e.target.closest("[data-pos-history-back]")){restore(page);}
    });
    }
    window.initializePosInvoiceHistory=initializePosInvoiceHistory;
    initializePosInvoiceHistory();
})();
