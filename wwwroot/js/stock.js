(() => {
    const form = document.getElementById("stock-form");
    if (!form) return;
    const lines = document.getElementById("stock-lines");
    const template = document.getElementById("stock-template");
    const scan=document.getElementById("stock-barcode");
    const error=document.getElementById("stock-error"),empty=document.getElementById("stock-empty"),post=document.getElementById("stock-post"),table=document.getElementById("stock-entry-table");
    let adding=false;
    const searchOpen=document.getElementById("stock-search-open"),dialog=document.getElementById("transaction-product-dialog");
    const barcodeEnabled=form.dataset.barcodeEnabled==="true";
    function showError(message=""){if(error){error.textContent=message;error.hidden=!message;}}
    const kind = form.querySelector("[name=Kind]");
    const destination = document.getElementById("stock-destination");
    const branch = destination.querySelector("select");
    let index = lines.children.length;
    const inbound=()=>['1','2','4'].includes(kind.value);
    const canCost=form.dataset.canCost!=="false";
    const costEditable=()=>canCost&&inbound();
    const checkOutgoingStock=()=>!inbound()&&form.dataset.negativeStock!=="true";
    const unavailable=item=>item.currentQuantity!=null&&Number(item.currentQuantity)<=0;
    const adjustment=()=>['4','5'].includes(kind.value);
    const priceVisible=()=>['1','2'].includes(kind.value);
    const priceEditable=()=>kind.value==="1"&&form.dataset.canPrice==="true";
    function syncPrice(row){
        const price=row.querySelector("[data-selling-price]"),expected=row.querySelector("[data-expected-price]");
        if(!price||!expected)return;
        price.disabled=expected.disabled=!priceEditable();
        if(!priceEditable())price.value=row.dataset.currentPrice||"";
    }
    const rowState=new WeakMap();
    const max=999999999999999999n;
    const fils=globalThis.ErpFils || require("./fils.js");
    const milli=value=>{const n=fils.bounded(value);if(n===null)throw Error("invalid decimal");return n;};
    const format=fils.format;
    const fields=row=>({product:row.querySelector("[data-stock-product]"),qty:row.querySelector("[data-stock-qty]"),cost:row.querySelector("[data-unit-cost]"),total:row.querySelector("[data-line-total]"),message:row.querySelector("[data-cost-message]")});
    function state(row){if(!rowState.has(row))rowState.set(row,{seq:0,pending:false});return rowState.get(row);}
    function updateFooter(){
        const count=document.getElementById("stock-item-count"),qtyTotal=document.getElementById("stock-total-qty");
        const costTotal=document.getElementById("stock-footer-cost-value"),costBand=document.getElementById("stock-footer-cost");
        if(!count||!qtyTotal||!costBand||!costTotal)return;
        const rows=[...lines.children];
        count.textContent=String(rows.length);
        const units=new Set(rows.map(r=>r.querySelector("[data-stock-unit]")?.textContent.trim()||""));
        const quantities=rows.map(r=>fils.bounded(fields(r).qty.value));
        qtyTotal.textContent=units.size>1?qtyTotal.dataset.mixed:quantities.some(v=>v===null)?"—":format(quantities.reduce((a,b)=>a+b,0n));
        const headerQty=document.getElementById("stock-header-qty"),headerCost=document.getElementById("stock-header-cost"),headerCostField=document.getElementById("stock-header-cost-field");
        if(headerQty)headerQty.value=qtyTotal.textContent;
        costBand.hidden=!costEditable();
        if(headerCostField)headerCostField.hidden=!costEditable();
        if(costEditable()){
            const costs=rows.map(r=>fils.bounded(fields(r).total.value));
            costTotal.textContent=costs.some(v=>v===null)?"—":format(costs.reduce((a,b)=>a+b,0n));if(headerCost)headerCost.value=costTotal.textContent;
        }
    }
    function updateAdjustment(row){
        const before=row.querySelector("[data-stock-before]"),after=row.querySelector("[data-stock-after]"),qty=fields(row).qty;
        if(!before||!after||!qty)return;
        before.textContent=after.textContent="—";after.classList.remove("validation");
        if(!adjustment()||!row.dataset.beforeQty)return;
        try{
            const raw=row.dataset.beforeQty;
            const b=raw.startsWith("-")?-milli(raw.slice(1)):milli(raw);
            const signed=format;
            before.textContent=signed(b);
            const q=milli(qty.value),next=b+(kind.value==="4"?q:-q);
            if(q<=0n||q>max)return;
            after.textContent=signed(next);
            after.classList.toggle("validation",next<0n);
        }catch{/* Incomplete quantity: leave preview blank. */}
    }
    function calculate(row){
        updateAdjustment(row);
        const {qty,cost,total}=fields(row);
        if(!qty||!cost||!total)return true;
        total.value="";
        cost.setCustomValidity("");
        if(!costEditable()||cost.value===""||qty.value==="")return true;
        try{
            const q=milli(qty.value),u=milli(cost.value),sum=(q*u+500n)/1000n;
            if(q<=0n||sum>max)throw Error("range");
            total.value=format(sum);
            return true;
        }catch{
            cost.setCustomValidity(form.dataset.costInvalid);
            return false;
        }
    }
    async function loadCost(row){
        const {product,cost,message}=fields(row);
        if(!product||!cost||!message)return;
        const s=state(row),seq=++s.seq,id=product.value;
        s.pending=false;cost.value="";message.textContent="";calculate(row);
        if(!costEditable()||!id||id==="0")return;
        s.pending=true;message.textContent=form.dataset.costLoading;
        try{
            const response=await fetch(form.dataset.costUrl+"?id="+encodeURIComponent(id),{headers:{Accept:"application/json"},cache:"no-store"});
            if(!response.ok)throw Error("lookup");
            const result=await response.json();
            const value=result.unitCost==null?null:milli(result.unitCost);
            if(value!==null&&value>max)throw Error("range");
            if(s.seq!==seq||product.value!==id||!costEditable())return;
            if(typeof result.currentQuantity==="string")row.dataset.beforeQty=result.currentQuantity;
            cost.value=value===null?"":format(value);message.textContent="";
        }catch{
            if(s.seq===seq)message.textContent=form.dataset.costError;
        }finally{
            if(s.seq===seq){s.pending=false;calculate(row);updateFooter();}
        }
    }
    lines.addEventListener("input",event=>{
        const row=event.target.closest("[data-stock-line]");
        if(!row)return;
        const f=fields(row);
        if(event.target===f.cost){const s=state(row);s.seq++;s.pending=false;f.message.textContent="";}
        if(event.target===f.cost||event.target===f.qty){calculate(row);updateFooter();}
    });
    const passwordDialog=document.getElementById("stock-adjustment-password-dialog");
    const password=document.getElementById("stock-adjustment-password");
    let adjustmentConfirmed=false,adjustmentSubmitter=post;
    function clearAdjustmentPassword(){
        if(password){password.value="";password.disabled=true;}
    }
    function confirmAdjustment(){
        if(!password.reportValidity())return;
        adjustmentConfirmed=true;
        passwordDialog.close();
        form.requestSubmit(adjustmentSubmitter);
        adjustmentConfirmed=false;
        clearAdjustmentPassword();
    }
    if(passwordDialog){
        document.getElementById("stock-adjustment-confirm").addEventListener("click",confirmAdjustment);
        document.getElementById("stock-adjustment-cancel").addEventListener("click",()=>passwordDialog.close());
        passwordDialog.addEventListener("close",()=>{if(!adjustmentConfirmed)clearAdjustmentPassword();});
        password.addEventListener("keydown",event=>{
            if(event.key==="Enter"&&!event.isComposing){event.preventDefault();if(!event.repeat)confirmAdjustment();}
        });
        window.addEventListener("pageshow",()=>{clearAdjustmentPassword();if(passwordDialog.open)passwordDialog.close();});
    }
    form.addEventListener("submit",event=>{
        if(adding||!lines.children.length){event.preventDefault();event.stopImmediatePropagation();showError(adding?form.dataset.busy:form.dataset.empty);return;}
        if([...lines.children].some(row=>state(row).pending||!calculate(row))){
            event.preventDefault();
            event.stopImmediatePropagation();
            const row=[...lines.children].find(r=>state(r).pending||!calculate(r));
            const f=fields(row);
            if(f.message)f.message.textContent=state(row).pending?form.dataset.costLoading:form.dataset.costInvalid;
            return;
        }
        if(adjustment() && passwordDialog && !adjustmentConfirmed){
            event.preventDefault();
            event.stopImmediatePropagation();
            if(!passwordDialog.open){adjustmentSubmitter=event.submitter||post;password.disabled=false;passwordDialog.showModal();password.focus();}
        }
    },true);
    let previousInbound=costEditable(), previousKind=kind.value;
    function syncDestination() {
        if (kind.value === "1" && previousKind !== "1" && lines.children.length) {
            kind.value = previousKind;
            window.jQuery?.(kind).trigger("change.select2");
            showError(form.dataset.openingSwitch);
            return;
        }
        previousKind=kind.value;
        const number=document.getElementById("stock-voucher-number"),title=document.getElementById("stock-page-title");
        const option=kind.selectedOptions?.[0];
        if(number&&option)number.value=option.dataset.number||"";
        if(title&&option)title.textContent=option.dataset.title||title.textContent;
        for(const id of ["stock-history-link","stock-cancel-link"]){
            const link=document.getElementById(id);
            if(link){const url=new URL(link.href);url.searchParams.set("kind",kind.value);link.href=url.toString();}
        }
        const transfer = kind.value === "7";
        destination.hidden = !transfer;
        branch.disabled = !transfer;
        branch.required = transfer;
        const increasing=costEditable();
        form.classList.toggle("stock-adjustment-form",adjustment());
        table?.classList.toggle("stock-price-grid",priceVisible());
        form.querySelectorAll("[data-stock-price-column],[data-stock-price-hint]").forEach(el=>el.hidden=!priceVisible());
        table?.classList.toggle("stock-adjustment-grid",adjustment());
        form.querySelectorAll("[data-adjustment-column],[data-adjustment-hint]").forEach(el=>el.hidden=!adjustment());
        form.querySelectorAll("[data-normal-quantity]").forEach(el=>el.hidden=adjustment());
        if(table){table.classList.toggle("stock-outbound",!increasing);table.querySelectorAll(".stock-entry-head [data-stock-cost],.stock-entry-head [data-stock-total],.stock-input-row [data-stock-cost],.stock-input-row [data-stock-total]").forEach(el=>el.hidden=!increasing);}
        lines.querySelectorAll('[data-stock-cost]').forEach(el=>{el.hidden=!increasing;const input=el.querySelector('input');input.disabled=!increasing;if(!increasing)input.value='';});
        lines.querySelectorAll('[data-stock-total]').forEach(el=>{el.hidden=!increasing;});
        for(const row of lines.children){
            if(!increasing){const s=state(row);s.seq++;s.pending=false;const f=fields(row);if(f.message)f.message.textContent="";}
            else if(!previousInbound)loadCost(row);
            const identity=row.querySelector("[data-stock-code]");
            if(identity)identity.textContent=(adjustment()?identity.dataset.brand:identity.dataset.code)||"—";
            syncPrice(row);calculate(row);
        }
        previousInbound=increasing;
        updateFooter();
        if (!transfer) {
            branch.value = "";
            window.jQuery?.(branch).trigger("change.select2");
        }
    }
    function syncRows() {
        if(empty)empty.hidden=lines.children.length>0;
        if(post)post.disabled=adding||!lines.children.length;
        if(searchOpen)searchOpen.disabled=adding||lines.children.length>=100;
        if(scan)scan.disabled=adding||lines.children.length>=100;
        [...lines.children].forEach((row,i)=>{const seq=row.querySelector("[data-stock-seq]");if(seq)seq.textContent=String(i+1);});
        const nextSeq=document.getElementById("stock-next-seq");if(nextSeq)nextSeq.textContent=String(lines.children.length+1);
        updateFooter();
        kind.disabled=adding;
        window.jQuery?.(kind).trigger("change.select2");
    }
    if(window.jQuery) window.jQuery(kind).on("change.stock",syncDestination);
    else kind.addEventListener("change", syncDestination);
    async function addProduct(params,fromScan=false){
        if(adding||form.dataset.submitting){showError(form.dataset.busy);return;}
        adding=true;showError();syncRows();
        let added=false;
        const scanned=scan?.value;
        const opening=kind.value==="1";
        try{
            if(opening && params.id && [...lines.children].some(r=>fields(r).product?.value===String(params.id))){
                showError(form.dataset.duplicate);return;
            }
            const response=await fetch(form.dataset.costUrl+"?"+Object.entries({...params,kind:kind.value}).map(([k,v])=>k+"="+encodeURIComponent(v)).join("&"),{headers:{Accept:"application/json"},cache:"no-store"});
            if(response.status===409 && opening){showError(form.dataset.openingExists);return;}
            if(response.status===404 && fromScan && dialog){openProductSearch(scanned);return;}
            if(!response.ok)throw Error("lookup");
            const item=await response.json(),id=String(item.id);
            if(checkOutgoingStock()&&unavailable(item)){showError(form.dataset.outOfStock);return;}
            if(!/^\d+$/.test(id)||Number(id)<=0||typeof item.text!=="string")throw Error("lookup");
            const cost=item.unitCost==null?null:milli(item.unitCost);if(cost!==null&&cost>max)throw Error("range");
            let row=[...lines.children].find(r=>fields(r).product?.value===id);
            if(row){
                if(opening){showError(form.dataset.duplicate);fields(row).qty.focus();fields(row).qty.select();return;}
                if(typeof item.currentQuantity==="string")row.dataset.beforeQty=item.currentQuantity;
                const f=fields(row),q=milli(f.qty.value||"0")+1000n;
                if(q>max)throw Error("range");
                f.qty.value=format(q);calculate(row);
            }else{
                if(lines.children.length>=100){showError(form.dataset.limit);return;}
                lines.insertAdjacentHTML("beforeend",template.innerHTML.replaceAll("__index__",String(index++)));
                row=lines.lastElementChild;
                const f=fields(row);f.product.value=id;
                if(typeof item.currentQuantity==="string")row.dataset.beforeQty=item.currentQuantity;
                row.querySelector("[data-product-label]").textContent=item.name||item.text;
                const identity=row.querySelector("[data-stock-code]");
                if(identity){identity.dataset.brand=item.brand||"";identity.dataset.code=item.code||"";}
                for(const [selector,value] of [["[data-stock-barcode]",item.barcode],["[data-stock-code]",item.code],["[data-stock-unit]",item.unit]]){
                    const cell=row.querySelector(selector);if(cell)cell.textContent=value??"";
                }
                row.dataset.currentPrice=item.salePrice||"0.000";
                const price=row.querySelector("[data-selling-price]"),expected=row.querySelector("[data-expected-price]");
                if(price&&expected){expected.value=row.dataset.currentPrice;price.value=priceEditable()&&milli(row.dataset.currentPrice)===0n?"":row.dataset.currentPrice;}
                f.qty.value="1";f.cost.value=costEditable()&&cost!==null?format(cost):"";
                syncDestination();calculate(row);
            }
            added=true;
            if(scan)scan.value="";
            if(!fromScan){const qty=fields(row).qty;qty.focus();qty.select();}
        }catch{showError(form.dataset.itemError);}
        finally{
            adding=false;
            syncRows();
            if((fromScan||!added)&&scan&&!scan.disabled&&!dialog?.open){scan.focus();if(!added)scan.select();}
        }
    }
    function scanProduct(){
        const term=scan?.value.trim()||"";
        if(barcodeEnabled && term && term.length<=64)addProduct({barcode:term},true);
        else if(dialog)openProductSearch(term);
    }
    scan?.addEventListener("keydown",e=>{if(e.key==="Enter"&&!e.isComposing){e.preventDefault();e.stopPropagation();if(!e.repeat)scanProduct();}});
    // Search stays outside the posting form; selecting a result always reuses ItemCost.
    const picker=dialog?createInventoryItemPicker({
        url:form.dataset.productUrl,
        describe:item=>({barcode:item.barcode,brand:item.brand||"—",name:item.name,unit:item.unit,
            cost:item.unitCost,stock:item.currentQuantity,sale:item.salePrice,
            out:unavailable(item),blocked:unavailable(item)&&checkOutgoingStock()}),
        choose:(item,close)=>{
            if(adding||form.dataset.submitting)return form.dataset.busy;
            close();addProduct({id:item.id});
        },
        onClose:()=>{if(scan&&!scan.disabled&&document.activeElement===document.body)scan.focus();}
    }):null;
    function openProductSearch(term=""){
        if(!form.dataset.submitting)picker?.open(term);
    }
    searchOpen?.addEventListener("click",()=>openProductSearch(scan?.value.trim()));
    lines.addEventListener("click", event => {
        const button=event.target.closest("[data-stock-remove]");
        if (!button) return;
        const row=button.closest("[data-stock-line]");
        const s=state(row);s.seq++;s.pending=false;
        row.remove();
        syncRows();
    });
    syncDestination();
    syncRows();
})();
