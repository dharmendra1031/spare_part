// Shared non-POS Save & Print. Save alone remains a normal form POST.
// The server returns the exact committed document and fresh entry URLs.
(()=>{
    const dialog=document.getElementById("erp-save-feedback");
    const link=document.querySelector("[data-transaction-print-link]");
    if(link&&(link.dataset.autoPrint==="true"||new URL(location.href).searchParams.get("printFallback")==="true"))
        document.documentElement.dataset.printFallback="true";
    const feedback=(kind,text)=>document.dispatchEvent(new CustomEvent("erp:save-feedback",{detail:{kind,text}}));
    const rejected=()=>dialog?.dataset.rejected||"Save rejected. Check the form.";
    const uncertain=()=>dialog?.dataset.uncertain||"Check History before retrying.";
    async function failure(response){
        const type=response.headers.get("Content-Type")||"";
        try{
            if(type.includes("application/json")){
                const data=await response.json();
                if(Array.isArray(data.errors)&&data.errors.length)return data.errors.join("\n");
            }else if(type.includes("text/html")){
                const html=new DOMParser().parseFromString(await response.text(),"text/html");
                const errors=[...html.querySelectorAll(".validation-summary-errors li,[data-erp-feedback-source='error'],.field-validation-error")]
                    .map(x=>x.textContent.trim()).filter(Boolean);
                if(errors.length)return [...new Set(errors)].join("\n");
            }else if(type.includes("text/plain")&&response.status>=400&&response.status<500)
                return (await response.text()).trim().slice(0,500)||null;
        }catch{}
        return null;
    }
    for(const form of document.querySelectorAll("form[data-save-print]"))form.addEventListener("submit",async e=>{
        if(e.defaultPrevented||e.submitter?.name!=="print"||e.submitter.value!=="true")return;
        e.preventDefault();
        if(form.dataset.submitting)return;
        const data=new URLSearchParams(new FormData(form));data.set("print","true");
        const token=data.get("Token");
        const buttons=[...form.querySelectorAll('button[type="submit"]')],disabled=buttons.map(b=>b.disabled);
        form.dataset.submitting="true";buttons.forEach(b=>b.disabled=true);
        let tab=null,navigating=false;
        try{tab=window.open("about:blank","_blank");}catch{}
        feedback("processing","");
        try{
            const response=await fetch(form.action,{method:"POST",body:data,
                headers:{"X-Requested-With":"XMLHttpRequest","Accept":"application/json"},redirect:"error",cache:"no-store"});
            if(!response.ok||!(response.headers.get("Content-Type")||"").includes("application/json")){
                const error=await failure(response);
                feedback(error||response.status>=400&&response.status<500?"error":"warning",error||
                    (response.status>=400&&response.status<500?rejected():uncertain()));
                return;
            }
            const saved=await response.json();
            if(!Number.isSafeInteger(saved.id)||saved.id<=0||typeof saved.token!=="string"||
                saved.token.toLowerCase()!==token?.toLowerCase()||!saved.printUrl||!saved.nextUrl)throw Error("Unconfirmed save");
            const pdf=new URL(saved.printUrl,location.href),next=new URL(saved.nextUrl,location.href);
            if(pdf.origin!==location.origin||next.origin!==location.origin)throw Error("Invalid route");
            let opened=false;
            if(tab&&!tab.closed){try{tab.opener=null;tab.location.replace(pdf.href);opened=true;tab=null;}catch{}}
            if(!opened)next.searchParams.set("printFallback","true");
            location.replace(next.href);navigating=true;
        }catch{feedback("warning",uncertain());}
        finally{
            if(tab&&!tab.closed)tab.close();
            if(!navigating){delete form.dataset.submitting;buttons.forEach((b,i)=>b.disabled=disabled[i]);}
        }
    });
})();
