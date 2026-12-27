(() => {
    const form=document.getElementById("linked-return-form");
    if(!form)return;
    const total=form.querySelector("[data-return-total]"),rows=Array.from(form.querySelectorAll("[data-return-line]")),
        refundPanel=document.getElementById("linked-refund"),method=document.getElementById("RefundPaymentTypeId"),
        reference=document.getElementById("RefundReference"),confirm=document.getElementById("ConfirmRefund"),
        save=document.getElementById("linked-return-save"),error=form.querySelector("[data-linked-return-error]");
    const units=value=>{
        const [whole,fraction=""]=String(value).split(".");
        return BigInt(whole||"0")*1000n+(String(whole).startsWith("-")?-1n:1n)*BigInt(fraction.padEnd(3,"0").slice(0,3));
    };
    const display=n=>{const positive=n<0n?-n:n;return (n<0n?"-":"")+String(positive/1000n)+"."+String(positive%1000n).padStart(3,"0");};
    // Match SQL cumulative allocations, rounding invoice net and tax independently.
    function amount(d,qty){
        if(!qty)return [0n,0n];
        const count=units(d.quantity),cumulative=units(d.returned)+qty;
        const share=value=>(units(value)*cumulative+count/2n)/count;
        return [share(d.net)-units(d.returnedNet),share(d.tax)-units(d.returnedTax)];
    }
    function due(paid,invoiceTotal,alreadyReturned,returnTotal){
        const refund=paid-(invoiceTotal-alreadyReturned-returnTotal);
        return refund>0n?refund:0n;
    }
    const invoicePaid=units(form.dataset.invoicePaid),invoiceTotal=units(form.dataset.invoiceTotal),alreadyReturned=units(form.dataset.invoiceReturned);
    let previousRefund=null,previousTotal=null;
    function update(){
        let net=0n,tax=0n,sale=0n,valid=true,saleKnown=true,selected=false;
        for(const row of rows){
            const field=row.querySelector("input[type=number]"),output=row.querySelector("output");
            if(!field.validity.valid||!/^\d+(?:\.\d{0,3})?$/.test(field.value)){valid=false;output.textContent="—";continue;}
            const qty=units(field.value),[lineNet,lineTax]=amount(row.dataset,qty);
            output.textContent=display(lineNet+lineTax);
            net+=lineNet;tax+=lineTax;
            if(qty>0n){selected=true;if(row.dataset.sale==="")saleKnown=false;else sale+=(units(row.dataset.sale)*qty+500n)/1000n;}
        }
        const amountTotal=net+tax,refund=valid&&selected?due(invoicePaid,invoiceTotal,alreadyReturned,amountTotal):0n;
        if(confirm&&previousRefund!==null&&(refund!==previousRefund||amountTotal!==previousTotal||!valid))confirm.checked=false;
        previousRefund=refund;previousTotal=amountTotal;
        total.textContent=valid?display(amountTotal):"—";
        form.querySelector("[data-return-net]").value=valid?display(net):"—";const credit=form.querySelector("[data-return-credit]");if(credit)credit.value=valid?display(amountTotal-refund):"—";
        form.querySelector("[data-return-sale]").value=valid&&saleKnown?display(sale):"—";
        form.querySelector("[data-return-footer-net]").textContent=valid?display(net):"—";
        form.querySelector("[data-return-tax]").textContent=valid?display(tax):"—";
        form.querySelector("[data-return-footer-sale]").textContent=valid&&saleKnown?display(sale):"—";
        document.getElementById("linked-return-total").value=valid?display(amountTotal):"0.000";
        document.getElementById("linked-refund-amount").value=display(refund);
        refundPanel.hidden=refund===0n;
        refundPanel.querySelector("[data-refund-due]").value=display(refund);
        for(const field of [method,reference,confirm])if(field){field.disabled=refund===0n;field.required=refund>0n;}
        if(confirm&&refund===0n)confirm.checked=false;
        save.disabled=refund>0n&&form.dataset.canRefund!=="true";const print=form.querySelector("button[name=print]");if(print)print.disabled=save.disabled;
        return valid&&selected&&!save.disabled;
    }
    form.addEventListener("input",()=>{update();error.hidden=true;});
    form.addEventListener("submit",e=>{
        if(!update()){
            e.preventDefault();e.stopImmediatePropagation();
            error.textContent=form.dataset.invalid;error.hidden=false;
        }
    },true);
    update();
})();
