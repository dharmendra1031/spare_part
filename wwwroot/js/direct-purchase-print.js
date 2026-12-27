// Keep the original purchase form's POST/redirect/GET. Reserve a named tab on the
// user's Save & Print gesture, then navigate it only after a successful post.
(() => {
    const form=document.getElementById("purchase-form");
    if(!form)return;
    const key="keifac.directPurchase.printTab";
    const link=document.getElementById("direct-purchase-print-link");
    let pending=null;
    try{pending=sessionStorage.getItem(key);sessionStorage.removeItem(key);}catch{}
    const hasPending=typeof pending==="string"&&/^dp-print-[0-9a-f-]{36}$/i.test(pending);
    if(link?.dataset.autoPrint==="true"){
        const url=new URL(link.href,location.href);
        if(url.origin===location.origin){
            try{
                if(hasPending){
                    const tab=window.open("",pending);
                    if(tab){tab.location.replace(url.href);tab.opener=null;}
                }else window.open(url.href,"_blank","noopener");
            }catch{} // The visible Print invoice link remains usable if popups are blocked.
        }
    }else if(hasPending){
        // Failed validation/stock posting must not leave a blank printing tab open.
        try{
            const tab=window.open("",pending);
            if(tab&&tab.location.href==="about:blank")tab.close();
        }catch{}
    }
    form.addEventListener("submit",e=>{
        if(e.defaultPrevented||form.dataset.submitting||e.submitter?.name!=="print"||e.submitter.value!=="true")return;
        const token=form.querySelector('input[name="Token"]')?.value;
        if(!token||!/^[0-9a-f-]{36}$/i.test(token))return;
        const name="dp-print-"+token;
        try{
            sessionStorage.setItem(key,name);
            const tab=window.open("about:blank",name);
            if(!tab){sessionStorage.removeItem(key);return;}
            tab.document.title=form.dataset.printPending||"Preparing purchase invoice…";
            tab.document.body.textContent=tab.document.title;
        }catch{try{sessionStorage.removeItem(key);}catch{}}
    });
})();
