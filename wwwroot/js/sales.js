(() => {
    function initializePosSales(){
    const form=document.getElementById("sales-form");
    if(!form || form.dataset.salesReady==="true") return;
    form.dataset.salesReady="true";
    const lines=document.getElementById("sale-lines"),template=document.getElementById("sale-template");
    const add=document.getElementById("sale-add"),error=document.getElementById("sale-error");
    const tenders=[...form.querySelectorAll("[data-tender]")];
    const totalField=document.getElementById("sale-total");
    const status=document.getElementById("sale-status");
    const paymentOptions=document.getElementById("sale-payment-options"),paymentDetails=document.getElementById("sale-payment-details");
    const paymentDialog=document.getElementById("sale-payment-dialog");
    const splitChoice=document.getElementById("sale-split-choice"),partialChoice=document.getElementById("sale-partial-choice");
    const contact=document.getElementById("counter-contact");
    const hasCustomer=()=>form.querySelector('[name="CustomerId"]')?.value || contact?.dataset.ready==="true";
    const creditIntent=document.getElementById("counter-credit-choice");
    const saleType=document.getElementById("counter-sale-type");
    const creditSelected=()=>saleType?.value==="credit";
    const creditContactReady=()=>!!hasCustomer() && (!saleType ||
        (contact?.dataset.blocked!=="true" &&
         /^[0-9]{8}$/.test(document.getElementById("pos-customer-mobile")?.value.trim()||"") &&
         !!document.getElementById("pos-customer-name")?.value.trim()));
    function selectSaleType(type){
        if(!saleType)return;
        saleType.value=type;
        const required=type==="credit";
        for(const id of ["pos-customer-mobile","pos-customer-name"]){
            document.getElementById(id)?.setAttribute("aria-required",String(required));
        }
    }
    let approvedTotal=null;
    function setCreditIntent(choice=""){
        if(!creditIntent)return;
        creditIntent.value=choice;
        approvedTotal=choice?total:null;
    }
    let fullTender=null;
    const cashFields=tenders.map((_,i)=>document.getElementById("cash-received-"+i));
    const inlineCash=document.getElementById("counter-received");
    const counterCash=cashFields.findIndex(Boolean);
    // Cash is the initial choice only for a fresh Counter POS. Drafts, corrections
    // and other modes retain their explicit payment amounts.
    const defaultCashTender=inlineCash && counterCash>=0 && form.dataset.defaultCash==="true" ? counterCash : null;
    fullTender=creditSelected()?null:defaultCashTender;
    let editedCash=false;
    if(inlineCash && counterCash>=0)inlineCash.addEventListener("input",()=>{editedCash=true;});
    function clearCash(){setCreditIntent();editedCash=false;cashFields.forEach(field=>{if(field)field.value="";});}
    function cashSummary(received,change){
        for(const [key,value] of [["received",received],["change",change]]){
            const panel=document.getElementById("sale-"+key+"-summary"),label=document.getElementById("sale-"+key+"-value");
            if(panel)panel.hidden=value===null;
            if(label)label.textContent=value===null?"":format(value);
        }
    }
    let index=lines.children.length,pending=0,total=0n,paid=0n;
    // Integer thousandths: midpoint rounding matches SQL ROUND for nonnegative amounts.
    const fils=globalThis.ErpFils || require("./fils.js");
    const milli=value=>{const n=fils.pos(value);if(n===null)throw Error("amount");return n;};
    const format=fils.format;
    const round=(a,b)=>(a+b/2n)/b;
    const product=row=>row.querySelector('[name$=".ProductId"]');
    const wholeQty=row=>row.dataset.wholeQty==="true";
    const stockCheck=form.dataset.stockCheck==="true";
    const stockTracked=form.dataset.stockTracked==="true" || stockCheck;
    const barcodeMode=form.dataset.posMode==="barcode",customerMode=form.dataset.posMode==="customer";
    // Amounts and sale quantities must stay nonnegative; stock balances are signed.
    function stockBalance(value){
        if(value==null||value==="")return null;
        const raw=String(value);
        try{return raw.startsWith("-")?-milli(raw.slice(1)):milli(raw);}
        catch{return null;}
    }
    const available=row=>stockBalance(row.dataset.available);
    function stockError(){return Error("stock");}
    function checkStock(qty,balance){
        if(stockCheck&&(balance===null||qty>balance))throw stockError();
    }
    const itemBalance=found=>stockBalance(found.available);
    const stockMessage=e=>e?.message==="stock"?form.dataset.stockError:e?.message==="price"?form.dataset.priceError:undefined;
    const qtyText=(row,n)=>wholeQty(row)?String(n/1000n):format(n).replace(/0+$/,"").replace(/\.$/,"");
    function updateExpiry(panel){
        const output=panel.querySelector("[data-expiry]");
        const start=panel.querySelector('input[type="date"]').valueAsDate;
        const months=panel.querySelector('input[type="number"]').valueAsNumber;
        output.textContent="—";
        if(!start || !Number.isInteger(months) || months<1 || months>1200)return;
        const day=start.getUTCDate();
        start.setUTCMonth(start.getUTCMonth()+months,1);
        const last=new Date(start);
        last.setUTCMonth(last.getUTCMonth()+1,0);
        start.setUTCDate(Math.min(day,last.getUTCDate()));
        if(start.getUTCFullYear()<=9999)output.textContent=start.toISOString().slice(0,10);
    }
    function syncUnits(panel,quantity){
        if(!panel || panel.hidden)return;
        const count=Math.max(1,Math.min(100,Math.trunc(quantity)||1));
        if(panel.dataset.count===String(count))return;
        const first=panel.querySelector("[data-unit]");
        const saved=JSON.parse(panel.dataset.units||"[]");
        const rows=[...panel.querySelectorAll("[data-unit]")];
        while(rows.length<count){
            const row=first.cloneNode(true),n=rows.length;
            for(const field of row.querySelectorAll("input,output")){
                const label=row.querySelector('label[for="'+field.id+'"]');
                field.id+="-"+n;
                label.htmlFor=field.id;
                if(field.tagName==="INPUT"){
                    const key=field.name.split(".").pop();
                    field.name=field.name.replace("].","].ExtraUnits["+(n-1)+"].");
                    field.value=saved[n-1]?.[key]??(!saved[n-1]?(key==="InstallationDate"?(first.querySelector('input[type="date"]').value||""):key==="WarrantyMonths"?(first.querySelector('input[type="number"]').value||""):""):"");
                    if(key==="WarrantyMonths" && !saved[n-1])field.dataset.inheritedWarranty="true";
                    label.textContent+=" #"+(n+1);
                }
            }
            panel.append(row);
            rows.push(row);
        }
        rows.forEach((row,n)=>{
            row.hidden=n>=count;
            row.querySelectorAll("input").forEach(field=>field.disabled=row.hidden);
            updateExpiry(row);
        });
        panel.dataset.count=String(count);
    }
    function applyItem(row,found,preserveRate=false){
        const qty=row.querySelector("[data-qty]");
        row.dataset.wholeQty=String(found.wholePiece===true || String(found.unit||"").trim().toUpperCase()==="PCS");
        row.dataset.available=found.available??"";
        qty.step=wholeQty(row)?"1":"0.001";
        qty.min=wholeQty(row)?"1":"0.001";
        const label=row.querySelector("[data-product-name]");
        if(label){
            const text=[found.brand,found.text].filter(Boolean).join(" — ");
            label.textContent=text;label.title=text;
        }
        const photo=row.querySelector("[data-cart-photo]");
        if(photo && found.image){
            photo.onerror=()=>{photo.hidden=true;};
            photo.hidden=false;
            photo.src=found.image;
        }
        const barcode=row.querySelector("[data-line-barcode]");
        if(barcode){barcode.textContent=found.barcode??"";barcode.hidden=!barcodeMode || !barcode.textContent;}
        const rate=row.querySelector("[data-rate]"),master=row.querySelector("[data-master-rate]");
        let keepRate=false;
        if(master){
            try{keepRate=preserveRate && milli(master.value)===milli(found.rate) && milli(rate.value)>0n;}catch{}
            master.value=found.rate;
            rate.min=row.querySelector("[data-discount]")?"0.001":found.rate;
        }
        if(!keepRate){rate.value=found.rate;delete row.dataset.negotiatedRate;}
        row.dataset.batteryEligible=String(wholeQty(row));
        row.dataset.exchangeEligible=String(found.exchangeEligible===true && wholeQty(row));
        const battery=row.querySelector("[data-battery-line]");
        if(battery){
            delete battery.dataset.count;
            battery.hidden=row.dataset.batteryEligible!=="true";
            battery.querySelectorAll("input").forEach(x=>x.disabled=battery.hidden);
        }
        // Never round an invalid submitted quantity on reload.
        try{const n=milli(qty.value);if(!wholeQty(row)||n%1000n===0n)qty.value=qtyText(row,n);}catch{}
        row.dataset.loading="false";
    }
    function changeQty(row,delta){
        const qty=row.querySelector("[data-qty]");
        const next=milli(qty.value)+delta*1000n;
        if(next<=0n||next>999999999000n||(wholeQty(row)&&next%1000n!==0n))throw Error("quantity");
        checkStock(next,available(row));
        qty.value=qtyText(row,next);
    }
    const exchangeEnabled=document.getElementById("pos-exchange-enabled"),exchangeFields=document.getElementById("pos-exchange-fields");
    const exchangeProduct=document.getElementById("pos-exchange-product"),exchangeRate=document.getElementById("pos-exchange-rate");
    const exchangeBrand=document.getElementById("pos-exchange-brand");
    let exchangeChoices="",purchaseBusy=false,wasBuying=false;
    const payout=document.getElementById("pos-exchange-panel");
    const payoutToken=document.getElementById("pos-old-battery-token");
    const payoutMessage=document.getElementById("pos-old-battery-message"),payoutReceipt=document.getElementById("pos-old-battery-receipt");
    const modeLabels=["pos-checkout-title","sale-total-label","sale-save","sale-save-print"]
        .map(id=>document.getElementById(id)).filter(el=>el?.dataset?.purchaseLabel)
        .map(el=>({el,sale:el.textContent}));
    function emptyCart(){return ![...lines.children].some(row=>Number(product(row).value)>0);}
    function cashPurchaseValue(){
        try{
            const price=milli(exchangeRate?.value);
            return price>0n&&price<=999999999999n ? price : null;
        }catch{return null;}
    }
    function canBuy(){
        return wasBuying && cashPurchaseValue()!==null && !purchaseBusy && pending===0 &&
            missed.length===0 && form.dataset.counterReady!=="false" && payout.dataset.accounting==="true";
    }
    function syncCashPurchase(){
        if(!payout)return false;
        const active=exchangeEnabled.checked && emptyCart();
        if(wasBuying&&!active && !emptyCart() && exchangeEnabled.checked){
            exchangeEnabled.checked=false;exchangeRate.value="";exchangeBrand.value="";
            document.getElementById("pos-exchange-model").value="";
        }
        if(active&&!wasBuying){payoutMessage.textContent="";payoutReceipt.hidden=true;}
        wasBuying=active;
        form.dataset.oldBatteryBuying=String(active);
        modeLabels.forEach(({el,sale})=>el.textContent=active?el.dataset.purchaseLabel:sale);
        return active;
    }
    function syncExchange(){
        if(!exchangeFields)return null;
        const eligible=[...lines.children].filter(row=>row.dataset.exchangeEligible==="true" && Number(product(row).value)>0);
        if(payout)payout.hidden=false;
        const choice=document.getElementById("pos-exchange-choice");
        const buying=syncCashPurchase();
        if(choice)choice.hidden=buying || eligible.length===1 && (!exchangeProduct.dataset.selected || exchangeProduct.dataset.selected===product(eligible[0]).value);
        exchangeFields.hidden=exchangeFields.disabled=!exchangeEnabled.checked;
        const exchangeSummary=document.getElementById("pos-exchange-summary");
        if(exchangeSummary)exchangeSummary.hidden=!exchangeEnabled.checked||buying||!((fils.pos(exchangeRate.value)??0n)>0n);
        if(!exchangeEnabled.checked||buying)return null;
        const signature=eligible.map(row=>product(row).value+":"+row.querySelector("[data-product-name]")?.textContent).join("|");
        if(signature!==exchangeChoices){
            const selected=exchangeProduct.value||exchangeProduct.dataset.selected;
            const options=eligible.map(row=>{
                const option=document.createElement("option");
                option.value=product(row).value;option.textContent=row.querySelector("[data-product-name]")?.textContent||option.value;
                return option;
            });
            exchangeProduct.replaceChildren(exchangeProduct.options[0],...options);
            if(options.some(x=>x.value===selected))exchangeProduct.value=selected;
            else if(!selected && options.length===1)exchangeProduct.value=options[0].value;
            if(exchangeProduct.value)exchangeProduct.dataset.selected="";
            window.jQuery(exchangeProduct).trigger?.("change.select2");
            exchangeChoices=signature;
        }
        const id=exchangeProduct.value;
        if(id)exchangeProduct.dataset.selected="";
        const brand=exchangeBrand?.value.trim()??"";
        let amount;
        try{amount=exchangeRate.value.trim()===""?0n:milli(exchangeRate.value);}catch{return {id,valid:false,amount:0n};}
        return {id,valid:amount<=999999999999n&&brand.length<=80&&eligible.some(row=>product(row).value===id),amount};
    }
    function sync(){
        if(form.isConnected===false || form.dataset.historyBound==="true")return;
        let ok=true,validLines=false,calculated=false,duplicate=false,invalidWholeQty=false,insufficient=false,missingPrice=false,belowMaster=false,invalidAutoDiscount=false,invalidExchange=false;
        total=0n;paid=0n;
        let subtotal=0n,discountTotal=0n,exchangeTotal=0n,taxable=0n,vat=0n;
        const ids=new Set();
        try{
            const exchange=syncExchange();
            if(exchange&&(!exchange.valid||exchange.amount<0n))invalidExchange=true;
            for(const row of lines.children){
                const id=product(row).value;
                row.hidden=!id||id==="0";
                const qty=milli(row.querySelector("[data-qty]").value);
                if(row.dataset.batteryEligible==="true")syncUnits(row.querySelector("[data-battery-line]"),Number(qty)/1000);
                const rate=milli(row.querySelector("[data-rate]").value);
                const master=row.querySelector("[data-master-rate]");
                if(id&&id!=="0"&&rate<=0n)missingPrice=true;
                const discountField=row.querySelector("[data-discount]");
                let discount=milli(discountField?.value??"0");
                const tax=milli(row.querySelector("[data-tax]")?.selectedOptions[0]?.dataset.rate||"0");
                let gross=round(qty*rate,1000n);
                if(id&&id!=="0"&&master&&rate>0n&&qty>0n){
                    const masterRate=milli(master.value);
                    if(masterRate>rate&&!discountField)belowMaster=true;
                    if(discountField){
                        // Rate reductions are discounts against the master selling rate.
                        // The existing discount field holds the total (automatic + additional).
                        const effectiveRate=row.dataset.negotiatedRate!=null && rate===masterRate
                            ?milli(row.dataset.negotiatedRate):rate;
                        const automatic=masterRate>effectiveRate
                            ?round(qty*masterRate,1000n)-round(qty*effectiveRate,1000n):0n;
                        const previous=row.dataset.autoDiscount==null?(discount>=automatic?automatic:0n):BigInt(row.dataset.autoDiscount);
                        if(automatic!==previous){
                            discount=automatic+(discount>previous?discount-previous:0n);
                            discountField.value=format(discount);
                        }
                        row.dataset.autoDiscount=String(automatic);
                        if(discount<automatic)invalidAutoDiscount=true;
                        if(automatic>0n)gross=round(qty*masterRate,1000n);
                    }
                }
                const exchangeOnLine=exchange?.id===id ? exchange.amount : 0n;
                if(exchangeOnLine>gross-discount || (exchange?.id===id && qty<1000n))invalidExchange=true;
                const net=gross-discount-exchangeOnLine;
                if(id&&ids.has(id)) duplicate=true;
                if(wholeQty(row)&&qty%1000n!==0n)invalidWholeQty=true;
                if(id&&id!=="0"&&stockCheck&&row.dataset.loading!=="true"&&(available(row)===null||qty>available(row)))insufficient=true;
                if(!id||id==="0"||duplicate||qty<=0n||qty>999999999000n||invalidWholeQty||insufficient||missingPrice||belowMaster||invalidAutoDiscount||invalidExchange||net<0n||row.dataset.loading==="true") ok=false;
                ids.add(id);
                const lineTax=net<0n?0n:round(net*tax,100000n);
                const amount=net<0n?0n:net+lineTax;
                subtotal+=gross;discountTotal+=discount;exchangeTotal+=exchangeOnLine;taxable+=net;vat+=lineTax;
                row.querySelector("[data-line-total]").textContent=format(amount);
                total+=amount;
            }
            validLines=ok && total>0n && pending===0;
            // A deliberate full-payment selection follows the current valid cart total.
            // Manual amounts and split payments never get silently rewritten.
            if(paymentOptions && fullTender!==null && validLines){
                tenders.forEach((t,i)=>t.value=i===fullTender?format(total):"0.000");
            }
            if(inlineCash && fullTender===counterCash && validLines){
                if(!editedCash)inlineCash.value=format(total);
                const received=milli(inlineCash.value);
                if(received<=0n)ok=false;
                cashFields[counterCash].value=received>=total?format(received):"";
                tenders[counterCash].value=format(received<total?received:total);
            }
            // An explicitly confirmed cash payment belongs to this exact cart total.
            // Changing the total invalidates that confirmation instead of inventing change.
            if(validLines){
                cashFields.forEach((field,i)=>{
                    if(!field||field.value==="")return;
                    if(milli(tenders[i].value)!==total || milli(field.value)<total || tenders.some((t,n)=>n!==i&&milli(t.value)>0n)){
                        field.value="";tenders[i].value="0.000";fullTender=null;
                    }
                });
            }
            let used=0;
            for(const tender of tenders){const value=milli(tender.value);paid+=value;if(value>0n)used++;}
            calculated=true;
            const due=total-paid;
            if(creditIntent){
                if(!validLines || approvedTotal!==total || !(creditSelected()?creditContactReady():hasCustomer()))setCreditIntent();
                // The explicit Credit dropdown is a deliberate sale type, independent of when
                // the cart and customer are entered. Partial payment still requires confirmation.
                if(validLines && due>0n && paid===0n && creditSelected() && creditContactReady() && form.dataset.credit==="true")setCreditIntent("credit");
                if(due>0n && creditIntent.value!==(paid===0n?"credit":"partial"))ok=false;
                if(saleType && (creditSelected() ? !creditContactReady() || due<=0n : due>0n))ok=false;
            }
            const customer=hasCustomer();
            ok=ok && contact?.dataset.blocked!=="true" && total>0n && due>=0n && (due===0n || (form.dataset.credit==="true"&&!!customer))
                && (form.dataset.requireCustomer!=="true" || !!customer) && used<=10 && (used<=1 || form.dataset.split==="true");
        }catch{ok=false;}
        let received=null,change=null;
        if(validLines){try{const i=cashFields.findIndex(field=>field&&field.value!=="");if(i>=0){received=milli(cashFields[i].value);change=received-milli(tenders[i].value);}}catch{received=null;change=null;}}
        if(inlineCash)document.getElementById("counter-cash-field").hidden=fullTender!==counterCash || !validLines;
        cashSummary(received,change);
        totalField.value=format(wasBuying?(cashPurchaseValue()??0n):total);
        // Never show partial aggregates as valid if a line is incomplete or a lookup is in flight.
        for(const [id,value] of [["sale-subtotal",subtotal],["sale-discount-total",discountTotal],["sale-exchange-total",exchangeTotal],["sale-taxable",taxable],["sale-vat",vat]]){
            const field=document.getElementById(id);
            if(field)field.textContent=validLines?format(value):"—";
        }
        document.getElementById("sale-paid").textContent=format(paid);
        document.getElementById("sale-due").textContent=format(total-paid);
        const customerId=hasCustomer();
        const usedTenders=tenders.filter(t=>{try{return milli(t.value)>0n;}catch{return false;}}).length;
        let issue="";
        if(insufficient)issue=form.dataset.stockError||form.dataset.invalid;
        else if(missingPrice)issue=form.dataset.priceError||form.dataset.invalid;
        else if(belowMaster)issue=form.dataset.priceFloor||form.dataset.invalid;
        else if(invalidAutoDiscount)issue=form.dataset.discountMinimum||form.dataset.invalid;
        else if(invalidExchange)issue=form.dataset.exchangeError||form.dataset.invalid;
        else if(invalidWholeQty)issue=form.dataset.wholeQty||form.dataset.invalid;
        else if(duplicate)issue=form.dataset.duplicate||form.dataset.invalid;
        else if(calculated && total===0n && ids.size && pending===0)issue=form.dataset.zeroTotal||form.dataset.invalid;
        else if(validLines && calculated){
            if(creditSelected() && !creditContactReady())issue=saleType.dataset.contactRequired;
            else if(creditSelected() && paid>=total)issue=form.dataset.payRequired;
            else if(creditIntent && paid<total && !creditIntent.value)
                issue=paid===0n?creditIntent.dataset.method:partialChoice?creditIntent.dataset.short:form.dataset.payRequired;
            else if(paid>total)issue=form.dataset.overpaid||form.dataset.invalid;
            else if(usedTenders>1 && form.dataset.split!=="true")issue=form.dataset.splitRequired||form.dataset.invalid;
            else if((form.dataset.requireCustomer==="true" || (paid<total && form.dataset.credit==="true" && paid>0n))&&!customerId)issue=form.dataset.customerRequired||form.dataset.invalid;
            else if(paid>0n&&paid<total&&form.dataset.credit!=="true")issue=form.dataset.payRequired||form.dataset.invalid;
        }
        const hint=document.getElementById("counter-payment-hint");
        if(hint){
            hint.hidden=ok || !issue || issue!==creditIntent?.dataset.method;
            hint.textContent=hint.hidden?"":issue;
        }
        status.textContent=wasBuying?(payout.dataset.accounting==="true"?"":payout.dataset.unavailable):ok || (hint && !hint.hidden)?"":issue;
        const count=document.getElementById("sale-count");
        if(count)count.textContent=[...lines.children].filter(r=>!!product(r).value&&product(r).value!=="0").length;
        form.querySelectorAll("[data-fill-tender]").forEach(b=>{
            const tender=document.getElementById("pay-"+b.dataset?.fillTender);
            if(!tender||!b.classList)return;
            let active=false;try{active=milli(tender.value)>0n;}catch{}
            b.classList.toggle("is-paid",active);
        });
        if(creditIntent)document.getElementById("sale-credit-choice")?.setAttribute("aria-pressed",String(creditIntent.value==="credit"));
        if(splitChoice && splitChoice.setAttribute)splitChoice.setAttribute("aria-pressed",String(usedTenders>1));
        if(partialChoice && partialChoice.setAttribute)partialChoice.setAttribute("aria-pressed",String(usedTenders===1 && paid>0n && paid<total && (!creditIntent || creditIntent.value==="partial")));
        if(paymentOptions){
            paymentOptions.querySelectorAll("[data-pay-method]").forEach(b=>{
                const i=Number(b.dataset.payMethod);
                const active=(inlineCash && fullTender===i) || (usedTenders===1 && paid===total && total>0n && (()=>{try{return milli(tenders[i].value)>0n;}catch{return false;}})());
                b.setAttribute("aria-pressed",String(active));
            });
        }
        const counterUnavailable=form.dataset.counterReady==="false";
        form.querySelectorAll("[data-sale-submit]").forEach(b=>b.disabled=wasBuying?!canBuy():purchaseBusy||counterUnavailable||!ok||pending>0||missed.length>0);
        if(add)add.disabled=lines.children.length>=100;
        for(const row of lines.children){
            const minus=row.querySelector('[data-qty-change="-1"]');
            if(minus){try{minus.disabled=milli(row.querySelector("[data-qty]").value)<=1000n;}catch{minus.disabled=true;}}
        }
        lines.querySelectorAll("[data-sale-remove]").forEach(b=>b.disabled=lines.children.length<=1&&!product(lines.children[0]).value);
        return {validLines,calculated};
    }
    function newRow(){
        if(lines.children.length>=100)return null;
        lines.insertAdjacentHTML("beforeend",template.innerHTML.replaceAll("__index__",String(index++)));
        const row=lines.lastElementChild;
        window.initializeSearchSelects?.(row);
        return row;
    }
    function showError(message){error.textContent=message||form.dataset.error;error.hidden=false;}
    // Popup amounts are drafts only. The original tender fields change on explicit confirmation.
    let modalMode="",cashIndex=-1;
    let modal;
    if(paymentDialog){
        const el=id=>document.getElementById(id);
        const drafts=[...paymentDialog.querySelectorAll("[data-split-draft]")];
        modal={drafts,title:el("sale-payment-dialog-title"),cashPanel:el("sale-cash-panel"),splitPanel:el("sale-split-panel"),
            received:el("sale-cash-received"),change:el("sale-cash-change"),total:el("sale-modal-total"),
            paid:el("sale-modal-paid"),due:el("sale-modal-due"),message:el("sale-payment-message"),apply:el("sale-payment-apply")};
        function amount(value){const n=milli(value===""?"0":value);if(n>999999999999999999n)throw Error("amount");return n;}
        function refreshModal(){
            let issue="",values=[],draftPaid=0n;
            const valid=sync().validLines;
            modal.total.textContent=format(total);
            if(!valid)issue=form.dataset.invalid||form.dataset.error;
            try{
                if(modalMode==="cash"){
                    const received=amount(modal.received.value);
                    modal.change.textContent=format(received>=total?received-total:0n);
                    if(received<total)issue=issue||paymentDialog.dataset.cashShort;
                    values=tenders.map((_,i)=>i===cashIndex?total:0n);
                }else{
                    values=drafts.map(d=>amount(d.value));draftPaid=values.reduce((sum,n)=>sum+n,0n);
                    const used=values.filter(n=>n>0n).length;
                    const customer=hasCustomer();
                    modal.paid.textContent=format(draftPaid);modal.due.textContent=format(total-draftPaid);
                    if(draftPaid>total)issue=issue||form.dataset.overpaid;
                    else if(used>10 || used>1&&form.dataset.split!=="true")issue=issue||form.dataset.splitRequired||form.dataset.invalid;
                    else if(modalMode==="split"){
                        if(form.dataset.split!=="true")issue=issue||form.dataset.splitRequired||form.dataset.invalid;
                        else if(used<2)issue=issue||paymentDialog.dataset.splitMin;
                        else if(draftPaid!==total)issue=issue||paymentDialog.dataset.splitTotal;
                    }else{
                        if(form.dataset.credit!=="true" || !customer || !creditContactReady())issue=issue||saleType?.dataset.contactRequired||form.dataset.customerRequired||form.dataset.invalid;
                        else if(used!==1 || draftPaid<=0n || draftPaid>=total)issue=issue||paymentDialog.dataset.partialValid;
                    }
                }
            }catch{
                issue=paymentDialog.dataset.invalid||form.dataset.invalid;
                if(modalMode==="cash")modal.change.textContent="—";
                else {modal.paid.textContent="—";modal.due.textContent="—";}
            }
            modal.message.textContent=issue||"";modal.message.hidden=!issue;
            modal.apply.disabled=!!issue||!valid;
            return modal.apply.disabled?null:values;
        }
        modal.refresh=refreshModal;
        paymentDialog.addEventListener("input",refreshModal);
        paymentDialog.addEventListener("click",event=>{
            const b=event.target.closest("[data-draft-fill]");
            if(!b || modalMode!=="split")return;
            const i=Number(b.dataset.draftFill);
            if(!drafts[i])return;
            try{
                let other=0n;
                if(form.dataset.split==="true")drafts.forEach((d,n)=>{if(i!==n)other+=amount(d.value);});
                else drafts.forEach((d,n)=>{if(i!==n)d.value="0.000";});
                if(other<=total)drafts[i].value=format(total-other);
            }catch{}
            refreshModal();
        });
        el("sale-payment-close").addEventListener("click",()=>paymentDialog.close());
        el("sale-cash-exact").addEventListener("click",()=>{modal.received.value=format(total);refreshModal();});
        modal.apply.addEventListener("click",()=>{
            const values=refreshModal();
            if(!values)return;
            fullTender=null;clearCash();
            if(modalMode==="partial"){selectSaleType("credit");setCreditIntent("partial");}
            else selectSaleType("cash");
            tenders.forEach((t,i)=>t.value=format(values[i]));
            if(modalMode==="cash"&&cashFields[cashIndex])cashFields[cashIndex].value=format(amount(modal.received.value));
            error.hidden=true;paymentDialog.close();sync();
        });
        paymentDialog.addEventListener("keydown",e=>{
            if(e.key!=="Enter" || e.target.tagName!=="INPUT" || e.isComposing || e.defaultPrevented ||
               e.ctrlKey || e.altKey || e.metaKey || e.shiftKey)return;
            e.preventDefault();e.stopPropagation();
            if(e.repeat)return;
            if(modalMode==="cash"){
                if(refreshModal())modal.apply.click();
                return;
            }
            const i=drafts.indexOf(e.target);
            if(i<0)return;
            try{if(amount(e.target.value)>total){refreshModal();return;}}catch{refreshModal();return;}
            if(refreshModal()){
                modal.apply.focus(); // explicit Enter/click confirms the drafts, never submits the invoice.
                return;
            }
            const next=drafts.slice(i+1).find(d=>!d.disabled && !d.readOnly);
            if(next){next.focus();next.select();}
        });
        splitChoice?.addEventListener("click",()=>openPayment("split"));
        partialChoice?.addEventListener("click",()=>openPayment("partial"));
    }
    function openPayment(mode,i=-1){
        if(!paymentDialog||!modal||paymentDialog.open||form.dataset.submitting)return;
        if(!sync().validLines){showError();return;}
        modalMode=mode;cashIndex=i;
        if(mode==="split" && (form.dataset.split!=="true" || tenders.length<2))return;
        if(mode==="partial" && (form.dataset.credit!=="true" || !creditContactReady())){showError(saleType?.dataset.contactRequired||form.dataset.customerRequired);if(saleType)document.getElementById("pos-customer-mobile")?.focus();return;}
        modal.title.textContent=mode==="cash"?paymentDialog.dataset.cashTitle:mode==="partial"?paymentDialog.dataset.partialTitle:paymentDialog.dataset.splitTitle;
        paymentDialog.querySelectorAll("[data-draft-fill]").forEach(b=>b.hidden=mode==="partial");
        modal.cashPanel.hidden=mode!=="cash";modal.splitPanel.hidden=mode==="cash";
        if(mode==="cash")modal.received.value=format(total);
        else {
            // Start a real split with empty amounts, unless reopening an existing split.
            const used=tenders.filter(t=>{try{return milli(t.value)>0n;}catch{return false;}}).length;
            const reuse=mode==="split"?used>=2:used===1&&paid<total;
            modal.drafts.forEach((d,n)=>d.value=reuse?tenders[n]?.value||"0.000":"0.000");
        }
        paymentDialog.showModal();modal.refresh();
        if(mode==="cash"){modal.received.focus();modal.received.select();}
        else modal.drafts[0]?.focus();
    }
    async function item(params){
        const url=new URL(form.dataset.itemUrl,location.origin);
        for(const [k,v] of Object.entries(params))url.searchParams.set(k,v);
        const result=await fetch(url,{headers:{Accept:"application/json"}});
        if(!result.ok)throw Object.assign(Error("item"),{status:result.status});
        return result.json();
    }
    async function loadCart(){
        const rows=[...lines.children].filter(row=>Number(product(row).value)>0);
        if(!rows.length)return;
        pending++;
        for(const row of rows)row.dataset.loading="true";
        sync();
        try{
            const data=await item({ids:rows.map(row=>product(row).value).join(",")});
            const byId=new Map(data.map(x=>[String(x.id),x]));
            for(const row of rows){
                if(!row.isConnected)continue;
                const found=byId.get(product(row).value);
                if(found)applyItem(row,found,true);
                else showError(form.dataset.draftError);
            }
        }catch{showError(form.dataset.draftError);}
        finally{pending--;sync();}
    }
    add?.addEventListener("click",()=>document.getElementById("sale-catalog-search")?.focus());
    lines.addEventListener("click",e=>{
        const adjust=e.target.closest("[data-qty-change]");
        if(adjust){
            const row=adjust.closest("[data-sale-line]");
            try{changeQty(row,BigInt(adjust.dataset.qtyChange));error.hidden=true;sync();}
            catch(e){showError(stockMessage(e)||form.dataset.wholeQty||form.dataset.invalid);}
            return;
        }
        const b=e.target.closest("[data-sale-remove]");
        if(!b)return;
        const row=b.closest("[data-sale-line]");
        row.querySelectorAll(".select2-hidden-accessible").forEach(s=>window.jQuery(s).select2("destroy"));
        if(exchangeEnabled && product(row).value===exchangeProduct.value){
            exchangeEnabled.checked=false;
            exchangeProduct.value="";
            exchangeProduct.dataset.selected="";
            exchangeChoices="";
            exchangeRate.value="";
            for(const id of ["pos-exchange-model","pos-capacity"]){
                const field=document.getElementById(id);
                if(field)field.value="";
            }
            if(exchangeBrand)exchangeBrand.value="";
        }
        row.remove();
        if(!lines.children.length){fullTender=defaultCashTender;clearCash();tenders.forEach(t=>t.value="0.000");}
        sync();
    });
    window.jQuery(form).on("change","select",sync);
    form.addEventListener("change",event=>{
        if(!event.target?.matches?.("[data-rate]"))return;
        const row=event.target.closest?.("[data-sale-line]");
        const rate=row?.querySelector("[data-rate]"),master=row?.querySelector("[data-master-rate]");
        if(!rate||!master||!row.querySelector("[data-discount]"))return;
        try{
            if(milli(rate.value)>0n&&milli(rate.value)<milli(master.value)){
                // After the operator finishes entering a lower rate, present the
                // canonical list rate and discount; retain the negotiated unit rate
                // only to recalculate the automatic discount when quantity changes.
                row.dataset.negotiatedRate=rate.value;
                rate.value=master.value;
            }
        }catch{}
        sync();
    });
    form.addEventListener("input",event=>{
        const target=event?.target;
        const priceRow=target?.closest?.("[data-sale-line]");
        if(priceRow&&target.matches?.("[data-rate]")){
            delete priceRow.dataset.negotiatedRate;
            // Explicitly entering a new unit rate replaces an earlier line discount;
            // otherwise an old manual discount would silently reduce the intended rate.
            const previousDiscount=priceRow.querySelector("[data-discount]");
            if(previousDiscount){
                try{priceRow.dataset.autoDiscount=String(milli(previousDiscount.value));}
                catch{previousDiscount.value="0.000";priceRow.dataset.autoDiscount="0";}
            }
        }
        if(priceRow&&target.matches?.("[data-discount]")&&priceRow.dataset.negotiatedRate!=null){
            // Editing the total discount explicitly restores ordinary line-level
            // discount behavior; it remains subject to the same SQL cost floor.
            delete priceRow.dataset.negotiatedRate;
            priceRow.dataset.autoDiscount="0";
        }
        const panel=event?.target?.closest?.("[data-unit]");
        if(panel){
            if(event.target?.matches?.('input[name$=".BatterySerial"]') && event.target.value.trim() && !panel.dataset.warrantySeeded){
                const battery=panel.closest?.("[data-battery-line]");
                const date=panel.querySelector('input[type="date"]'),months=panel.querySelector('input[type="number"]');
                if(date && !date.value && battery?.dataset.today)date.value=battery.dataset.today;
                if(months && !months.value)months.value="12";
                panel.dataset.warrantySeeded="true";
            }
            if(event.target?.matches?.('input[name$=".WarrantyMonths"]')){
                const battery=panel.closest?.("[data-battery-line]");
                if(battery){
                    const units=[...battery.querySelectorAll("[data-unit]")];
                    if(units[0]===panel){
                        for(const unit of units.slice(1)){
                            const months=unit.querySelector('input[type="number"]');
                            if(months?.dataset.inheritedWarranty==="true"){months.value=event.target.value;updateExpiry(unit);}
                        }
                    }else if(event.target.dataset)delete event.target.dataset.inheritedWarranty;
                }
            }
            updateExpiry(panel);
        }
        if(event?.target?.matches?.("[data-tender]")){fullTender=null;clearCash();}
        sync();
    });
    form.addEventListener("click",e=>{
        const method=paymentOptions&&e.target.closest("[data-pay-method]");
        if(method){
            const i=Number(method.dataset.payMethod);
            if(!Number.isInteger(i)||!tenders[i]||!sync().validLines){showError();return;}
            if(!inlineCash && paymentDialog && method.dataset.cashMethod==="true"){openPayment("cash",i);return;}
            if(inlineCash && i===counterCash && fullTender===i){
                inlineCash.focus();inlineCash.select();return;
            }
            selectSaleType("cash");fullTender=i;clearCash();
            tenders.forEach((t,n)=>t.value=n===i?format(total):"0.000");
            if(paymentDetails && !paymentDialog)paymentDetails.open=false;
            error.hidden=true;sync();return;
        }
        const creditChoice=e.target.closest("[data-credit-choice]");
        if(creditChoice){
            if(form.dataset.credit!=="true"||!hasCustomer()){showError(form.dataset.customerRequired);return;}
            if(!sync().validLines){showError();return;}
            fullTender=null;clearCash();setCreditIntent("credit");
            tenders.forEach(t=>t.value="0.000");error.hidden=true;sync();return;
        }
        const b=e.target.closest("[data-fill-tender]");
        if(!b)return;
        const tender=document.getElementById("pay-"+b.dataset.fillTender);
        if(!sync().validLines){showError();return;}
        fullTender=null;clearCash();
        if(form.dataset.split!=="true")tenders.forEach(t=>t.value="0.000");
        if(tender.value==="")tender.value="0.000";
        if(!sync().calculated){showError();return;}
        const remaining=total-paid;
        if(remaining>0n)tender.value=format(milli(tender.value)+remaining);
        error.hidden=true;sync();
    });
    function addFound(found){
        if(form.isConnected===false || form.dataset.historyBound==="true")return;
        if(milli(found.rate)<=0n)throw Error("price");
        let row=[...lines.children].find(r=>product(r).value===String(found.id));
        const balance=itemBalance(found);
        if(row){row.dataset.available=found.available??"";checkStock(milli(row.querySelector("[data-qty]").value)+1000n,balance);changeQty(row,1n);}
        else{
            checkStock(1000n,balance);
            row=[...lines.children].find(r=>!product(r).value||product(r).value==="0")||newRow();
            if(!row)throw Error("row limit");
            const select=product(row);
            select.value=String(found.id);
            applyItem(row,found);
            const panel=row.querySelector("[data-battery-line]");
            if(panel && !panel.hidden){
                panel.querySelector('input[type="date"]').value=panel.dataset.today;
                panel.querySelector('input[type="number"]').value="12";
            }
        }
        const cart=lines.closest?.(".pos-cart-scroll");
        if(cart && row===lines.lastElementChild)cart.scrollTop=cart.scrollHeight;
    }
    const scan=document.getElementById("sale-catalog-search");
    const searchDialog=document.getElementById("pos-product-search-dialog");
    const searchButton=document.getElementById("pos-open-product-search");
    const barcodeEnabled=form.dataset.barcodeEnabled==="true";
    let scanning=false;
    const queue=[],missed=[];
    const review=document.getElementById("scan-review");
    function displayMisses(){
        if(review){
            review.hidden=!missed.length;
            review.querySelector("bdi").textContent=missed.map(x=>x.code).join(", ");
        }
    }
    function scanItem(barcode){
        if(form.dataset.submitting || form.dataset.historyBound==="true")return Promise.resolve(true);
        scan.value="";
        return new Promise(resolve=>{
            queue.push({barcode,resolve,retry:missed.find(x=>x.code===barcode)});
            if(!scanning)drainScans();
        });
    }
    async function drainScans(){
        scanning=true;
        pending++;sync();error.hidden=true;
        try{
            while(queue.length){
                const {barcode,resolve,retry}=queue.shift();
                let handled=true;
                try{
                    const found=await item({barcode});
                    if(form.dataset.historyBound==="true")throw Error("history");
                    addFound(found);
                    if(retry && missed.includes(retry))missed.splice(missed.indexOf(retry),1);
                }catch(e){
                    const alone=!queue.length && !scan.value;
                    if(alone)scan.value=barcode;
                    if(e.status===404 && alone && !barcodeMode)handled=false;
                    else{
                        const message=e.status===404?form.dataset.barcodeNotFound:stockMessage(e)||form.dataset.error;
                        if(!retry || !missed.includes(retry))missed.push({code:barcode,message});
                        showError(message);
                    }
                }
                resolve(handled);
            }
        }finally{
            scanning=false;pending--;displayMisses();sync();
        }
    }
    review?.querySelector("button").addEventListener("click",()=>{
        missed.length=0;displayMisses();error.hidden=true;scan.focus();sync();
    });
    async function postCashPurchase(printRequested){
        const value=cashPurchaseValue();
        if(!canBuy()||value===null||!emptyCart()||!exchangeEnabled.checked)return;
        const terminal=document.getElementById("terminal");
        // Reserve the print tab within the explicit operator click before awaiting SQL.
        // A blocked popup never affects the payout or causes a second post.
        let popup=null;
        if(printRequested&&payout.dataset.print==="true"){
            try{popup=window.open("","_blank");if(popup)popup.opener=null;}catch{}
        }
        const data=new FormData();
        data.append("__RequestVerificationToken",form.querySelector('[name="__RequestVerificationToken"]').value);
        data.append("Token",payoutToken.value);data.append("BranchId",payout.dataset.branch);
        data.append("TerminalId",terminal.value);data.append("Quantity","1");
        data.append("UnitPrice",format(value));data.append("Brand",exchangeBrand.value.trim());
        data.append("Model",document.getElementById("pos-exchange-model").value.trim());
        data.append("Confirmed","true");
        purchaseBusy=true;form.dataset.submitting="true";form.inert=true;payoutMessage.textContent="";payoutReceipt.hidden=true;
        // Do not allow switching transaction mode or editing paid details during posting.
        const fields=[exchangeEnabled,exchangeRate,exchangeBrand,document.getElementById("pos-exchange-model")];
        fields.forEach(field=>field.disabled=true);sync();
        try{
            const response=await fetch(payout.dataset.url,{method:"POST",body:data,headers:{Accept:"application/json"},cache:"no-store"});
            const result=await response.json();
            if(!response.ok || !result.id || !result.nextToken)throw Error(result.message||payout.dataset.error);
            payoutMessage.textContent=payout.dataset.saved+" "+result.number;
            payoutToken.value=result.nextToken;
            // Printing is post-commit: a bad URL or blocked popup cannot make a
            // successful purchase look unposted or trigger another payout.
            try{
                if(result.receiptUrl){
                    const url=new URL(result.receiptUrl,location.origin);
                    if(url.origin===location.origin){
                        payoutReceipt.href=url.href;payoutReceipt.hidden=false;
                        if(popup&&!popup.closed){popup.location.replace(url.href);popup=null;}
                    }
                }
            }catch{}
            exchangeEnabled.checked=false;exchangeRate.value="";exchangeBrand.value="";
            document.getElementById("pos-exchange-model").value="";
        }catch(e){payoutMessage.textContent=payout.dataset.error;}
        finally{
            try{if(popup&&!popup.closed)popup.close();}catch{}
            purchaseBusy=false;form.inert=false;delete form.dataset.submitting;
            fields.forEach(field=>field.disabled=false);sync();
        }
    }
    form.addEventListener("submit",event=>{
        if(wasBuying){
            // Both ordinary footer buttons keep their original location. In cash
            // purchase mode they post the receipt, not an empty sales invoice.
            event.preventDefault();
            if(!event.submitter?.disabled)return postCashPurchase(event.submitter?.name==="print"&&event.submitter.value==="true");
            return;
        }
        if(purchaseBusy || scanning || missed.length || pending){
            event.preventDefault();showError(missed[0]?.message||form.dataset.scanBusy);
        }
    });
    form.addEventListener("keydown",event=>{
        if(event.defaultPrevented || event.isComposing || event.ctrlKey || event.altKey || event.metaKey || event.shiftKey) return;
        const target=event.target;
        if(target?.closest?.("#counter-contact") && target.getAttribute("aria-expanded")==="true" &&
            (event.key==="ArrowDown" || event.key==="ArrowUp"))return;
        const selection=target?.closest?.(".select2-selection");
        const container=selection?.closest(".select2-container");
        if(container?.classList.contains("select2-container--open") || target?.closest?.(".select2-dropdown")) return;
        if(["ArrowUp","ArrowDown"].includes(event.key)){
            const field=container?.previousElementSibling || target;
            if(!field || field.form!==form || field.disabled || field.readOnly || field===scan || field.closest?.("#pos-product-search-dialog") ||
               !field.matches("input:not([type=hidden]):not([type=button]),select,textarea,button[type=submit]")) return;
            event.preventDefault();
            event.stopPropagation();
            if(!event.repeat)window.focusNext(field,false,event.key==="ArrowUp"?-1:1);
            return;
        }
        if(event.key==="F2" && searchDialog){
            if(paymentDialog?.open)return;
            event.preventDefault();
            if(!event.repeat&&!form.dataset.submitting)searchButton?.click();
            return;
        }
        if(event.key==="F8" && paymentDialog){
            event.preventDefault();
            if(event.repeat||form.dataset.submitting)return;
            const cash=paymentOptions?.querySelector('[data-cash-method="true"]');
            if(cash && inlineCash){cash.click();inlineCash.focus();inlineCash.select();}
            else if(cash)openPayment("cash",Number(cash.dataset.payMethod));
            else if(splitChoice)openPayment("split");
            else if(partialChoice)openPayment("partial");
            else paymentOptions?.querySelector("[data-pay-method]")?.focus();
            return;
        }
        const destination=event.key==="F2"?scan:event.key==="F4"?(add||document.getElementById("sale-catalog-search")):event.key==="F8"?tenders[0]:
            event.key==="F9"?document.getElementById("sale-save"):event.key==="F10"?document.getElementById("sale-save-print"):null;
        if(!destination || destination.disabled || form.dataset.submitting) return;
        if(event.key==="F8" && paymentDetails)paymentDetails.open=true;
        event.preventDefault();
        if(event.repeat)return;
        if(add && destination===add)add.click();
        else destination.focus();
        // Save shortcuts focus the enabled button; the user must explicitly confirm with Enter/click.
    },true);
    const customerSelect=document.getElementById("CustomerId");
    const customerName=document.getElementById("pos-customer-name"), customerMobile=document.getElementById("pos-customer-mobile");
    if(contact){
        const matches=document.getElementById("counter-matches");
        const clear=document.getElementById("counter-customer-clear");
        const fields=[customerMobile,customerName];
        let timer,request,sequence=0,detached=false,choices=[],active=-1;
        function closeList(){
            choices=[];active=-1;
            matches.replaceChildren();
            for(const field of fields){
                field.setAttribute("aria-expanded","false");
                field.removeAttribute("aria-activedescendant");
            }
        }
        function state(blocked,message=""){
            if(form.isConnected===false)return;
            closeList();
            contact.dataset.blocked=String(blocked);
            contact.dataset.ready=String(!blocked && !!customerName.value.trim());
            document.getElementById("counter-contact-status").textContent=message;
            clear.hidden=!(customerSelect.value || customerName.value || customerMobile.value);
            sync();
        }
        function cancel(){
            ++sequence;clearTimeout(timer);request?.abort();
            setCreditIntent();
        }
        function bind(id){
            customerSelect.value=String(id);
            window.jQuery(customerSelect).trigger("change");
        }
        function choose(record){
            cancel();detached=false;
            customerName.value=record.customerName;
            customerMobile.value=record.customerMobile||"";
            bind(record.id);
            state(false);
        }
        clear.addEventListener("click",()=>{
            cancel();detached=false;
            customerName.value="";customerMobile.value="";
            bind("");state(false);customerMobile.focus();
        });
        function suggest(records){
            choices=records.map((record,i)=>{
                const button=document.createElement("button");
                button.type="button";button.className="button secondary";button.textContent=record.text;
                button.id="counter-match-"+i;button.setAttribute("role","option");
                button.setAttribute("aria-selected","false");
                button.addEventListener("click",()=>{choose(record);scan?.focus();});
                matches.append(button);
                return {record,button};
            });
            if(choices.length)for(const field of fields)field.setAttribute("aria-expanded","true");
        }
        function find(field,restore=false){
            cancel();
            const seq=sequence,previous=customerSelect.value;
            if(!restore && previous){detached=true;bind("");}
            const phone=customerMobile.value.trim(),name=customerName.value.trim();
            if(!restore && !phone && !name){detached=false;state(false);return;}
            const byPhone=!!phone && (field===customerMobile || !name || (!detached && phone.length===8));
            if(!restore && phone && !/^[0-9]{1,8}$/.test(phone)){state(true,contact.dataset.hint);return;}
            state(true);
            timer=setTimeout(async()=>{
                request=new AbortController();
                try{
                    const url=new URL(contact.dataset.url,location.origin);
                    url.searchParams.set("source","SalesCustomer");
                    if(restore)url.searchParams.set("selectedId",previous);
                    else{
                        url.searchParams.set("q",byPhone?phone:name);
                        url.searchParams.set("counterField",byPhone?"mobile":"name");
                    }
                    const response=await fetch(url,{cache:"no-store",signal:request.signal});
                    if(!response.ok)throw Error();
                    const rows=await response.json();
                    if(seq!==sequence || form.isConnected===false || form.dataset.submitting)return;
                    const exact=rows.filter(r=>restore?String(r.id)===previous:byPhone && phone.length===8 && r.customerMobile===phone);
                    if(exact.length===1 && (restore || !name || name===exact[0].customerName)){
                        choose(exact[0]);return;
                    }
                    const partial=phone && phone.length!==8;
                    const allowed=!restore && !detached && !partial && !exact.length && contact.dataset.add==="true" && !!name &&
                        (!!phone || contact.dataset.mobile!=="true");
                    state(!allowed,allowed?contact.dataset.new:partial?contact.dataset.hint:detached?contact.dataset.reselect:rows.length?"":contact.dataset.error);
                    suggest(rows);
                }catch{if(seq===sequence && !form.dataset.submitting)state(true,contact.dataset.error);}
            },restore || (byPhone && phone.length===8)?0:150);
        }
        for(const field of fields){
            field.addEventListener("input",()=>find(field));
            field.addEventListener("keydown",e=>{
                if(e.isComposing||e.ctrlKey||e.altKey||e.metaKey||e.shiftKey)return;
                if(e.key==="Enter"){
                    e.preventDefault();e.stopPropagation();
                    if(e.repeat)return;
                    if(active>=0){choose(choices[active].record);scan?.focus();}
                    else if(customerSelect.value || contact.dataset.ready==="true")scan?.focus();
                    else if(field===customerMobile)customerName.focus();
                    return;
                }
                if(!choices.length || !["Escape","ArrowDown","ArrowUp"].includes(e.key))return;
                e.preventDefault();e.stopPropagation();
                if(e.key==="Escape"){closeList();return;}
                if(active>=0)choices[active].button.setAttribute("aria-selected","false");
                const step=e.key==="ArrowDown"?1:-1;
                active=active<0?(step===1?0:choices.length-1):(active+step+choices.length)%choices.length;
                const button=choices[active].button;
                button.setAttribute("aria-selected","true");
                field.setAttribute("aria-activedescendant",button.id);
                button.scrollIntoView({block:"nearest"});
            });
        }
        if(saleType){
            selectSaleType(saleType.value);
            saleType.addEventListener("change",()=>{
                const type=saleType.value;
                selectSaleType(type);
                clearCash();
                fullTender=type==="credit"?null:(inlineCash && counterCash>=0?counterCash:null);
                tenders.forEach(t=>t.value="0.000");
                error.hidden=true;sync();
                if(type==="credit")customerMobile.focus();
            });
        }
        if(customerSelect.value || customerName.value || customerMobile.value)find(customerMobile,!!customerSelect.value);
    }
    const catalog=document.getElementById("sale-catalog");
    if(catalog){
        const search=document.getElementById("pos-product-query")||scan;
        const filters=[document.getElementById("pos-filter-brand"),document.getElementById("pos-filter-category")].filter(Boolean);
        const dialogFilters=[...(searchDialog?.querySelectorAll?.("[data-dialog-filter]")??[])];
        const grid=document.getElementById("sale-catalog-grid");
        const notice=document.getElementById("sale-catalog-status");
        const prev=document.getElementById("sale-catalog-prev"),next=document.getElementById("sale-catalog-next");
        const pageLabel=document.getElementById("sale-catalog-page");
        const first=document.getElementById("sale-catalog-first"),last=document.getElementById("sale-catalog-last");
        let page=1,lastPage=1,hasMore=false,sequence=0,request,timer,cardPending=0;
        const pagingBusy=()=>{for(const b of [first,prev,next,last])if(b)b.disabled=true;};
        const pagingReady=()=>{prev.disabled=page<=1;next.disabled=!hasMore;if(first)first.disabled=page<=1;if(last)last.disabled=!hasMore;};
        const viewButtons=[...catalog.querySelectorAll("[data-catalog-view]")];
        const comparison=searchDialog?document.getElementById("pos-compare-mode"):null;
        let currentItems=[];
        function setView(mode){
            const list=mode==="list";
            grid.classList.toggle("is-list",list);
            viewButtons.forEach(b=>b.setAttribute("aria-pressed",String(b.dataset.catalogView===(list?"list":"grid"))));
            try{localStorage.setItem("erp.pos.catalogView",list?"list":"grid");}catch{}
            if(searchDialog){renderResults(currentItems);grid.scrollTop=0;}
        }
        viewButtons.forEach(b=>b.addEventListener("click",()=>setView(b.dataset.catalogView)));
        if(customerMode){grid.classList.toggle("is-list",true);}else if(!barcodeMode){try{setView(localStorage.getItem("erp.pos.catalogView"));}catch{setView("grid");}}
        function message(text){notice.textContent=text;notice.hidden=!text;}
        function catalogQuantity(p,balance){
            const piece=["PCS","PIECE","PIECES"].includes(String(p.unit||"").trim().toUpperCase());
            return (piece && balance%1000n===0n?String(balance/1000n):format(balance))+(p.unit?" "+p.unit:"");
        }
        function card(p,compact=false){
            const b=document.createElement("button");b.type="button";b.className="pos-product-card";
            b.dataset.productId=String(p.id);
            const picture=document.createElement("div");picture.className="pos-product-picture";
            const fallback=document.createElement("span");fallback.className="pos-product-icon";fallback.setAttribute("aria-hidden","true");fallback.textContent="⚙";
            picture.append(fallback);
            if(p.image){
                const img=document.createElement("img");img.alt="";img.loading="lazy";img.src=p.image;
                img.addEventListener("load",()=>{fallback.hidden=true;});
                img.addEventListener("error",()=>img.remove());picture.append(img);
            }
            const name=document.createElement("strong");name.className="pos-product-name";name.textContent=p.partNumber||p.name;name.title=name.textContent;
            if(compact){
                b.classList.add("pos-compact-row");
                const cell=(className,text)=>{
                    const c=document.createElement("span");c.className=className;c.textContent=text;c.title=text;return c;
                };
                const brand=cell("pos-compact-brand",[p.brand,p.oemNumber?catalog.dataset.oemLabel+": "+p.oemNumber:null].filter(Boolean).join(" · ")||"—");
                const barcode=cell("pos-compact-barcode",(p.barcode||"").trim()||"—");barcode.dir="ltr";
                const balance=itemBalance(p);
                const quantity=stockTracked&&balance!==null?(balance===0n?form.dataset.outOfStock:catalogQuantity(p,balance)):"—";
                const stock=cell("pos-compact-stock",quantity);stock.dir="auto";
                if(stockTracked && balance!==null && balance<=0n)stock.classList.add("pos-compact-empty");
                b.classList.toggle("is-out-of-stock",stockTracked&&stockCheck&&(balance===null||balance<=0n));
                const price=cell("pos-compact-price",milli(p.rate)<=0n?form.dataset.priceNotSet:catalog.dataset.currency+" "+p.rate);price.dir="auto";
                b.append(picture,name,brand,barcode,stock,price);
                return b;
            }
            const meta=document.createElement("span");meta.className="pos-product-meta";
            const unit=document.createElement("span");unit.className="pos-product-code";unit.textContent=p.unit??"";
            const barcode=document.createElement("span");barcode.className="pos-product-barcode";barcode.dir="ltr";
            barcode.textContent=(p.barcode||"").trim()||"—";
            barcode.title=catalog.dataset.barcodeLabel+": "+barcode.textContent;
            if(p.brand||p.oemNumber){
                const details=document.createElement("span");details.className="pos-product-code";
                details.textContent=[p.brand,p.oemNumber?catalog.dataset.oemLabel+": "+p.oemNumber:null].filter(Boolean).join(" · ");
                details.title=details.textContent;
                meta.append(details);
            }
            meta.append(unit,barcode);
            const price=document.createElement("span");price.className="pos-product-price";price.textContent=milli(p.rate)<=0n?form.dataset.priceNotSet:catalog.dataset.currency+" "+p.rate;
            b.append(picture,name,meta,price);
            if(stockTracked){
                const stock=document.createElement("span");stock.className="pos-product-stock";
                const balance=itemBalance(p);
                stock.textContent=balance===null?"—":balance===0n?form.dataset.outOfStock:(balance<0n?(form.dataset.negativeStockLabel||form.dataset.available):form.dataset.available)+": "+catalogQuantity(p,balance);
                stock.classList.toggle("pos-stock-negative",balance!==null&&balance<0n);
                b.classList.toggle("is-out-of-stock",stockCheck&&(balance===null||balance<=0n));
                b.append(stock);
            }
            if(searchDialog){
                const action=document.createElement("span");action.className="pos-product-add";
                action.textContent=catalog.dataset.addLabel;b.append(action);
            }
            return b;
        }
        function listHeading(){
            const heading=document.createElement("div");heading.className="pos-compact-heading";
            for(const label of [searchDialog.dataset.photoLabel,comparison.dataset.partLabel,comparison.dataset.brandLabel,catalog.dataset.barcodeLabel,searchDialog.dataset.stockLabel,comparison.dataset.priceLabel]){
                const cell=document.createElement("span");cell.textContent=label;heading.append(cell);
            }
            return heading;
        }
        // Compare is a presentation-only alternative to the current catalog cards.
        // The same branch-scoped Catalog results and item click handler are used.
        function comparisonTable(items,lowest){
            const table=document.createElement("table");table.className="data-table pos-compare-table";
            const head=document.createElement("thead"),heading=document.createElement("tr");
            for(const label of [comparison.dataset.brandLabel,comparison.dataset.partLabel,comparison.dataset.priceLabel,comparison.dataset.qtyLabel]){
                const th=document.createElement("th");th.scope="col";th.textContent=label;heading.append(th);
            }
            head.append(heading);
            const body=document.createElement("tbody");
            for(const p of items){
                const row=document.createElement("tr");row.dataset.productId=String(p.id);
                const brand=document.createElement("td");brand.textContent=p.brand||"—";
                const part=document.createElement("td"),pick=document.createElement("button");
                pick.type="button";pick.className="pos-compare-pick";pick.textContent=p.partNumber||p.name;pick.title=catalog.dataset.addLabel;
                part.append(pick);
                const price=document.createElement("td");price.className="pos-compare-number";price.dir="ltr";
                price.textContent=milli(p.rate)<=0n?form.dataset.priceNotSet:p.rate;
                const qty=document.createElement("td");qty.className="pos-compare-number";qty.dir="ltr";
                const balance=itemBalance(p);
                qty.textContent=balance===null?"—":catalogQuantity(p,balance);
                if(stockTracked && balance!==null && balance<=0n)qty.classList.add("pos-compare-zero");
                if(lowest!==null && milli(p.rate)===lowest)row.classList.add("pos-compare-low");
                row.append(brand,part,price,qty);body.append(row);
            }
            table.append(head,body);return table;
        }
        function comparisonResults(items){
            const el=(tag,className,text)=>{
                const node=document.createElement(tag);node.className=className;
                if(text!==undefined)node.textContent=text;
                return node;
            };
            const valued=items.map(p=>({p,rate:milli(p.rate)})).filter(x=>x.rate>0n);
            valued.sort((a,b)=>a.rate===b.rate?0:a.rate<b.rate?-1:1);
            const low=valued[0],high=valued[valued.length-1];
            const samePart=items.every(p=>String(p.partNumber||p.name||"").trim().toLowerCase()===String(items[0].partNumber||items[0].name||"").trim().toLowerCase());
            const label=p=>samePart?(p.brand||"—"):[p.brand,p.partNumber||p.name].filter(Boolean).join(" · ")||"—";
            const layout=el("div","pos-compare-layout");
            const panel=el("section","pos-compare-panel");
            const header=el("div","pos-compare-heading"),leftTitle=el("div","pos-compare-heading-copy");
            leftTitle.append(el("h3","pos-compare-title",comparison.dataset.tableTitle),el("p","pos-compare-hint",comparison.dataset.tableHint));
            header.append(leftTitle,el("span","pos-compare-count",items.length+" "+comparison.dataset.itemsLabel));
            panel.append(header,comparisonTable(items,low?.rate??null));
            const chart=el("section","pos-compare-chart");
            chart.append(el("h3","pos-compare-title",comparison.dataset.chartTitle));
            const pageDescription=comparison.dataset.chartCurrentPage+" · "+catalog.dataset.currency;
            chart.append(el("p","pos-compare-hint",samePart?comparison.dataset.chartSamePart+" · "+pageDescription:pageDescription));
            if(!low || !high){
                chart.append(el("p","pos-compare-chart-empty",comparison.dataset.chartNoPrice));
            }else{
                const stats=el("div","pos-compare-stats");
                for(const [entry,caption,key] of [[low,comparison.dataset.chartLow,"low"],[high,comparison.dataset.chartHigh,"high"]]){
                    const stat=el("div","pos-compare-stat pos-compare-"+key);
                    const amount=el("strong","pos-compare-stat-value",format(entry.rate));amount.dir="ltr";
                    stat.append(el("span","pos-compare-stat-label",caption),amount,el("span","pos-compare-stat-name",label(entry.p)));
                    stats.append(stat);
                }
                chart.append(stats);
                const bars=el("div","pos-compare-bars");
                bars.setAttribute("aria-label",comparison.dataset.chartTitle);
                for(const {p,rate} of valued){
                    const row=el("div","pos-compare-bar-row");
                    const name=el("span","pos-compare-bar-label",label(p));name.title=label(p);
                    const track=el("span","pos-compare-bar-track");track.setAttribute("aria-hidden","true");
                    const bar=el("span","pos-compare-bar");
                    if(low.rate!==high.rate){if(rate===low.rate)bar.classList.add("is-low");if(rate===high.rate)bar.classList.add("is-high");}
                    // All bars share a zero baseline and the highest configured price on this page.
                    bar.style.inlineSize=(Number(rate*10000n/high.rate)/100)+"%";
                    track.append(bar);
                    const value=el("strong","pos-compare-bar-value",format(rate));value.dir="ltr";
                    row.append(name,track,value);bars.append(row);
                }
                chart.append(bars);
                const axis=el("div","pos-compare-axis");
                axis.append(el("span","","0"),el("span","",format(high.rate)+" "+catalog.dataset.currency));
                chart.append(axis);
            }
            chart.append(el("p","pos-compare-chart-note",comparison.dataset.chartNote));
            layout.append(panel,chart);return layout;
        }
        function renderResults(items){
            currentItems=items;
            const compare=!!comparison?.checked;
            grid.classList.toggle("is-comparison",compare);
            if(compare && items.length)grid.replaceChildren(comparisonResults(items));
            else if(searchDialog && comparison && grid.classList.contains("is-list") && items.length)
                grid.replaceChildren(listHeading(),...items.map(p=>card(p,true)));
            else grid.replaceChildren(...items.map(p=>card(p)));
        }
        comparison?.addEventListener("change",()=>{renderResults(currentItems);grid.scrollTop=0;});
        async function load(wanted){
            if(barcodeMode)return;
            clearTimeout(timer);
            request?.abort();request=new AbortController();const seq=++sequence;
            pagingBusy();renderResults([]);message(catalog.dataset.loading);
            try{
                const url=new URL(catalog.dataset.url,location.origin);
                url.searchParams.set("q",search.value.trim());url.searchParams.set("page",String(wanted));
                for(const filter of filters)if(filter.value)url.searchParams.set(filter.dataset.filter,filter.value);
                const response=await fetch(url,{headers:{Accept:"application/json"},signal:request.signal});
                if(!response.ok)throw Error("catalog");
                const result=await response.json();if(seq!==sequence)return;
                page=result.page??wanted;lastPage=result.lastPage??page;hasMore=result.hasMore;pageLabel.textContent=page+" / "+lastPage;
                renderResults(result.items);message(result.items.length?"":catalog.dataset.empty);
            }catch(e){
                if(seq!==sequence||e.name==="AbortError")return;
                message(catalog.dataset.error);hasMore=false;
            }finally{if(seq===sequence)pagingReady();}
        }
        search.addEventListener("input",()=>{
            if(barcodeMode)return;
            clearTimeout(timer);request?.abort();++sequence;
            renderResults([]);pagingBusy();message(catalog.dataset.loading);
            timer=setTimeout(()=>load(1),150);
        });
        search.addEventListener("keydown",async e=>{
            if(e.key!=="Enter" || e.isComposing)return;
            e.preventDefault();
            if(e.repeat || form.dataset.submitting)return;
            const term=search.value.trim();
            clearTimeout(timer);
            if(form.dataset.posMode==="barcode" && (!term || term.length>64)){showError(form.dataset.barcodeNotFound);search.focus();return;}
            if(!searchDialog && barcodeEnabled && term && term.length<=64){
                const found=await scanItem(term);
                if(!found && form.dataset.posMode==="barcode"){showError(form.dataset.barcodeNotFound);search.focus();search.select?.();return;}
                // Do not overwrite a newer query while the barcode lookup is in flight.
                if(search.value.trim()!==term && search.value.trim()!=="")return;
            }
            if(barcodeMode){search.focus();return;}
            load(1);
        });
        function openProducts(seed){
            if(!searchDialog)return;
            if(typeof seed==="string")search.value=seed;
            for(const filter of dialogFilters){const source=filters.find(x=>x.dataset.filter===filter.dataset.dialogFilter);if(source){filter.value=source.value;if(window.jQuery)window.jQuery(filter).trigger('change.select2');}}
            if(!searchDialog.open)searchDialog.showModal();
            search.focus();search.select?.();load(1);
        }
        if(searchDialog){
            searchButton?.addEventListener("click",()=>openProducts(scan.value.trim()||search.value));
            for(const filter of filters){
                const refresh=()=>{const mirror=dialogFilters.find(x=>x.dataset.dialogFilter===filter.dataset.filter);if(mirror){mirror.value=filter.value;if(window.jQuery)window.jQuery(mirror).trigger('change.select2');}if(searchDialog.open)load(1);};
                if(window.jQuery)window.jQuery(filter).on("change",refresh);
                else filter.addEventListener("change",refresh);
            }
            for(const filter of dialogFilters){
                const refresh=()=>{
                    const source=filters.find(x=>x.dataset.filter===filter.dataset.dialogFilter);
                    if(source){source.value=filter.value;if(window.jQuery)window.jQuery(source).trigger("change.select2");}
                    load(1);
                };
                // Select2 triggers jQuery change, not a native change listener.
                if(window.jQuery)window.jQuery(filter).on("change",refresh);
                else filter.addEventListener("change",refresh);
            }
            document.getElementById("pos-close-product-search")?.addEventListener("click",()=>searchDialog.close());
            searchDialog.addEventListener("close",()=>{
                clearTimeout(timer);request?.abort();++sequence;scan.focus();
            });
        }
        async function scanOrSearch(){
            const term=scan.value.trim();
            if(barcodeEnabled && term && term.length<=64){
                if(await scanItem(term)){scan.focus();return;}
                if(scan.value.trim()!==term)return;
            }
            openProducts(term);
        }
        let typing;
        if(searchDialog && scan.dataset?.directSearch==="yes")scan.addEventListener("input",()=>{
            clearTimeout(typing);
            const term=scan.value.trim();
            if(term.length<2 || !/[a-zA-Z\u0621-\u064a]/.test(term))return;
            typing=setTimeout(()=>{
                if(document.activeElement!==scan || scanning || searchDialog.open || form.dataset.submitting)return;
                openProducts(term);
                search.setSelectionRange(term.length,term.length);
            },200);
        });
        if(searchDialog)scan.addEventListener("keydown",async e=>{
            clearTimeout(typing);
            if(e.key!=="Enter" || e.isComposing)return;
            e.preventDefault();
            if(!e.repeat && !form.dataset.submitting && scan.value.trim())await scanOrSearch();
        });
        document.getElementById("sale-catalog-retry").addEventListener("click",async()=>{
            if(searchDialog){await scanOrSearch();return;}
            if(form.dataset.posMode==="barcode" && barcodeEnabled){
                const term=search.value.trim();
                if(!term || term.length>64){showError(form.dataset.barcodeNotFound);search.focus();return;}
                if(!await scanItem(term)){showError(form.dataset.barcodeNotFound);search.focus();search.select?.();return;}
                search.focus();return;
            }
            load(1);
        });
        first?.addEventListener("click",()=>{if(page>1)load(1);});
        last?.addEventListener("click",()=>{if(page<lastPage)load(lastPage);});
        prev.addEventListener("click",()=>{if(page>1)load(page-1);});
        next.addEventListener("click",()=>{if(hasMore)load(page+1);});
        grid.addEventListener("click",async e=>{
            const b=e.target.closest("[data-product-id]");
            if(!b || form.dataset.submitting || form.dataset.historyBound==="true" || cardPending>=20)return;
            cardPending++;pending++;sync();error.hidden=true;
            try{
                // Reuse the same authorized item lookup and cart insertion as barcode scanning.
                const found=await item({id:b.dataset.productId});addFound(found);
                if(searchDialog?.open){scan.value="";searchDialog.close();}
            }catch(e){
                if(searchDialog?.open)message(stockMessage(e)||form.dataset.error||form.dataset.invalid);
                else showError(stockMessage(e));
            }
            finally{cardPending--;pending--;sync();}
        });
        if(!searchDialog)load(1);
    }
    loadCart();
    sync();
    const customer=document.getElementById("CustomerId");
    const account=document.getElementById("pos-customer-account");
    if(!barcodeMode){
        if(customer && account){
            const amountLabel=document.getElementById("pos-customer-outstanding"),retry=document.getElementById("pos-customer-account-retry");
            const links=[...account.querySelectorAll("[data-customer-account-link]")];
            let request,sequence=0;
            async function refreshAccount(){
                const id=customer.value,seq=++sequence;request?.abort();
                account.hidden=!/^\d+$/.test(id)||Number(id)<=0;retry.hidden=true;
                for(const link of links){link.removeAttribute("href");link.hidden=true;}
                if(account.hidden){amountLabel.textContent="—";return;}
                amountLabel.textContent=account.dataset.loading;request=new AbortController();
                try{
                    const url=new URL(account.dataset.url,location.origin);url.searchParams.set("customerId",id);
                    const response=await fetch(url,{headers:{Accept:"application/json"},cache:"no-store",signal:request.signal});
                    if(!response.ok)throw Error("account");const result=await response.json();
                    if(seq!==sequence||customer.value!==id)return;
                    if(String(result.customerId)!==id || !/^\d+\.\d{3}$/.test(result.outstanding))throw Error("account");
                    amountLabel.textContent=result.outstanding;
                    for(const link of links){const target=new URL(account.dataset[link.dataset.customerAccountLink],location.origin);target.searchParams.set("customerId",id);link.href=target.href;link.hidden=false;}
                }catch(e){if(seq!==sequence||e.name==="AbortError")return;amountLabel.textContent=account.dataset.error;retry.hidden=false;}
            }
            window.jQuery(customer).on("change",refreshAccount);retry.addEventListener("click",refreshAccount);refreshAccount();
        }
        const popup=document.getElementById("pos-customer-popup");
        if(popup){
            const heading=document.getElementById("pos-customer-popup-title"),body=document.getElementById("pos-customer-popup-body"),
                  status=document.getElementById("pos-customer-popup-status"),closer=document.getElementById("pos-customer-popup-close"),
                  retryPopup=document.getElementById("pos-customer-popup-retry"),tabs=document.getElementById("pos-customer-popup-tabs");
            let popRequest,popSeq=0,kind="accounts",id="",page=1,opener=null,mode="account",invoiceId=0,returnLine=0,fullReturn=false,busy=false,lastUrl=null;
            const positive=v=>Number.isSafeInteger(Number(v))&&Number(v)>0;
            function setStatus(message){status.textContent=message||"";status.hidden=!message;}
            function setBusy(value){busy=value;closer.disabled=value;for(const t of tabs.querySelectorAll("button"))t.disabled=value;}
            function modal(nextMode,button,title){
                mode=nextMode;opener=button;heading.textContent=title;tabs.hidden=mode!=="account";retryPopup.hidden=true;
                if(!popup.open)popup.showModal();closer.focus();
            }
            async function loadContent(url,options={}){
                lastUrl=url;const seq=++popSeq;popRequest?.abort();popRequest=new AbortController();
                body.replaceChildren();setStatus(popup.dataset.loading);retryPopup.hidden=true;
                try{
                    if(url.origin!==location.origin)throw Error("origin");
                    const response=await fetch(url,{headers:{Accept:"text/html"},cache:"no-store",...options,signal:popRequest.signal});
                    if(!response.ok||response.redirected)throw Error("popup");
                    const template=document.createElement("template");template.innerHTML=await response.text();
                    const content=template.content.querySelector("[data-pos-customer-popup-content]");
                    if(!content)throw Error("response");
                    if(seq!==popSeq||!popup.open||!popup.isConnected)return;
                    body.replaceChildren(content);setStatus("");window.initializeSalesReturn?.(body.querySelector("[data-return-preview]")||null);
                }catch(e){if(seq!==popSeq||e.name==="AbortError"||!popup.open)return;setStatus(popup.dataset.error);retryPopup.hidden=!!options.method;}
            }
            function loadPopup(next=1){
                page=next;
                for(const button of tabs.querySelectorAll("[data-pos-popup-tab]"))button.setAttribute("aria-pressed",String(button.dataset.posPopupTab===kind));
                const url=new URL(popup.dataset.url,location.origin);
                url.searchParams.set("kind",kind);url.searchParams.set("customerId",id);url.searchParams.set("page",String(page));
                return loadContent(url);
            }
            function loadReceipt(){
                const url=new URL(popup.dataset.receiptUrl,location.origin);
                url.searchParams.set("id",String(invoiceId));url.searchParams.set("customerId",id);
                return loadContent(url);
            }
            function loadReturn(){
                const url=new URL(popup.dataset.returnUrl,location.origin);
                url.searchParams.set("id",String(invoiceId));url.searchParams.set("posPopup","true");
                if(returnLine)url.searchParams.set("lineId",String(returnLine));
                if(fullReturn)url.searchParams.set("full","true");
                return loadContent(url);
            }
            account?.addEventListener("click",e=>{
                const link=e.target.closest("[data-customer-account-link]");
                if(!link||!link.hasAttribute("href")||!popup.showModal||!positive(customer?.value))return;
                e.preventDefault();kind="accounts";id=customer.value;
                modal("account",link,popup.dataset.accountTitle);loadPopup();
            });
            tabs.addEventListener("click",e=>{
                const button=e.target.closest("[data-pos-popup-tab]");
                if(button&&!busy){kind=button.dataset.posPopupTab;loadPopup();}
            });
            form.addEventListener("click",e=>{
                const receipt=e.target.closest("[data-pos-bound-receipt]"),ret=e.target.closest("[data-pos-bound-return]"),correct=e.target.closest("[data-pos-correct-invoice]");
                if(form.dataset.historyBound!=="true")return;
                if(correct&&form.querySelector("#sale-lines [data-sale-line]")){e.preventDefault();alert(popup.dataset.cartWarning);return;}
                if(receipt&&positive(receipt.dataset.posBoundReceipt)&&positive(receipt.dataset.customerId)){
                    e.preventDefault();invoiceId=Number(receipt.dataset.posBoundReceipt);id=receipt.dataset.customerId;
                    modal("receipt",receipt,popup.dataset.receiptTitle);loadReceipt();
                }else if(ret&&positive(ret.dataset.posBoundReturn)){
                    e.preventDefault();invoiceId=Number(ret.dataset.posBoundReturn);returnLine=positive(ret.dataset.returnLine)?Number(ret.dataset.returnLine):0;fullReturn=ret.dataset.fullReturn==="true";
                    modal("return",ret,popup.dataset.returnTitle);loadReturn();
                }
            });
            body.addEventListener("click",e=>{
                if(busy)return;
                const invoice=e.target.closest("[data-pos-bind-invoice]");
                if(invoice){
                    e.preventDefault();
                    if(form.dataset.historyReady==="true"&&positive(invoice.dataset.posBindInvoice)){
                        const next=Number(invoice.dataset.posBindInvoice);popup.close();
                        form.dispatchEvent(new CustomEvent("pos:bind-invoice",{detail:{id:next}}));
                    }else setStatus(popup.dataset.error);
                    return;
                }
                const b=e.target.closest("[data-pos-popup-page]");
                if(b&&!b.disabled&&positive(b.dataset.posPopupPage))loadPopup(Number(b.dataset.posPopupPage));
                if(e.target.closest("[data-pos-return-recalculate]"))loadReturn();
            });
            body.addEventListener("submit",async e=>{
                const entry=e.target;
                if(!(entry instanceof HTMLFormElement))return;
                e.preventDefault();if(busy||!entry.checkValidity())return;
                const url=new URL(entry.action,location.origin);
                if(url.origin!==location.origin){setStatus(popup.dataset.error);return;}
                if(entry.hasAttribute("data-return-preview")){
                    // Calculation only: no posting, keep same modal.
                    const data=new FormData(entry);await loadContent(url,{method:"POST",body:data});return;
                }
                if(mode!=="receipt"&&mode!=="return")return;
                const data=new FormData(entry);setBusy(true);setStatus(popup.dataset.loading);retryPopup.hidden=true;
                const controls=[...entry.querySelectorAll("button[type=submit],button:not([type])")];for(const b of controls)b.disabled=true;
                let confirmed=false,uncertain=false;
                try{
                    const response=await fetch(url,{method:"POST",body:data,headers:{Accept:"application/json"},cache:"no-store"});
                    if(response.redirected)throw Error("redirect");
                    const result=await response.json();
                    if(!response.ok){setStatus(result.message||popup.dataset.error);uncertain=response.status===409;return;}
                    if(result.saved!==true||Number(result.invoiceId)!==invoiceId)throw Error("response");
                    confirmed=true;const postedId=invoiceId,message=mode==="receipt"?popup.dataset.paid:popup.dataset.returned;
                    setBusy(false);popup.close();
                    if(customer&&account&&!account.hidden)document.getElementById("pos-customer-account-retry")?.click();
                    form.dispatchEvent(new CustomEvent("pos:bind-invoice",{detail:{id:postedId,notice:message}}));
                }catch(e){uncertain=true;setStatus(popup.dataset.unknown);}
                finally{setBusy(false);if(!confirmed&&!uncertain){for(const b of controls)b.disabled=false;}}
            });
            retryPopup.addEventListener("click",()=>{if(mode==="receipt")loadReceipt();else if(mode==="return")loadReturn();else loadPopup(page);});
            closer.addEventListener("click",()=>{if(!busy)popup.close();});
            popup.addEventListener("cancel",e=>{if(busy)e.preventDefault();});
            popup.addEventListener("close",()=>{++popSeq;popRequest?.abort();body.replaceChildren();setStatus("");retryPopup.hidden=true;opener?.focus();});
        }
        if(customerMode && customer && !customer.value){
            const selection=customer.nextElementSibling?.querySelector(".select2-selection");
            (selection||customer).focus();
        }
    }else if(form.dataset.posMode==="barcode")scan?.focus();
    }
    window.initializePosSales=initializePosSales;
    initializePosSales();
})();
