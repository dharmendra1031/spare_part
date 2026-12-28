(()=>{
    const form=document.getElementById("replacement-form");
    if(!form)return;
    const $=window.jQuery,by=id=>document.getElementById(id);
    const old=by("br-old"),fresh=by("br-new"),invoice=by("br-invoice"),qty=by("br-quantity"),charge=by("br-charge");
    const error=by("br-error"),rows=by("br-lines"),hidden=by("br-hidden-lines"),payment=by("br-payment"),paymentWrap=by("br-payment-wrap");
    const oldSerial=by("br-old-serial"),newSerial=by("br-new-serial"),reason=by("br-reason");
    let items=JSON.parse(by("br-initial").textContent||"[]"),invoiceData=null,available=null,loading=false,invoiceVersion=0,priorInvoice=invoice.value;
    const say=message=>{
        error.textContent=message||"";error.hidden=true;
        if(message)document.dispatchEvent(new CustomEvent("erp:save-feedback",{detail:{kind:"error",text:message}}));
    };
    const fils=value=>{
        const s=String(value??"").trim();
        if(!s)return 0n;
        if(!/^\d{1,15}(\.\d{1,3})?$/.test(s))return null;
        const [whole,decimal=""]=s.split(".");
        return BigInt(whole)*1000n+BigInt(decimal.padEnd(3,"0"));
    };
    const money=value=>String(value/1000n)+"."+String(value%1000n).padStart(3,"0");
    const usedStock=id=>items.filter(x=>String(x.NewProductId)===String(id)).reduce((sum,x)=>sum+Number(x.Quantity),0);
    const usedOld=id=>items.filter(x=>String(x.OldProductId)===String(id)).reduce((sum,x)=>sum+Number(x.Quantity),0);
    const pending=()=>Boolean(old.value||fresh.value||oldSerial.value.trim()||newSerial.value.trim()||charge.value.trim());
    function total(){
        const sum=items.reduce((n,x)=>n+(fils(x.Charge)??0n),0n)+(pending()&&fils(charge.value)!==null?fils(charge.value):0n);
        by("br-total").textContent=money(sum);
        paymentWrap.hidden=sum===0n;payment.disabled=sum===0n;
        if(sum===0n)payment.value="";
        else if(!payment.value&&payment.options.length>1)payment.selectedIndex=1;
    }
    function addField(index,key,value){
        const field=document.createElement("input");field.type="hidden";field.name="Lines["+index+"]."+key;field.value=value??"";hidden.append(field);
    }
    function render(){
        rows.replaceChildren();hidden.replaceChildren();
        items.forEach((item,index)=>{
            const tr=document.createElement("tr");
            const reasonText=[...reason.options].find(o=>o.value===String(item.Reason))?.textContent||"";
            [item.OldLabel,item.OldSerial,item.NewLabel,item.NewSerial,reasonText,item.Quantity,money(fils(item.Charge)??0n)].forEach(value=>{
                const cell=document.createElement("td");cell.textContent=value||"—";tr.append(cell);
            });
            const action=document.createElement("td"),button=document.createElement("button");
            button.type="button";button.className="button secondary";button.textContent="×";button.setAttribute("aria-label",document.documentElement.dir==="rtl"?"إزالة الصنف":"Remove item");
            button.addEventListener("click",()=>{items.splice(index,1);render();updateAvailable();});
            action.append(button);tr.append(action);rows.append(tr);
            ["OldProductId","NewProductId","OldSerial","NewSerial","Reason","Quantity","Charge"].forEach(key=>addField(index,key,item[key]));
        });
        if(!items.length){
            const tr=document.createElement("tr"),td=document.createElement("td");td.colSpan=8;td.className="br-empty";td.textContent=form.dataset.empty;tr.append(td);rows.append(tr);
        }
        by("br-count").textContent=items.length;total();
    }
    function updateAvailable(){
        by("br-available").textContent=available===null?"—":String(available-usedStock(fresh.value))+" PCS";
    }
    function serialOptions(){
        const line=invoiceData?.lines?.find(x=>String(x.productId)===old.value);
        const options=by("br-serial-options");options.replaceChildren();
        for(const unit of line?.units??[])if(unit.serial){let opt=document.createElement("option");opt.value=unit.serial;options.append(opt);}
        if(line?.units?.length===1&&line.units[0].serial&&!oldSerial.value)oldSerial.value=line.units[0].serial;
        warranty();
    }
    function warranty(){
        const line=invoiceData?.lines?.find(x=>String(x.productId)===old.value);
        const unit=line?.units?.find(x=>x.serial&&x.serial===oldSerial.value.trim())??(line?.units?.length===1?line.units[0]:null);
        by("br-expiry").value=unit?.expiry??"";
        const today=new Date(Date.now()+3*3600000).toISOString().slice(0,10);
        by("br-warranty").textContent=unit?.expiry?(unit.expiry>=today?form.dataset.under:form.dataset.expired):"";
    }
    async function loadInvoice(){
        const version=++invoiceVersion,id=invoice.value;
        invoiceData=null;by("br-purchase-date").value="";by("br-expiry").value="";by("br-warranty").textContent="";
        by("br-customer").readOnly=Boolean(id);by("br-mobile").readOnly=Boolean(id);
        if(!id){loading=false;serialOptions();return;}
        loading=true;
        try{
            const response=await fetch(form.dataset.infoUrl+"?id="+encodeURIComponent(id),{headers:{Accept:"application/json"},cache:"no-store"});
            if(!response.ok)throw Error();
            const data=await response.json();
            if(version!==invoiceVersion)return;
            invoiceData=data;
            by("br-customer").value=data.customerName||"";by("br-mobile").value=data.customerMobile||"";
            by("br-purchase-date").value=data.purchaseDate||"";say("");serialOptions();
        }catch{if(version===invoiceVersion)say(form.dataset.invoiceError);}
        finally{if(version===invoiceVersion)loading=false;}
    }
    $(invoice).on("change",()=>{
        if(invoice.value===priorInvoice)return;
        if(items.length){
            $(invoice).val(priorInvoice).trigger("change.select2");say(form.dataset.sourceError);return;
        }
        priorInvoice=invoice.value;$(old).val("").trigger("change.select2");oldSerial.value="";loadInvoice();
    });
    $(old).on("select2:select select2:clear",()=>{oldSerial.value="";serialOptions();});
    $(fresh).on("select2:select",event=>{available=Number(event.params.data.available);updateAvailable();});
    $(fresh).on("select2:clear",()=>{available=null;updateAvailable();});
    oldSerial.addEventListener("input",warranty);
    [old,fresh,oldSerial,newSerial,qty,charge].forEach(el=>el.addEventListener("input",total));
    function add(){
        const amount=fils(charge.value),quantity=Number(qty.value);
        if(loading||invoice.value&&!invoiceData){say(form.dataset.invoiceError);return false;}
        if(!old.value||!fresh.value||!Number.isInteger(quantity)||quantity<1||quantity>1000||amount===null||
            (quantity!==1&&(oldSerial.value.trim()||newSerial.value.trim()))||items.length>=100){say(form.dataset.error);return false;}
        if(available===null||available-usedStock(fresh.value)<quantity){say(form.dataset.stockError);return false;}
        const original=invoiceData?.lines?.find(x=>String(x.productId)===old.value);
        if(invoice.value&&(!original||Number(original.remaining)-usedOld(old.value)<quantity||
            (original.units?.some(x=>x.serial)&&!original.units.some(x=>x.serial===oldSerial.value.trim())))){say(form.dataset.error);return false;}
        items.push({OldProductId:Number(old.value),NewProductId:Number(fresh.value),OldSerial:oldSerial.value.trim(),NewSerial:newSerial.value.trim(),
            OldLabel:old.selectedOptions[0].text,NewLabel:fresh.selectedOptions[0].text,Reason:Number(reason.value),Quantity:quantity,Charge:money(amount)});
        $(old).val("").trigger("change.select2");$(fresh).val("").trigger("change.select2");
        oldSerial.value="";newSerial.value="";qty.value="1";charge.value="";available=null;
        serialOptions();updateAvailable();say("");render();return true;
    }
    by("br-add").addEventListener("click",add);
    form.addEventListener("submit",event=>{
        // A single completed item can be saved directly; no mandatory Add Item step.
        if(pending()&&!add()||!items.length||loading||invoice.value&&!invoiceData){event.preventDefault();say(error.textContent||form.dataset.error);return;}
        const amount=items.reduce((n,x)=>n+(fils(x.Charge)??0n),0n);
        if(amount>0n&&!payment.value){event.preventDefault();say(form.dataset.paymentError);}
    },true);
    render();if(invoice.value)loadInvoice();
})();
