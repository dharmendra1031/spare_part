// Confirm an earlier date with the existing user's credential. The password
// is never part of a sale; the server returns a protected invoice-specific approval.
(() => {
    function initializePosInvoiceDate(){
        const form=document.getElementById("sales-form"),date=document.getElementById("pos-sale-date");
        const dialog=document.getElementById("pos-invoice-date-dialog");
        if(!form||!date||!dialog||form.dataset.dateReady==="true")return;
        form.dataset.dateReady="true";
        const approval=document.getElementById("pos-date-approval"),password=document.getElementById("pos-date-password"),
            error=document.getElementById("pos-date-error"),confirm=document.getElementById("pos-date-confirm");
        let accepted=date.value,pending="",request=null;
        function setDate(value,notify=false){
            date.value=value;
            window.DateFields?.refresh(date,true);
            if(notify)date.dispatchEvent(new Event("change",{bubbles:true}));
        }
        function clear(){
            request?.abort();request=null;pending="";
            password.value="";password.disabled=true;confirm.disabled=false;error.hidden=true;
        }
        date.addEventListener("change",event=>{
            const chosen=date.value;
            if(chosen===accepted)return;
            if(chosen===date.max){accepted=chosen;approval.value="";return;}
            if(!chosen || chosen>date.max || chosen<date.min)return;
            event.stopImmediatePropagation();
            pending=chosen;
            setDate(accepted);
            error.hidden=true;password.disabled=false;password.value="";
            document.getElementById("pos-pending-invoice-date").textContent=chosen.split("-").reverse().join("-");
            if(!dialog.open)dialog.showModal();
            password.focus();
        },true);
        async function authorize(){
            if(request||!pending||!password.reportValidity())return;
            const current=new AbortController();request=current;confirm.disabled=true;error.hidden=true;
            const data=new FormData();
            for(const [key,value] of [["__RequestVerificationToken",form.querySelector('[name="__RequestVerificationToken"]').value],
                ["token",form.querySelector('[name="Token"]').value],["saleDate",pending],["password",password.value]])data.set(key,value);
            password.value="";
            try{
                const response=await fetch(dialog.dataset.url,{method:"POST",body:data,headers:{Accept:"application/json"},cache:"no-store",signal:current.signal});
                const result=await response.json();
                if(request!==current)return;
                if(!response.ok||typeof result.approval!=="string"||!result.approval){error.textContent=result.message||dialog.dataset.error;error.hidden=false;return;}
                accepted=pending;approval.value=result.approval;
                setDate(accepted,true);dialog.close();clear();
            }catch{
                if(request===current){error.textContent=dialog.dataset.error;error.hidden=false;}
            }finally{
                if(request===current){request=null;confirm.disabled=false;password.focus();}
            }
        }
        confirm.addEventListener("click",authorize);
        password.addEventListener("keydown",event=>{
            if(event.key==="Enter"&&!event.isComposing){event.preventDefault();if(!event.repeat)authorize();}
        });
        document.getElementById("pos-date-cancel").addEventListener("click",()=>{clear();dialog.close();});
        dialog.addEventListener("close",clear);
    }
    window.initializePosInvoiceDate=initializePosInvoiceDate;
    initializePosInvoiceDate();
})();
