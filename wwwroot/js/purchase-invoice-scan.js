(() => {
    const form=document.getElementById("purchase-form"),lines=document.getElementById("purchase-lines");
    const dialog=document.getElementById("scan-invoice-dialog"),open=document.getElementById("scan-invoice-open");
    const scan=document.getElementById("scan-invoice-form"),review=document.getElementById("scan-purchase-review");
    if(!form||!lines||!dialog||!open||!scan)return;
    open.addEventListener("click",()=>{
        if(lines.children.length||form.querySelector("#SupplierReference").value.trim()){
            alert(document.documentElement.dir==="rtl"?"ابدأ شراء جديدًا قبل المسح.":"Start a new purchase before scanning, so the current entry is not lost.");
            return;
        }
        document.getElementById("scan-invoice-store").value=document.getElementById("DirectStoreId").value;
        dialog.showModal();
    });
    document.getElementById("scan-invoice-close").addEventListener("click",()=>dialog.close());
    scan.addEventListener("submit",()=>{
        scan.querySelector("button[type=submit]").disabled=true;
        scan.querySelector("button[type=submit]").textContent=scan.querySelector("button[type=submit]").dataset.busyText;
    });
    if(!review)return;
    const expected=form.querySelector("#ScanExpectedTotal"),qty=form.querySelector("#ScanExpectedQuantity"),
        checked=form.querySelector("#ScanReviewed"),error=form.querySelector("#scan-review-error");
    function matches(){
        const amount=ErpFils.strict(expected.value),total=ErpFils.strict(form.querySelector("#DirectTotal").value);
        let quantity=0n;
        for(const field of lines.querySelectorAll('input[name$=".Quantity"]')){
            const value=ErpFils.strict(field.value);
            if(value===null)return false;
            quantity+=value;
        }
        return amount!==null&&amount>0n&&total===amount&&(!qty.value||ErpFils.strict(qty.value)===quantity);
    }
    form.addEventListener("submit",event=>{
        if(!checked.checked||!matches()){
            event.preventDefault();event.stopImmediatePropagation();error.hidden=false;
            error.scrollIntoView({block:"nearest"});
        }
    },true);
    // Any change after review requires a fresh check before posting.
    const resetReview=()=>{checked.checked=false;error.hidden=true;};
    lines.addEventListener("input",resetReview);
    lines.addEventListener("change",resetReview);
    new MutationObserver(resetReview).observe(lines,{childList:true});
    form.addEventListener("change",event=>{
        if(["SupplierId","DirectStoreId","SupplierReference","DocumentDate","PaymentTerms","DirectDueDate"].includes(event.target.id))resetReview();
    });
    review.addEventListener("input",event=>{if(event.target!==checked)resetReview();});
})();
