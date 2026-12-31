(()=>{
    const form=document.getElementById("replacement-form");
    if(!form)return;
    const $=window.jQuery,by=id=>document.getElementById(id);
    const invoice=by("br-invoice"),rows=by("br-lines"),error=by("br-error"),paymentWrap=by("br-payment-wrap");
    const paymentChoices=[...paymentWrap.querySelectorAll('input[name="PaymentTypeId"]')],cash=paymentChoices.find(p=>p.dataset.code==="CASH");
    const query=by("br-query"),dialog=by("pos-product-search-dialog"),searchBox=by("pos-product-query"),results=by("sale-catalog-grid"),status=by("sale-catalog-status"),template=by("br-row");
    const brand=by("pos-dialog-brand"),comparison=by("pos-compare-mode"),first=by("sale-catalog-first"),prev=by("sale-catalog-prev"),next=by("sale-catalog-next"),last=by("sale-catalog-last"),pageLabel=by("sale-catalog-page");
    const viewButtons=[...dialog.querySelectorAll("[data-catalog-view]")];
    let currentItems=[],currentPage=1,lastPage=1,request,selected=false;
    const resultLabels={...form.dataset,available:form.dataset.stockLabel,negativeStockLabel:form.dataset.outOfStock};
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
    function showRate(element,label,rate){
        const amount=rate===null||rate===undefined||rate===""?null:fils(rate);
        element.hidden=amount===null;
        element.textContent=amount===null?"":label+": "+money(amount)+" KD";
    }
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
        showRate(item.row.querySelector("[data-old-rate]"),form.dataset.invoiceRate,line?.rate);
        list.replaceChildren();
        const units=(line?.units??[]).filter(u=>u.serial&&!used.has(serialKey(u.serial)));
        for(const unit of units){const opt=document.createElement("option");opt.value=unit.serial;list.append(opt);}
        if(units.length===1&&!serial.value)serial.value=units[0].serial;
        const unit=line?.units?.find(u=>u.serial&&serialKey(u.serial)===serialKey(serial.value))??(line?.units?.length===1?line.units[0]:null);
        serial.setAttribute("aria-required",String(Boolean(line?.requiresSerial)));
        field(item,"NewSerial").setAttribute("aria-required",String(Boolean(serialKey(serial.value))));
        const today=new Date(Date.now()+3*3600000).toISOString().slice(0,10);
        item.row.querySelector("[data-warranty]").textContent=unit?.expiry?unit.expiry.split("-").reverse().join("-")+" · "+(unit.expiry>=today?form.dataset.under:form.dataset.expired):(line?form.dataset.noWarranty:"");
    }
    function refresh(){
        const empty=rows.querySelector(".br-empty-row");
        if(items.length)empty?.remove();
        else if(!empty){
            const tr=document.createElement("tr"),td=document.createElement("td");
            tr.className="br-empty-row";td.colSpan=6;td.className="br-empty";td.textContent=form.dataset.empty;tr.append(td);rows.append(tr);
        }
        let sum=0n;
        for(const item of items){
            const remaining=item.Available-usedStock(item.NewProductId,item);
            const stock=item.row.querySelector("[data-stock]");
            stock.hidden=!item.NewProductId;
            stock.textContent=item.NewProductId?form.dataset.stockLabel+": "+remaining+" PCS":"";
            stock.classList.toggle("br-short",Boolean(item.NewProductId)&&remaining<quantity(item));
            const amount=fils(value(item,"Charge"));if(amount!==null)sum+=amount;
        }
        by("br-count").textContent=items.length;by("br-total").value=money(sum);
        for(const payment of paymentChoices){payment.disabled=sum===0n;if(sum===0n&&!restoring)payment.checked=false;}
        if(sum>0n&&!paymentChoices.some(p=>p.checked)&&cash)cash.checked=true;
    }
    function setNew(item,data){
        item.NewProductId=Number(data.NewProductId)||0;
        item.Available=Number(data.Available)||0;
        item.row.querySelector("[data-new-label]").textContent=data.NewLabel||form.dataset.selectNew;
        showRate(item.row.querySelector("[data-new-rate]"),form.dataset.saleRate,item.NewProductId?data.NewRate:null);
        field(item,"NewSerial").disabled=!item.NewProductId;
    }
    function focusRow(item){
        const old=field(item,"OldProductId");
        if(!old.value){if($(old).hasClass("select2-hidden-accessible"))$(old).select2("open");else old.focus();}
        else field(item,serialKey(value(item,"OldSerial"))?"NewSerial":"Reason").focus();
    }
    function removeRow(item){
        const select=$(field(item,"OldProductId"));if(select.hasClass("select2-hidden-accessible"))select.select2("destroy");
        items.splice(items.indexOf(item),1);item.row.remove();
    }
    function addRow(data,focus=false){
        if(items.length>=100){say(form.dataset.error);return;}
        const row=template.content.firstElementChild.cloneNode(true),item={row};
        setNew(item,data);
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
            removeRow(item);for(const x of items)autofill(x);refresh();
        });
        refresh();
        if(focus)focusRow(item);
    }
    function showStatus(message){status.textContent=message;status.hidden=!message;}
    const available=p=>Number(p.available)-usedStock(p.id);
    const balance=p=>Number.isFinite(available(p))?BigInt(Math.round(available(p)*1000)):null;
    const cardOptions={balance,stockTracked:true,stockCheck:true,labels:resultLabels,currency:"KD",add:true,format:money,milli:v=>ErpFils.pos(v)??0n};
    function choose(product){
        if(!Number.isFinite(Number(product.available))||available(product)<1){say(form.dataset.stockError);return false;}
        if(loading||invoice.value&&!invoiceData){say(form.dataset.invoiceError);return false;}
        const pending=items.find(x=>!x.NewProductId);
        if(!pending&&items.length>=100){say(form.dataset.error);return false;}
        selected=true;dialog.close();query.value="";say("");
        const data={NewProductId:product.id,NewLabel:product.text,NewRate:product.rate,Available:Number(product.available),Quantity:1};
        if(pending){setNew(pending,data);refresh();focusRow(pending);}
        else addRow(data,true);
        return true;
    }
    function render(){
        const list=results.classList.contains("is-list"),compare=!!comparison?.checked;
        results.classList.toggle("is-comparison",compare);
        if(compare&&currentItems.length){
            const panel=window.PosProductCards.comparisonResults(currentItems,{...cardOptions,compareLabels:comparison.dataset});
            for(const row of panel.querySelectorAll("tr[data-product-id]")){
                const product=currentItems.find(p=>String(p.id)===row.dataset.productId),button=row.querySelector("button");
                button.disabled=available(product)<1;
                row.addEventListener("click",()=>{if(!button.disabled)choose(product);});
            }
            results.replaceChildren(panel);
        }else{
            const cards=currentItems.map(product=>{
                const card=window.PosProductCards.card(product,list,cardOptions);
                card.disabled=balance(product)===null||available(product)<1;card.addEventListener("click",()=>choose(product));return card;
            });
            const heading=window.PosProductCards.listHeading([dialog.dataset.photoLabel,dialog.dataset.partLabel,dialog.dataset.brandLabel,
                form.dataset.barcodeLabel,dialog.dataset.stockLabel,dialog.dataset.priceLabel]);
            results.replaceChildren(...(list&&cards.length?[heading,...cards]:cards));
        }
        results.scrollTop=0;
    }
    comparison?.addEventListener("change",render);
    function setView(mode){
        const list=mode==="list";results.classList.toggle("is-list",list);
        for(const button of viewButtons)button.setAttribute("aria-pressed",String(button.dataset.catalogView===(list?"list":"grid")));
        try{localStorage.setItem("erp.pos.catalogView",list?"list":"grid");}catch{}
        render();
    }
    for(const button of viewButtons)button.addEventListener("click",()=>setView(button.dataset.catalogView));
    try{setView(localStorage.getItem("erp.pos.catalogView")||"list");}catch{setView("grid");}
    function pageState(busy){
        first.disabled=prev.disabled=busy||currentPage<=1;next.disabled=last.disabled=busy||currentPage>=lastPage;
        pageLabel.textContent=currentPage+" / "+lastPage;
    }
    async function search(wanted=1,enter=false){
        clearTimeout(timer);request?.abort();request=new AbortController();
        const version=++searchVersion,q=searchBox.value.trim();
        currentItems=[];render();pageState(true);showStatus(form.dataset.searching);
        try{
            const url=new URL(form.dataset.productsUrl,location.origin);
            url.searchParams.set("q",q);url.searchParams.set("page",String(wanted));
            if(brand.value)url.searchParams.set("brandId",brand.value);
            const response=await fetch(url,{headers:{Accept:"application/json"},cache:"no-store",signal:request.signal});
            if(!response.ok)throw Error();
            const data=await response.json();if(version!==searchVersion||!dialog.open)return;
            currentItems=data.items;currentPage=data.page;lastPage=data.lastPage;
            showStatus(currentItems.length?"":form.dataset.searchEmpty);
            const exact=currentItems.filter(x=>x.barcode&&serialKey(x.barcode)===serialKey(q));
            if(enter&&q&&(exact.length===1||(currentItems.length===1&&lastPage===1))&&choose(exact[0]??currentItems[0]))return;
            render();
        }catch(e){if(version===searchVersion&&e.name!=="AbortError")showStatus(form.dataset.searchError);}
        finally{if(version===searchVersion)pageState(false);}
    }
    function openSearch(){
        if(dialog.open)return;
        selected=false;searchBox.value=query.value.trim();dialog.showModal();searchBox.focus();searchBox.select();search(1);
    }
    query.addEventListener("keydown",e=>{if(e.key==="Enter"&&!e.isComposing){e.preventDefault();openSearch();}});
    by("br-search").addEventListener("click",openSearch);
    by("pos-close-product-search").addEventListener("click",()=>dialog.close());
    dialog.addEventListener("close",()=>{clearTimeout(timer);request?.abort();searchVersion++;if(!selected)query.focus();});
    searchBox.addEventListener("input",()=>{clearTimeout(timer);request?.abort();searchVersion++;currentItems=[];render();pageState(true);timer=setTimeout(()=>search(1),150);});
    searchBox.addEventListener("keydown",e=>{
        if(e.key==="Enter"&&!e.isComposing){e.preventDefault();search(1,true);}
        else if(e.key==="ArrowDown"){const card=results.querySelector("button:not(:disabled)");if(card){e.preventDefault();card.focus();}}
    });
    results.addEventListener("keydown",e=>{
        if(!["ArrowDown","ArrowUp","ArrowLeft","ArrowRight"].includes(e.key))return;
        const buttons=[...results.querySelectorAll("button:not(:disabled)")],i=buttons.indexOf(document.activeElement);
        if(i<0)return;
        e.preventDefault();buttons[(i+((e.key==="ArrowDown"||e.key==="ArrowRight")?1:-1)+buttons.length)%buttons.length]?.focus();
    });
    brand.addEventListener("change",()=>search(1));
    first.addEventListener("click",()=>search(1));prev.addEventListener("click",()=>search(currentPage-1));
    next.addEventListener("click",()=>search(currentPage+1));last.addEventListener("click",()=>search(lastPage));
    document.addEventListener("keydown",e=>{if(e.key==="F2"&&!e.repeat){e.preventDefault();openSearch();}});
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
            by("br-purchase-date").value=data.purchaseDate?data.purchaseDate.split("-").reverse().join("-"):"";
            if(!items.length&&data.lines?.length)addRow({Quantity:1});
            else for(const item of items)autofill(item);
            say(data.lines?.length?"":form.dataset.noSerial);
        }catch{if(version===invoiceVersion)say(form.dataset.invoiceError);}
        finally{if(version===invoiceVersion)loading=false;}
    }
    const hasSelectedNew=()=>items.some(x=>x.NewProductId);
    $(invoice).on("select2:selecting select2:clearing",e=>{if(hasSelectedNew()){e.preventDefault();say(form.dataset.sourceError);}});
    $(invoice).on("change",()=>{
        if(invoice.value===priorInvoice)return;
        if(hasSelectedNew()){ $(invoice).val(priorInvoice).trigger("change.select2");say(form.dataset.sourceError);return;}
        for(const item of [...items])removeRow(item);
        refresh();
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
            if(!item.NewProductId||!old||!reason||!Number.isInteger(qty)||qty<1||qty>1000||amount===null||(qty!==1&&(oldSerial||newSerial)))return form.dataset.error;
            if(!Number.isFinite(item.Available)||item.Available-usedStock(item.NewProductId,item)<qty)return form.dataset.stockError;
            if(invoice.value&&(!source||Number(source.remaining)-usedOld(old,item)<qty||(source.requiresSerial&&!source.units?.some(u=>serialKey(u.serial)===serialKey(oldSerial)&&u.serial))))return form.dataset.error;
            if(oldSerial&&!newSerial)return form.dataset.serialError;
            for(const key of [serialKey(oldSerial),serialKey(newSerial)].filter(Boolean)){
                if(serials.has(key))return form.dataset.duplicateSerial;
                serials.add(key);
            }
            sum+=amount;
        }
        if(sum>0n&&!paymentChoices.some(p=>p.checked&&!p.disabled))return form.dataset.paymentError;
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
