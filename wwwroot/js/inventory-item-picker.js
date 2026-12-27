// Shared item dialog for all manual inventory forms. The caller supplies row values
// and the existing selection rule; stock posting and barcode lookup stay in each form.
globalThis.createInventoryItemPicker=({url,describe,choose,onClose})=>{
    const dialog=document.getElementById("transaction-product-dialog");
    const query=dialog.querySelector("[data-picker-query]"),brand=dialog.querySelector("[data-picker-brand-filter]");
    const results=dialog.querySelector("[data-picker-results]"),status=dialog.querySelector("[data-picker-status]");
    const prev=dialog.querySelector("[data-picker-prev]"),next=dialog.querySelector("[data-picker-next]"),pageLabel=dialog.querySelector("[data-picker-page]");
    const showCost=dialog.dataset.pickerCost==="true";
    let page=1,more=false,timer,request,version=0;
    function message(value=""){status.textContent=value;status.hidden=!value;}
    const close=()=>dialog.close();
    function stop(){clearTimeout(timer);request?.abort();++version;}
    function clear(){results.replaceChildren();prev.disabled=next.disabled=true;}
    async function load(p){
        stop();const ctrl=new AbortController();request=ctrl;const seq=version;
        clear();message(dialog.dataset.loading);
        try{
            const endpoint=new URL(typeof url==="function"?url():url,location.origin);
            endpoint.searchParams.set("q",query.value.trim());endpoint.searchParams.set("page",String(p));
            if(brand?.value)endpoint.searchParams.set("brandId",brand.value);
            const response=await fetch(endpoint,{signal:ctrl.signal,headers:{Accept:"application/json"},cache:"no-store"});
            if(!response.ok||response.redirected)throw Error("lookup");
            const data=await response.json();
            if(seq!==version||!dialog.open)return;
            page=p;more=data.hasMore===true;pageLabel.textContent=String(page);
            for(const [i,item] of data.items.entries()){
                const d=describe(item),tr=document.createElement("tr");
                const values=[(p-1)*40+i+1,d.barcode,d.brand,d.name,d.unit];
                if(showCost)values.push(d.cost);
                values.push(d.stock,d.sale);
                if(d.blocked){tr.dataset.stockBlocked="true";tr.setAttribute("aria-disabled","true");if(d.blockedMessage)tr.title=d.blockedMessage;}
                for(const [j,value] of values.entries()){
                    const td=document.createElement("td");
                    if(j===3){
                        const button=document.createElement("button");button.type="button";button.className="stock-result-select";
                        button.textContent=value||"—";button.disabled=!!d.blocked;td.append(button);
                    }else td.textContent=value??"—";
                    if(j===(showCost?6:5)&&d.out){
                        td.className="purchase-out-of-stock";td.textContent=String(value??"—")+" · "+dialog.dataset.outOfStock;
                    }
                    tr.append(td);
                }
                tr.addEventListener("click",()=>{
                    if(!dialog.open||seq!==version)return;
                    if(d.blocked){message(d.blockedMessage||dialog.dataset.outOfStock);return;}
                    const error=choose(item,close);if(error)message(error);
                });
                results.append(tr);
            }
            message(data.items.length?"":(typeof data.emptyMessage==="string"?data.emptyMessage:dialog.dataset.empty));
        }catch(e){if(seq===version&&e.name!=="AbortError"){more=false;message(dialog.dataset.error);}}
        finally{if(seq===version&&dialog.open){prev.disabled=page<=1;next.disabled=!more;}}
    }
    function open(term=""){
        if(dialog.open)return;
        query.value=term;page=1;more=false;pageLabel.textContent="1";
        dialog.showModal();query.focus();query.select();load(1);
    }
    dialog.querySelector("[data-picker-close]").addEventListener("click",close);
    dialog.querySelector("[data-picker-go]").addEventListener("click",()=>load(1));
    query.addEventListener("input",()=>{stop();clear();timer=setTimeout(()=>load(1),200);});
    query.addEventListener("keydown",e=>{if(e.key==="Enter"&&!e.isComposing){e.preventDefault();load(1);}});
    brand?.addEventListener("change",()=>load(1));
    prev.addEventListener("click",()=>{if(page>1)load(page-1);});
    next.addEventListener("click",()=>{if(more)load(page+1);});
    dialog.addEventListener("close",()=>{if(!dialog.open){stop();onClose?.();}});
    return {open};
};
