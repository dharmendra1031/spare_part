// Confirm one business date for the current user and branch session.
(() => {
    function initializePosInvoiceDate(){
        const form=document.getElementById("sales-form"),date=document.getElementById("pos-sale-date");
        const dialog=document.getElementById("pos-invoice-date-dialog");
        if(!form||!date||!dialog||form.dataset.dateReady==="true")return;
        form.dataset.dateReady="true";
        const approval=document.getElementById("pos-date-approval"),password=document.getElementById("pos-date-password"),
            error=document.getElementById("pos-date-error"),confirm=document.getElementById("pos-date-confirm"),
            today=document.getElementById("pos-date-today");
        let accepted=date.value,pending="",request=null,wasToday=accepted===date.max;
        function setDate(value,notify=false){
            date.value=value;
            if(today)today.hidden=value>=date.max;
            window.DateFields?.refresh(date,true);
            if(notify)date.dispatchEvent(new Event("change",{bubbles:true}));
        }
        function clear(){
            request?.abort();request=null;pending="";
            delete form.dataset.dateChanging;
            password.value="";password.disabled=true;confirm.disabled=false;error.hidden=true;
        }
        function prompt(chosen){
            pending=chosen;
            error.hidden=true;password.disabled=false;password.value="";
            document.getElementById("pos-pending-invoice-date").textContent=chosen.split("-").reverse().join("-");
            if(!dialog.open)dialog.showModal();
            password.focus();
        }
        function payload(chosen,secret){
            const data=new FormData();
            for(const [key,value] of [["__RequestVerificationToken",form.querySelector('[name="__RequestVerificationToken"]').value],
                ["token",form.querySelector('[name="Token"]').value],["saleDate",chosen],["password",secret]])data.set(key,value);
            return data;
        }
        async function returnToday(){
            if(request)return;
            const chosen=date.max;
            // The midnight clock can advance a normal invoice without a server reset.
            if(wasToday){accepted=chosen;setDate(chosen,true);return;}
            const current=new AbortController();request=current;form.dataset.dateChanging="true";
            if(today)today.disabled=true;
            try{
                const response=await fetch(dialog.dataset.url,{method:"POST",body:payload(chosen,""),headers:{Accept:"application/json"},cache:"no-store",signal:current.signal});
                const result=await response.json();
                if(request!==current)return;
                if(!response.ok||result.approval!=="")throw Error("date reset failed");
                accepted=chosen;wasToday=true;approval.value="";setDate(accepted,true);
            }catch{
                const saleError=document.getElementById("sale-error");
                if(request===current&&saleError){saleError.textContent=dialog.dataset.error;saleError.hidden=false;}
            }finally{
                if(request===current){request=null;delete form.dataset.dateChanging;if(today)today.disabled=false;}
            }
        }
        date.addEventListener("change",event=>{
            const chosen=date.value;
            if(chosen===accepted)return;
            if(!chosen || chosen>date.max || chosen<date.min)return;
            event.stopImmediatePropagation();
            setDate(accepted);
            if(chosen===date.max){void returnToday();return;}
            prompt(chosen);
        },true);
        today?.addEventListener("click",returnToday);
        async function authorize(){
            if(request||!pending||!password.reportValidity())return;
            const current=new AbortController();request=current;confirm.disabled=true;error.hidden=true;
            const data=payload(pending,password.value);
            password.value="";
            try{
                const response=await fetch(dialog.dataset.url,{method:"POST",body:data,headers:{Accept:"application/json"},cache:"no-store",signal:current.signal});
                const result=await response.json();
                if(request!==current)return;
                if(!response.ok||typeof result.approval!=="string"||!result.approval){error.textContent=result.message||dialog.dataset.error;error.hidden=false;return;}
                accepted=pending;wasToday=false;approval.value=result.approval;
                setDate(accepted,true);dialog.close();clear();
            }catch{
                if(request===current){error.textContent=dialog.dataset.error;error.hidden=false;}
            }finally{
                if(request===current){request=null;confirm.disabled=false;password.focus();}
            }
        }
        window.requirePosInvoiceDateApproval=(expired=false)=>{
            if(document.getElementById("sales-form")!==form)return false;
            if(expired)approval.value="";
            if(form.dataset.oldBatteryBuying==="true"||accepted>=date.max||approval.value)return false;
            prompt(accepted);return true;
        };
        confirm.addEventListener("click",authorize);
        password.addEventListener("keydown",event=>{
            if(event.key==="Enter"&&!event.isComposing){event.preventDefault();if(!event.repeat)authorize();}
        });
        document.getElementById("pos-date-cancel").addEventListener("click",()=>{clear();dialog.close();});
        dialog.addEventListener("close",clear);
        setDate(accepted);
        window.requirePosInvoiceDateApproval();
    }
    window.initializePosInvoiceDate=initializePosInvoiceDate;
    initializePosInvoiceDate();
})();
