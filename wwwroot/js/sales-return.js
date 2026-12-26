// Informational preview only; the server recalculates and validates every return before posting.
(() => {
    function initializeSalesReturn(form=document.querySelector("[data-return-preview]")){
    if(!form||form.dataset.returnReady==="true")return;
    form.dataset.returnReady="true";
    const fils=globalThis.ErpFils || require("./fils.js");
    const milli=fils.returned;
    function allocate(amount,quantity,cumulative){
        const numerator=amount*cumulative;
        const whole=numerator/quantity,remainder=numerator%quantity;
        return whole+(remainder*2n>=quantity?1n:0n);
    }
    const format=fils.format;
    const rows=[...form.querySelectorAll("[data-return-line]")], total=form.querySelector("[data-return-total]");
    function refresh(){
        let sum=0n, valid=true;
        for(const row of rows){
            const qty=row.querySelector("[data-return-qty]"), output=row.querySelector("[data-return-amount]");
            const [sold,prior,net,tax,priorNet,priorTax,selected]=[row.dataset.sold,row.dataset.prior,row.dataset.net,row.dataset.tax,row.dataset.priorNet,row.dataset.priorTax,qty.value].map(milli);
            if(!qty.validity.valid || [sold,prior,net,tax,priorNet,priorTax,selected].includes(null) || sold<=0n || prior+selected>sold){
                output.textContent="—";valid=false;continue;
            }
            const amount=selected===0n?0n:allocate(net,sold,prior+selected)-priorNet+allocate(tax,sold,prior+selected)-priorTax;
            output.textContent=format(amount);sum+=amount;
        }
        total.textContent=valid?format(sum):"—";
    }
    form.addEventListener("input",refresh);
    form.addEventListener("change",refresh);
    refresh();
    }
    window.initializeSalesReturn=initializeSalesReturn;
    initializeSalesReturn();
})();
