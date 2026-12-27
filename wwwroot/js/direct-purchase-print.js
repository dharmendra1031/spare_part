// Keep the original POST/redirect/GET. A waiting tab opens on the user gesture;
// the fresh form sends the exact saved invoice URL through a one-time storage key.
(() => {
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
