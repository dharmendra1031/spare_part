// Keep the original POST/redirect/GET. A waiting tab opens on the user gesture;
// the fresh form sends the exact saved invoice URL through a one-time storage key.
(() => {
    // Direct Purchase has one POST and the returned document identity; no wait page,
    // cross-tab storage or preview modal. Open the tab on the actual user gesture.
    const direct=document.querySelector('form[data-direct-print="true"]');
    if(direct){
        const saved=document.getElementById("direct-purchase-print-link");
        if(saved?.dataset.printFallback==="true"||saved?.dataset.autoPrint==="true")
            document.documentElement.dataset.printFallback="true";
        const feedback=(kind,text)=>document.dispatchEvent(new CustomEvent("erp:save-feedback",{detail:{kind,text}}));
        direct.addEventListener("submit",async e=>{
            if(e.defaultPrevented||direct.dataset.submitting||e.submitter?.name!=="print"||e.submitter.value!=="true")return;
            e.preventDefault();
            const data=new URLSearchParams(new FormData(direct));data.set("print","true");
            const token=data.get("Token");
            const buttons=[...direct.querySelectorAll('button[type="submit"]')];
            const disabled=buttons.map(b=>b.disabled);direct.dataset.submitting="true";buttons.forEach(b=>b.disabled=true);
            let tab=null,navigating=false;
            try{tab=window.open("about:blank","_blank");}catch{}
            feedback("processing","");
            try{
                const response=await fetch(direct.action,{method:"POST",body:data,headers:{"X-Requested-With":"XMLHttpRequest","Accept":"application/json"},redirect:"error",cache:"no-store"});
                if(!response.ok){
                    let reason;
                    if(response.status>=400&&response.status<500){
                        try{const error=await response.json();reason=Array.isArray(error.errors)?error.errors.join("\n"):null;}catch{}
                        feedback("error",reason||direct.dataset.printRejected);
                    }else feedback("warning",direct.dataset.printUncertain);
                    return;
                }
                const saved=await response.json();
                if(!Number.isSafeInteger(saved.id)||saved.id<=0||!Number.isSafeInteger(saved.storeId)||saved.storeId<=0||
                   typeof saved.token!=="string"||saved.token.toLowerCase()!==token?.toLowerCase())throw Error("Unconfirmed save");
                const pdf=new URL(direct.dataset.directPdfUrl,location.href),next=new URL(direct.action,location.href);
                if(pdf.origin!==location.origin||next.origin!==location.origin)throw Error("Invalid route");
                pdf.searchParams.set("id",saved.id);pdf.searchParams.set("storeId",saved.storeId);pdf.searchParams.set("pdf","true");
                next.searchParams.set("storeId",saved.storeId);
                let opened=false;
                if(tab&&!tab.closed){try{tab.opener=null;tab.location.replace(pdf.href);opened=true;tab=null;}catch{}}
                if(!opened)next.searchParams.set("printFallback","true");
                location.replace(next.href);navigating=true;
            }catch{feedback("warning",direct.dataset.printUncertain);}
            finally{
                if(tab&&!tab.closed)tab.close();
                if(!navigating){delete direct.dataset.submitting;buttons.forEach((b,i)=>b.disabled=disabled[i]);}
            }
        });
        return;
    }
    const forms=[...document.querySelectorAll("form[data-print-wait-url]")];
    const key="keifac.directPurchase.pendingPrint",prefix="keifac.directPurchase.printResult.";
    const validToken=t=>typeof t==="string"&&/^[0-9a-f-]{36}$/i.test(t);
    const link=document.querySelector("[data-transaction-print-link],#direct-purchase-print-link");
    let pending=null;
    try{pending=sessionStorage.getItem(key);sessionStorage.removeItem(key);}catch{}
    const url=link?.dataset.autoPrint==="true"?new URL(link.href,location.href):null;
    const safeUrl=url?.origin===location.origin&&(!validToken(pending)||link.dataset.printToken?.toLowerCase()===pending.toLowerCase())?url.href:null;
    if(validToken(pending)){
        const resultKey=prefix+pending;
        try{
            localStorage.setItem(resultKey,JSON.stringify({url:safeUrl}));
            // If the operator closed the waiting tab, do not retain its result indefinitely.
            setTimeout(()=>{try{localStorage.removeItem(resultKey);}catch{}},90000);
        }catch{} // The visible Print invoice link remains the fallback.
    }else if(safeUrl){
        try{if(!window.open(safeUrl,"_blank","noopener"))document.documentElement.dataset.printFallback="true";}catch{document.documentElement.dataset.printFallback="true";}
    }
    for(const form of forms)form.addEventListener("submit",e=>{
        if(e.defaultPrevented||form.dataset.submitting||e.submitter?.name!=="print"||e.submitter.value!=="true")return;
        const token=form.querySelector('input[name="Token"]')?.value;
        if(!validToken(token))return;
        try{
            const waitUrl=new URL(form.dataset.printWaitUrl,location.href);
            waitUrl.searchParams.set("token",token);
            waitUrl.searchParams.set("lang",document.documentElement.lang==="ar"?"ar":"en");
            localStorage.removeItem(prefix+token);
            sessionStorage.setItem(key,token);
            if(!window.open(waitUrl.href,"_blank"))sessionStorage.removeItem(key);
        }catch{try{sessionStorage.removeItem(key);}catch{}}
    });
})();
