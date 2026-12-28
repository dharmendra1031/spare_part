(()=>{
    const form=document.getElementById("replacement-form");
    if(!form)return;
    const $=window.jQuery,by=id=>document.getElementById(id);
    const invoice=by("br-invoice"),rows=by("br-lines"),error=by("br-error"),payment=by("br-payment"),paymentWrap=by("br-payment-wrap");
    const query=by("br-query"),results=by("br-search-results"),status=by("br-search-status"),template=by("br-row");
    const items=[],initial=JSON.parse(by("br-initial").textContent||"[]");
    let restoring=true,invoiceData=null,invoiceVersion=0,priorInvoice=invoice.value,loading=false,searchVersion=0,timer,sequence=0;
    const say=message=>{
        error.textContent=message||"";error.hidden=true;
        if(message)document.dispatchEvent(new CustomEvent("erp:save-feedback",{detail:{kind:"error",text:message}}));
    };
    const fils=v=>String(v??"").trim()===""?0n:ErpFils.bounded(String(v).trim());
    const money=ErpFils.format,serialKey=v=>String(v??"").trim().toUpperCase();
    const field=(item,key)=>item.row.querySelector('[data-field="'+key+'"]');
    const value=(item,key)=>field(item,key).value;
    const quantity=item=>Number(value(item,"Quantity"))||0;
    const usedStock=(id,except)=>items.filter(x=>x!==except&&String(x.NewProductId)===String(id)).reduce((n,x)=>n+quantity(x),0);
    const usedOld=(id,except)=>items.filter(x=>x!==except&&value(x,"OldProductId")===String(id)).reduce((n,x)=>n+quantity(x),0);
    const usedSerials=except=>new Set(items.filter(x=>x!==except).flatMap(x=>[serialKey(value(x,"OldSerial")),serialKey(value(x,"NewSerial"))]).filter(Boolean));
    const original=item=>invoiceData?.lines?.find(x=>String(x.productId)===value(item,"OldProductId"));
    function setOld(item,id,label){
        const select=field(item,"OldProductId"),key=String(id);
        if(![...select.options].some(x=>x.value===key))select.add(new Option(label,key));
        $(select).val(key).trigger("change.select2");
    }
    function autofill(item){
        if(!value(item,"OldProductId")){
            const eligible=(invoiceData?.lines??[]).filter(x=>Number(x.remaining)-usedOld(x.productId,item)>0);
            if(eligible.length===1)setOld(item,eligible[0].productId,eligible[0].text);
        }
        const line=original(item),used=usedSerials(item),serial=field(item,"OldSerial"),list=item.row.querySelector("datalist");
        list.replaceChildren();
        const units=(line?.units??[]).filter(u=>u.serial&&!used.has(serialKey(u.serial)));
        for(const unit of units){const opt=document.createElement("option");opt.value=unit.serial;list.append(opt);}
        if(units.length===1&&!serial.value)serial.value=units[0].serial;
        const unit=line?.units?.find(u=>u.serial&&serialKey(u.serial)===serialKey(serial.value))??(line?.units?.length===1?line.units[0]:null);
        serial.setAttribute("aria-required",String(Boolean(line?.requiresSerial)));
        field(item,"NewSerial").setAttribute("aria-required",String(Boolean(serialKey(serial.value))));
        const today=new Date(Date.now()+3*3600000).toISOString().slice(0,10);
        item.row.querySelector("[data-warranty]").textContent=unit?.expiry?unit.expiry+" · "+(unit.expiry>=today?form.dataset.under:form.dataset.expired):(line?form.dataset.noWarranty:"");
    }
    function refresh(){
        const empty=rows.querySelector(".br-empty-row");
        if(items.length)empty?.remove();
        else if(!empty){
            const tr=document.createElement("tr"),td=document.createElement("td");
            tr.className="br-empty-row";td.colSpan=8;td.className="br-empty";td.textContent=form.dataset.empty;tr.append(td);rows.append(tr);
        }
        let sum=0n;
        for(const item of items){
            const remaining=item.Available-usedStock(item.NewProductId,item);
            const stock=item.row.querySelector("[data-stock]");
            stock.textContent=form.dataset.stockLabel+": "+remaining+" PCS";
            stock.classList.toggle("br-short",remaining<quantity(item));
            const amount=fils(value(item,"Charge"));if(amount!==null)sum+=amount;
        }
        by("br-count").textContent=items.length;by("br-total").textContent=money(sum);
        paymentWrap.hidden=sum===0n;payment.disabled=sum===0n;payment.setAttribute("aria-required",String(sum>0n));
        if(sum===0n&&!restoring)payment.value="";
    }
    function addRow(data,focus=false){
        if(items.length>=100){say(form.dataset.error);return;}
        const row=template.content.firstElementChild.cloneNode(true),item={row,NewProductId:Number(data.NewProductId),Available:Number(data.Available)};
        item.row.querySelector("[data-new-label]").textContent=data.NewLabel;
        const list=row.querySelector("datalist");list.id="br-serials-"+(++sequence);field(item,"OldSerial").setAttribute("list",list.id);
        for(const key of ["OldSerial","NewSerial","Quantity","Charge","Reason"])field(item,key).value=data[key]??(key==="Quantity"?"1":"");
        if(data.OldProductId)setOld(item,data.OldProductId,data.OldLabel||String(data.OldProductId));
        items.push(item);rows.append(row);autofill(item);
        window.initializeSearchSelects?.(row);
        $(field(item,"OldProductId")).on("select2:select select2:clear",()=>{field(item,"OldSerial").value="";autofill(item);refresh();});
        field(item,"OldSerial").addEventListener("input",()=>{for(const x of items)autofill(x);});
        field(item,"NewSerial").addEventListener("input",()=>{for(const x of items)autofill(x);});
        for(const key of ["Charge","Quantity"])field(item,key).addEventListener("input",refresh);
        row.querySelector("[data-remove]").addEventListener("click",()=>{
            const select=$(field(item,"OldProductId"));if(select.hasClass("select2-hidden-accessible"))select.select2("destroy");
            items.splice(items.indexOf(item),1);row.remove();for(const x of items)autofill(x);refresh();
        });
        refresh();
        if(focus){
            const old=field(item,"OldProductId");
            if(!old.value){if($(old).hasClass("select2-hidden-accessible"))$(old).select2("open");else old.focus();}
            else field(item,serialKey(value(item,"OldSerial"))?"NewSerial":"Reason").focus();
        }
    }
    function showStatus(message){status.textContent=message;status.hidden=!message;}
    function clearSearch(){clearTimeout(timer);searchVersion++;query.value="";results.replaceChildren();results.hidden=true;showStatus("");}
    function choose(product){
        const available=Number(product.available);
        if(!Number.isFinite(available)||available-usedStock(product.id)<1){say(form.dataset.stockError);return;}
        if(loading||invoice.value&&!invoiceData){say(form.dataset.invoiceError);return;}
        clearSearch();say("");addRow({NewProductId:product.id,NewLabel:product.text,Available:available,Quantity:1},true);
    }
    async function search(enter=false){
        clearTimeout(timer);
        const version=++searchVersion,q=query.value.trim();
        results.replaceChildren();results.hidden=true;
        if(!q){showStatus("");return;}
        showStatus(form.dataset.searching);
        try{
            const response=await fetch(form.dataset.productsUrl+"?q="+encodeURIComponent(q),{headers:{Accept:"application/json"},cache:"no-store"});
            if(!response.ok)throw Error();
            const list=await response.json();
            if(version!==searchVersion||query.value.trim()!==q)return;
            showStatus(list.length?"":form.dataset.searchEmpty);
            const exact=list.filter(x=>x.barcode&&serialKey(x.barcode)===serialKey(q));
            if(enter&&(exact.length===1||list.length===1)){choose(exact[0]??list[0]);return;}
            for(const product of list){
                const button=document.createElement("button"),name=document.createElement("strong"),detail=document.createElement("small");
                button.type="button";button.className="br-result";name.textContent=product.text;
                const available=Number(product.available)-usedStock(product.id);
                detail.textContent=[product.barcode,form.dataset.stockLabel+": "+available+" PCS"].filter(Boolean).join(" · ");
                button.append(name,detail);button.disabled=available<1;
                button.addEventListener("click",()=>choose(product));results.append(button);
            }
            results.hidden=!list.length;
        }catch{if(version===searchVersion)showStatus(form.dataset.searchError);}
    }
    query.addEventListener("input",()=>{searchVersion++;clearTimeout(timer);results.replaceChildren();results.hidden=true;timer=setTimeout(()=>search(),250);});
    query.addEventListener("keydown",e=>{if(e.key==="Enter"){e.preventDefault();search(true);}else if(e.key==="Escape"){e.preventDefault();clearSearch();}});
    by("br-search").addEventListener("click",()=>search());
    async function loadInvoice(){
        const version=++invoiceVersion,id=invoice.value;
        invoiceData=null;by("br-purchase-date").value="";
        by("br-purchase-wrap").hidden=!id;
        by("br-customer").readOnly=Boolean(id);by("br-mobile").readOnly=Boolean(id);
        if(!id){loading=false;return;}
        by("br-customer").value="";by("br-mobile").value="";loading=true;
        try{
            const response=await fetch(form.dataset.infoUrl+"?id="+encodeURIComponent(id),{headers:{Accept:"application/json"},cache:"no-store"});
            if(!response.ok)throw Error();
            const data=await response.json();if(version!==invoiceVersion)return;
            invoiceData=data;
            by("br-customer").value=data.customerName||"";by("br-mobile").value=data.customerMobile||"";
            by("br-purchase-date").value=data.purchaseDate||"";
            for(const item of items)autofill(item);
            say(data.lines?.length?"":form.dataset.noSerial);
        }catch{if(version===invoiceVersion)say(form.dataset.invoiceError);}
        finally{if(version===invoiceVersion)loading=false;}
    }
    $(invoice).on("select2:selecting select2:clearing",e=>{if(items.length){e.preventDefault();say(form.dataset.sourceError);}});
    $(invoice).on("change",()=>{
        if(invoice.value===priorInvoice)return;
        if(items.length){$(invoice).val(priorInvoice).trigger("change.select2");say(form.dataset.sourceError);return;}
        if(priorInvoice){by("br-customer").value="";by("br-mobile").value="";}
        priorInvoice=invoice.value;loadInvoice();
    });
    function validate(){
        if(loading||invoice.value&&!invoiceData)return form.dataset.invoiceError;
        if(!items.length)return form.dataset.error;
        let sum=0n;const serials=new Set();
        for(const item of items){
            const old=value(item,"OldProductId"),reason=value(item,"Reason"),qty=quantity(item),amount=fils(value(item,"Charge"));
            const oldSerial=value(item,"OldSerial").trim(),newSerial=value(item,"NewSerial").trim(),source=original(item);
            if(!old||!reason||!Number.isInteger(qty)||qty<1||qty>1000||amount===null||(qty!==1&&(oldSerial||newSerial)))return form.dataset.error;
            if(!Number.isFinite(item.Available)||item.Available-usedStock(item.NewProductId,item)<qty)return form.dataset.stockError;
            if(invoice.value&&(!source||Number(source.remaining)-usedOld(old,item)<qty||(source.requiresSerial&&!source.units?.some(u=>serialKey(u.serial)===serialKey(oldSerial)&&u.serial))))return form.dataset.error;
            if(oldSerial&&!newSerial)return form.dataset.serialError;
            for(const key of [serialKey(oldSerial),serialKey(newSerial)].filter(Boolean)){
                if(serials.has(key))return form.dataset.duplicateSerial;
                serials.add(key);
            }
            sum+=amount;
        }
        if(sum>0n&&!payment.value)return form.dataset.paymentError;
        return "";
    }
    form.addEventListener("submit",e=>{
        const message=validate();if(message){e.preventDefault();say(message);return;}
        const hidden=by("br-hidden-lines");hidden.replaceChildren();
        items.forEach((item,i)=>{
            const data={NewProductId:item.NewProductId,OldProductId:value(item,"OldProductId"),OldSerial:value(item,"OldSerial").trim(),
                NewSerial:value(item,"NewSerial").trim(),Reason:value(item,"Reason"),Quantity:quantity(item),Charge:money(fils(value(item,"Charge")))};
            for(const [key,val] of Object.entries(data)){const input=document.createElement("input");input.type="hidden";input.name="Lines["+i+"]."+key;input.value=val;hidden.append(input);}
        });
    },true);
    for(const item of initial)addRow(item);
    restoring=false;refresh();if(invoice.value)loadInvoice();
})();
