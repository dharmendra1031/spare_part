// One POS submit handler for sales and standalone old-battery cash receipts.
(() => {
    function initializePosSave(){
    const form=document.getElementById("sales-form");
    if(!form||!window.fetch||!window.FormData||form.dataset.saveReady==="true")return;
    form.dataset.saveReady="true";
    const error=document.getElementById("sale-error");
    const show=message=>{error.textContent=message;error.hidden=false;};
    // Refresh the server-rendered workspace after commit; never resubmit on refresh failure.
    async function nextCounter(next,id){
        if(form.dataset.counterPos!=="true" || !window.initializePosSales || !window.initializePosInvoiceHistory || !window.initializePosClock || !window.DOMParser) return false;
        const response=await fetch(next.href,{headers:{Accept:"text/html"},cache:"no-store"});
        if(!response.ok || response.redirected)return false;
        const page=new window.DOMParser().parseFromString(await response.text(),"text/html");
        const current=document.getElementById("main-content"),fresh=page.getElementById("main-content");
        const bill=fresh?.querySelector("#sales-form");
        if(!current || !current.contains(form) || !bill || bill.dataset.counterPos!=="true" || bill.dataset.savedInvoiceId!==String(id) || bill.dataset.counterReady!=="true" || page.documentElement.lang!==document.documentElement.lang || page.documentElement.dir!==document.documentElement.dir || !!page.getElementById("pos-find-invoice")!==!!document.getElementById("pos-find-invoice"))return false;
        for(const key of ["pos-branch-code","pos-terminal-code"]){
            if(!page.getElementById(key)?.textContent || page.getElementById(key).textContent!==document.getElementById(key)?.textContent)return false;
        }
        if(page.querySelector(".pos-counter-meta > div:last-child strong")?.textContent!==document.querySelector(".pos-counter-meta > div:last-child strong")?.textContent)return false;
        const token=bill.querySelector('[name="Token"]')?.value;
        const csrf=bill.querySelector('[name="__RequestVerificationToken"]')?.value;
        if(!token || !csrf || token===form.querySelector('[name="Token"]')?.value || bill.querySelector("#terminal")?.value!==form.querySelector("#terminal")?.value)return false;
        fresh.querySelectorAll("script").forEach(script=>script.remove());
        const nodes=Array.from(fresh.childNodes,node=>document.importNode(node,true));
        const $=window.jQuery;
        if($?.fn?.select2){
            for(const select of current.querySelectorAll("select.select2-hidden-accessible")) $(select).select2("destroy");
            $(current).empty();
        }
        current.replaceChildren(...nodes);
        window.history.replaceState(null,"",next.href);
        window.initializeSearchSelects?.(current);
        window.initializePosClock();
        window.initializePosSales();
        window.initializePosInvoiceDate?.();
        window.initializePosInvoiceHistory();
        initializePosSave();
        document.getElementById("sale-catalog-search")?.focus();
        return true;
    }
    form.addEventListener("submit",async event=>{
        if(event.defaultPrevented)return;
        event.preventDefault();
        if(form.dataset.submitting||form.dataset.historyBound==="true"||form.dataset.dateChanging==="true"||document.getElementById("pos-invoice-date-dialog")?.open||window.requirePosInvoiceDateApproval?.())return;
        const submitter=event.submitter;
        if(submitter?.disabled)return;
        const buying=form.dataset.oldBatteryBuying==="true";
        const buttons=[...form.querySelectorAll("[data-sale-submit]")], prior=buttons.map(b=>b.disabled);
        if(buying&&buttons.every(b=>b.disabled))return;
        const panel=buying?document.getElementById("pos-exchange-panel"):null;
        const payload=buying?new FormData():new FormData(form);
        if(buying){
            // Send unit price and quantity separately; the server calculates the payout.
            for(const [name,value] of [
                ["__RequestVerificationToken",form.querySelector('[name="__RequestVerificationToken"]').value],
                ["Token",document.getElementById("pos-old-battery-token").value],
                ["BranchId",panel.dataset.branch],["TerminalId",document.getElementById("terminal").value],
                ["Quantity",document.getElementById("pos-exchange-quantity").value],
                ["UnitPrice",document.getElementById("pos-exchange-rate").value],
                ["Brand",document.getElementById("pos-exchange-brand").value.trim()],
                ["Model",document.getElementById("pos-exchange-model").value.trim()]
            ])payload.set(name,value);
        }else if(submitter?.name)payload.set(submitter.name,submitter.value);
        let popup=null;
        const printRequested=submitter?.name==="print" && submitter.value==="true";
        if(printRequested){
            try{popup=window.open("about:blank","_blank");if(popup)popup.opener=null;}catch{}
        }
        form.dataset.submitting="true";form.inert=true;
        buttons.forEach(b=>b.disabled=true);error.hidden=true;
        let saved=false;
        try{
            const response=await fetch(buying?panel.dataset.url:form.action,{method:"POST",body:payload,headers:{"X-Pos-Submit":"1",Accept:"application/json"},cache:"no-store"});
            if(response.redirected||!response.headers.get("content-type")?.includes("application/json"))throw Error("unexpected response");
            const result=await response.json();
            if(!response.ok){
                show(buying?result.message||panel.dataset.error:Array.isArray(result.errors)&&result.errors.length?result.errors.join(" "):form.dataset.saveError);
                if(result.dateApprovalRequired===true){form.inert=false;window.requirePosInvoiceDateApproval?.(true);}
                return;
            }
            if(!Number.isInteger(result.id)||result.id<=0)throw Error("missing document");
            if(buying){
                if(typeof result.nextToken!=="string"||!result.nextToken||!result.number)throw Error("missing receipt");
                saved=true;
                document.getElementById("pos-old-battery-token").value=result.nextToken;
                document.getElementById("pos-old-battery-message").textContent=panel.dataset.saved+" "+result.number;
                const link=document.getElementById("pos-old-battery-receipt");
                link.hidden=true;
                // Receipt printing is post-commit, never a repeat payout.
                try{
                    if(result.receiptUrl){
                        const url=new URL(result.receiptUrl,location.href);
                        if(url.origin===location.origin){
                            link.href=url.href;link.hidden=false;
                            if(popup&&!popup.closed){popup.location.replace(url.href);popup=null;}
                        }
                    }
                }catch{}
                document.getElementById("pos-exchange-enabled").checked=false;
                document.getElementById("pos-exchange-quantity").value="1";
                for(const id of ["pos-exchange-rate","pos-exchange-brand","pos-exchange-model"])
                    document.getElementById(id).value="";
                return;
            }
            if(!result.invoiceUrl||!result.nextUrl)throw Error("missing invoice");
            const invoice=new URL(result.invoiceUrl,location.href),next=new URL(result.nextUrl,location.href);
            if(invoice.origin!==location.origin||next.origin!==location.origin)throw Error("invalid destination");
            saved=true;
            if(printRequested && popup && !popup.closed){
                try{
                    // Submit the existing protected print POST directly in the reserved tab.
                    // Never navigate through invoice Details on the successful Save & Print path.
                    const url=new URL(result.printUrl,location.href);
                    const token=payload.get("__RequestVerificationToken");
                    if(!result.printUrl || url.origin!==location.origin || typeof token!=="string" || !token)
                        throw Error("print destination unavailable");
                    const printForm=popup.document.createElement("form");
                    printForm.method="POST";printForm.action=url.href;printForm.target="_self";
                    for(const [name,value] of [["id",String(result.id)],["__RequestVerificationToken",token]]){
                        const field=popup.document.createElement("input");
                        field.type="hidden";field.name=name;field.value=value;printForm.appendChild(field);
                    }
                    popup.document.body.appendChild(printForm);
                    printForm.submit();
                }catch{
                    // Invoice is already committed; the original saved-bill link remains available on the next POS page.
                    try{popup.close();}catch{}
                }
            }
            try{if(await nextCounter(next,result.id))return;}catch{/* committed; recover through GET only */}
            location.replace(next.href);
        }catch{show(buying?panel.dataset.error:form.dataset.saveError);}
        finally{
            if(!saved||buying){
                try{if(popup&&!popup.closed)popup.close();}catch{}
                delete form.dataset.submitting;form.inert=false;
                buttons.forEach((b,i)=>b.disabled=prior[i]);
                if(buying)form.dispatchEvent(new Event("input"));
            }
        }
    });
    }
    window.initializePosSave=initializePosSave;
    initializePosSave();
})();
