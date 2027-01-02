globalThis.ErpFils=require("../wwwroot/js/fils.js");
// Asynchronous barcode lookup regression against production sales.js. No database.
async function run(source) {
    function setup(stockCheck=false,cashTracking=false,mode="",accountTracking=false,batteryTracking=false,counterSetup=false,inline=false,draftSize=0,defaultCash=false,otherPayment=false,canDiscount=true,stockTracked=stockCheck) {
        const scan={value:"",focus(){},addEventListener(n,fn){this[n]=fn;}};
        const button={disabled:false,addEventListener(n,fn){this[n]=fn;}}; // Catalogue retry, not barcode submit.
        const error={hidden:true};
        const select={value:"",append(option){this.value=String(option.value);}};
        const label={textContent:"",title:""};
        const masterRate={value:""}; const qty={value:"1"},rate={value:"0.000"},lineTotal={},discount={value:"0"},tax={selectedOptions:[{dataset:{rate:"0"}}]};
        const batteryInput={},expiry={},warrantyMonths={value:"",valueAsNumber:NaN,dataset:{}},installationDate={value:"",valueAsDate:null},warrantyLabel={hidden:true,querySelector:()=>({})};
        const expiryField=key=>({"[data-expiry]":expiry,'input[type="date"]':installationDate,
            'input[type="number"]':warrantyMonths})[key];
        const makeBatteryUnit=()=>({querySelector:expiryField,querySelectorAll:key=>key==="input"?[batteryInput]:[],cloneNode:makeBatteryUnit,remove(){}});
        const batteryUnit=makeBatteryUnit(),batteryUnits=[batteryUnit];
        const battery=counterSetup?{hidden:true,dataset:{},append(unit){batteryUnits.push(unit);},
            querySelectorAll:key=>key==="[data-unit]"?batteryUnits:[batteryInput],
            querySelector:key=>key==="[data-unit]"?batteryUnit:key==="[data-master-warranty]"?warrantyLabel:expiryField(key)}:null;
        const row={dataset:{},querySelector:key=>({"[data-product-name]":label,"[data-battery-line]":battery,'[name$=".ProductId"]':select,"[data-qty]":qty,"[data-rate]":rate,"[data-master-rate]":counterSetup?masterRate:null,"[data-line-total]":lineTotal,"[data-discount]":canDiscount?discount:null,"[data-tax]":tax})[key]};
        const lineHandlers={};const lines={children:[row],querySelectorAll:()=>[],addEventListener(k,fn){lineHandlers[k]=fn;}};
        const focus=[],moves=[],submit={focus(){focus.push("save")},dataset:{purchaseLabel:"Save receipt"},textContent:"Save invoice"},printSubmit={name:"print",value:"true",dataset:{purchaseLabel:"Save & print"},textContent:"Save & print A4",focus(){focus.push("print")}},tender={value:"0",focus(){focus.push("payment")}},handlers={};
        const customer={value:"1"};
        const otherTender={value:"0"},tenders=otherPayment?[tender,otherTender]:[tender];
        const methods=tenders.map((_,i)=>({dataset:{payMethod:String(i),cashMethod:String(i===0)},pressed:false,setAttribute(k,v){if(k==="aria-pressed")this.pressed=v==="true";}}));
        const form={dataset:{defaultCash:String(defaultCash),posMode:mode,barcodeNotFound:"Barcode not found.",priceError:"Selling price is not configured.",barcodeEnabled:"true",stockCheck:String(stockCheck),stockTracked:String(stockTracked),itemUrl:"/Sales/Item",error:"Invalid",scanBusy:"Wait for the current barcode lookup, then try again.",stockError:"Insufficient stock balance.",credit:"true",split:"true",invalid:"Invalid"},
            querySelectorAll:key=>key==="[data-tender]"?tenders:key==="[data-sale-submit]"?[submit,printSubmit]:[submit],querySelector:()=>customer,dispatchEvent(e){return handlers[e.type]?.({target:this});},addEventListener(n,fn){const previous=handlers[n];handlers[n]=n==="submit"&&previous?(event)=>{previous(event);return fn(event);}:fn;}};
        const els={"sales-form":form,"sale-lines":lines,"sale-template":{},"sale-add":{addEventListener(){},click(){focus.push("add")}},"sale-error":error,
            "sale-total":{},"sale-paid":{},"sale-due":{},"sale-status":{},"sale-catalog-search":scan,"sale-catalog-retry":button,"sale-subtotal":{},"sale-discount-total":{},"sale-taxable":{},"sale-vat":{},"sale-save":submit,"sale-save-print":printSubmit};
        // Actual POS now scans on catalogue search Enter. Mock catalogue requests separately.
        const catalog={dataset:{url:"/Sales/Catalog",loading:"Loading",empty:"Empty",error:"Catalogue error"},querySelectorAll:()=>[]};
        const grid={classList:{toggle(){}},replaceChildren(){},addEventListener(){}};
        const pageButton=()=>({disabled:false,addEventListener(){}});
        Object.assign(els,{"sale-catalog":catalog,"sale-catalog-grid":grid,"sale-catalog-status":{},
            "sale-catalog-prev":pageButton(),"sale-catalog-next":pageButton(),"sale-catalog-page":{}});
        if(counterSetup){
            const input={value:"",focus(){focus.push("product-search");},select(){},addEventListener(n,fn){this[n]=fn;}};
            const dialogBrand={value:"",dataset:{dialogFilter:"brandId"}},dialogCategory={value:"",dataset:{dialogFilter:"categoryId"}};
            const dialog={open:false,querySelectorAll:key=>key==="[data-dialog-filter]"?[dialogBrand,dialogCategory]:[],showModal(){this.open=true;},close(){this.open=false;this.onclose?.();},
                addEventListener(n,fn){this["on"+n]=fn;}};
            const trigger={click(){this.handler?.();},addEventListener(n,fn){this.handler=fn;}};
            const exchangeProduct={value:""};
            Object.assign(els,{"pos-product-search-dialog":dialog,"pos-dialog-brand":dialogBrand,"pos-dialog-category":dialogCategory,"pos-product-query":input,"pos-open-product-search":trigger,
                "pos-exchange-panel":{dataset:{url:"/Sales/BuyOldBattery",branch:"2",accounting:"true",print:"true",saved:"Saved",error:"Check history"}},"pos-exchange-enabled":{checked:false},"pos-exchange-fields":{},"pos-exchange-product":exchangeProduct,
                "pos-filter-brand":{value:"",dataset:{filter:"brandId"}},"pos-filter-category":{value:"",dataset:{filter:"categoryId"}},"pos-exchange-rate":{value:"0"},"pos-exchange-quantity":{value:"1"},"pos-exchange-brand":{value:"Brand not in Product Master"},"sale-exchange-total":{},"pos-exchange-summary":{},
                "pos-checkout-title":{textContent:"Invoice Summary",dataset:{purchaseLabel:"Old Battery Purchase"}},
                "sale-total-label":{textContent:"Net Payable (KD)",dataset:{purchaseLabel:"Cash Payout (KD)"}},"pos-old-battery-token":{value:"same-token"},"pos-old-battery-message":{},
                "pos-old-battery-receipt":{hidden:true},"pos-exchange-model":{value:""},
                "terminal":{value:"2"}});
        }
        if(cashTracking)Object.assign(els,{"cash-received-0":{value:""},"sale-received-summary":{},"sale-change-summary":{},"sale-received-value":{},"sale-change-value":{}});
        const requests=[],accountRequests=[],catalogQueries=[];let catalogRequests=0;
        const accountLink={dataset:{customerAccountLink:"ledger"},removeAttribute(){delete this.href;}};
        if(accountTracking)Object.assign(els,{"CustomerId":customer,"pos-customer-account":{dataset:{url:"/Sales/PosCustomerAccount",ledger:"/Sales/Ledger",loading:"Loading",error:"Account error"},querySelectorAll:()=>[accountLink]},"pos-customer-outstanding":{},"pos-customer-account-retry":{addEventListener(n,fn){this[n]=fn;}}});
        const input=()=>({value:"",dataset:{},setAttribute(k,v){this[k]=v;},removeAttribute(k){delete this[k];},scrollIntoView(){},focus(){},select(){},addEventListener(k,fn){this[k]=fn;}});
        if(inline){
            customer.value="";
            Object.assign(els,{"CustomerId":customer,"counter-contact":{dataset:{url:"/References/Search",add:"true",mobile:"true"}},
                "pos-customer-mobile":input(),"pos-customer-name":input(),"counter-contact-status":{},"counter-customer-clear":input(),"counter-matches":{items:[],append(b){this.items.push(b);},replaceChildren(){this.items=[];}},
                "counter-credit-choice":input(),"counter-received":input(),"counter-cash-field":{},
                "sale-payment-options":{querySelectorAll:()=>methods}});
        }
        const payoutRequests=[];
        const fetch=(url,options)=>url==="/Sales/BuyOldBattery"?new Promise(resolve=>payoutRequests.push({data:options.body,resolve})):url.path==="/Sales/Catalog"
            ?(catalogRequests++,catalogQueries.push(new Map(url.searchParams)),Promise.resolve({ok:true,json:async()=>({items:[],hasMore:false})}))
            :url.path==="/Sales/PosCustomerAccount"?new Promise(resolve=>accountRequests.push({id:url.searchParams.get("customerId"),resolve})):new Promise(resolve=>requests.push({q:url.searchParams.get("q"),field:url.searchParams.get("counterField"),ids:url.searchParams.get("ids"),barcode:url.searchParams.get("barcode"),resolve}));
        if(draftSize){
            lines.children=Array.from({length:draftSize},(_,i)=>{
                const id={value:String(i+1)};
                return {dataset:{},isConnected:true,querySelector:key=>key==='[name$=".ProductId"]'?id:row.querySelector(key)};
            });
            els["pos-exchange-enabled"].checked=true;
            els["pos-exchange-product"].value="2";
            els["pos-exchange-rate"].value="5";
        }
        const doc={getElementById:id=>els[id]??null,activeElement:scan,createElement:tag=>tag==="button"?input():{}};
        scan.focus=()=>focus.push("barcode");
        const printTabs=[]; const window={fetch,FormData,open(){const tab={closed:false,location:{replace(url){tab.url=url;}},close(){this.closed=true;}};printTabs.push(tab);return tab;},jQuery:node=>({on(name,...args){if(node===customer)customer[name]=args.at(-1);else if(node.dataset?.filter||node.dataset?.dialogFilter)node[name]=args.at(-1);},trigger(name){if(node===customer)customer[name]?.();}}),focusNext:(field,open,direction)=>moves.push(direction)};
        const Option=function(text,value){this.value=value;};
        const RequestUrl=function(path){this.path=path;this.origin="http://localhost";this.searchParams=new Map();Object.defineProperty(this,"href",{get:()=>path+"?"+[...this.searchParams].map(([k,v])=>k+"="+v).join("&")});};
        new Function("document","window","fetch","location","URL","Option","AbortController","clearTimeout","setTimeout",source)(doc,window,fetch,{origin:"http://localhost",href:"http://localhost/Sales/Create"},RequestUrl,Option,class{constructor(){this.signal={}}abort(){}},()=>{},inline?fn=>fn():()=>{});
        new Function("document","window","fetch","location","URL","FormData",posSaveSource)(doc,window,fetch,{origin:"http://localhost",href:"http://localhost/Sales/Create"},RequestUrl,FormData);
        const flush=async()=>{for(let i=0;i<12;i++)await Promise.resolve();};
        return {post:(print)=>{const e={submitter:print?printSubmit:submit,defaultPrevented:false,preventDefault(){this.defaultPrevented=true;}};return {event:e,posting:handlers.submit(e)};},payoutRequests,printTabs,label,methods,otherTender,warrantyMonths,installationDate,expiry,expiryInput:(date,months)=>{
            installationDate.valueAsDate=date?new Date(date+"T00:00:00Z"):null;warrantyMonths.valueAsNumber=months;
            handlers.input({target:{closest:key=>key==="[data-unit]"?batteryUnit:null,matches:()=>false}});
        },method:i=>handlers.click({target:{closest:k=>k==="[data-pay-method]"?methods[i]:null}}),cash:()=>handlers.click({target:{closest:k=>k==="[data-pay-method]"?methods[0]:null}}),scan,button,error,select,qty,battery,rate,discount,tax,els,focus,moves,form,customer,tender,requests,submit,flush,get catalogRequests(){return catalogRequests;},accountRequests,catalogQueries,accountLink, adjust:n=>lineHandlers.click({target:{closest:k=>k==="[data-qty-change]"?{dataset:{qtyChange:String(n)},closest:()=>row}:null}}), sync:()=>handlers.input(),rateInput:()=>handlers.input({target:{matches:k=>k==="[data-rate]",closest:k=>k==="[data-sale-line]"?row:null}}),rateCommit:()=>handlers.change({target:{matches:k=>k==="[data-rate]",closest:k=>k==="[data-sale-line]"?row:null}}),discountInput:()=>handlers.input({target:{matches:k=>k==="[data-discount]",closest:k=>k==="[data-sale-line]"?row:null}}),credit:()=>handlers.click({target:{closest:key=>key==="[data-credit-choice]"?{}:null}}),
            key:(key,props={})=>{const e={key,prevented:false,preventDefault(){this.prevented=true;},stopPropagation(){},...props};handlers.keydown(e);return e.prevented;},
            enter:()=>scan.keydown({key:"Enter",preventDefault(){},repeat:false}),
            complete:(i,ok=true,available="99.000",rate="5.000",unit="PCS",wholePiece=false,brand)=>requests[i].resolve({ok,status:ok?200:mode==="barcode"?404:500,json:async()=>({id:1,text:"Part",brand,unit,wholePiece,rate,available})})};
    }
    const eq=(actual,expected)=>{if(actual!==expected)throw Error("Expected "+expected+"; got "+actual);};
    const cases={
        "Warranty expiry clamps months and leap years":async()=>{
            const s=setup(false,false,"",false,true);
            s.scan.value="111";s.enter();s.complete(0);await s.flush();
            for(const [date,months,expected] of [["2027-01-31",1,"28-02-2027"],["2028-01-31",1,"29-02-2028"],["2028-02-29",12,"28-02-2029"],["2027-01-02",12,"02-01-2028"],["2027-12-31",2,"29-02-2028"],["9999-12-31",1,"—"],["1899-12-31",12,"—"],[null,12,"—"],["2027-01-02",NaN,"—"]]){
                s.expiryInput(date,months);eq(s.expiry.textContent,expected);
            }
        },
        "Barcode cart label distinguishes brand and preserves unbranded items":async()=>{
            const branded=setup(false);branded.scan.value="111";branded.enter();branded.complete(0,true,"9.000","5.000","PCS",true,"AMARON");await branded.flush();
            eq(branded.label.textContent,"AMARON — Part");eq(branded.label.title,"AMARON — Part");
            const bare=setup(false);bare.scan.value="111";bare.enter();bare.complete(0);await bare.flush();eq(bare.label.textContent,"Part");
        },
        "Old brand typed freely without master lookup reduces VARTA 33 to 28 KD":async()=>{
            const s=setup(false,true,"",false,false,true,true);
            s.scan.value="VARTA";s.enter();s.complete(0,true,"5.000","33.000");await s.flush();
            s.els["pos-exchange-enabled"].checked=true;
            s.els["pos-exchange-brand"].value="Brand outside catalogue";
            s.els["pos-exchange-rate"].value="5.000";s.sync();s.cash();
            eq(s.requests.length,1);eq(s.els["sale-total"].value,"28.000");
            eq(s.els["counter-received"].value,"28.000");eq(s.submit.disabled,false);
        },
        "Old battery exchange accepts blank brand and new battery defaults to editable 12 months":async()=>{
            const s=setup(false,true,"",false,false,true,true);
            s.scan.value="VARTA";s.enter();s.complete(0,true,"5.000","33.000");await s.flush();
            eq(s.warrantyMonths.value,"12");
            s.warrantyMonths.value="18";s.sync();eq(s.warrantyMonths.value,"18");
            s.els["pos-exchange-enabled"].checked=true;
            s.els["pos-exchange-brand"].value="";
            s.els["pos-exchange-rate"].value="5.000";s.sync();s.cash();
            eq(s.els["sale-total"].value,"28.000");eq(s.submit.disabled,false);
        },
        "A second identical queued scan cannot hide the first failure":async()=>{
            const s=setup();s.scan.value="A";s.enter();s.scan.value="A";s.enter();
            s.complete(0,false);await s.flush();s.complete(1);await s.flush();
            eq(s.qty.value,"1");eq(s.submit.disabled,true);
        },
        "Fresh counter defaults to cash without posting an empty cart":async()=>{
            const s=setup(false,true,"",false,false,true,true,0,true);
            eq(s.methods[0].pressed,true);eq(Number(s.tender.value),0);eq(s.submit.disabled,true);
            s.customer.value="";s.scan.value="111";s.enter();s.complete(0);await s.flush();
            eq(s.tender.value,"5.000");eq(s.els["counter-received"].value,"5.000");
            eq(s.methods[0].pressed,true);eq(s.submit.disabled,false);
            eq(s.els["counter-credit-choice"].value,"");
        },
        "Blank exchange price keeps cash selected and full sale price":async()=>{
            const s=setup(false,true,"",false,false,true,true,0,true);
            s.scan.value="111";s.enter();s.complete(0);await s.flush();
            s.els["pos-exchange-enabled"].checked=true;s.els["pos-exchange-rate"].value="";s.sync();
            eq(s.methods[0].pressed,true);eq(s.submit.disabled,false);eq(s.tender.value,"5.000");
            s.els["pos-exchange-rate"].value="1.000";s.sync();
            eq(s.tender.value,"4.000");eq(s.submit.disabled,false);
        },
        "Cashier edits new battery price and ticks old battery without exchange amount":async()=>{
            const s=setup(false,true,"",false,false,true,true,0,true);
            s.scan.value="111";s.enter();s.complete(0,true,"9.000","35.000","PCS",true,"Battery");await s.flush();
            s.rate.value="32.000";s.rateInput();s.rateCommit();
            s.els["pos-exchange-enabled"].checked=true;s.els["pos-exchange-rate"].value="";s.sync();
            eq(s.els["sale-total"].value,"32.000");eq(s.tender.value,"32.000");eq(s.submit.disabled,false);
            eq(s.els["sale-exchange-total"].textContent,"0.000");eq(s.form.dataset.oldBatteryBuying,"false");
            s.rate.value="37.000";s.rateInput();s.rateCommit();s.sync();
            eq(s.els["sale-total"].value,"37.000");eq(s.submit.disabled,false);
        },
        "Empty cart old battery uses ordinary POS footer Save & Print and posts once":async()=>{
            const s=setup(false,true,"",false,false,true,true,0,true);
            const e=s.els,button=e["sale-save-print"];
            eq(e["pos-exchange-panel"].hidden,false);
            e["pos-exchange-enabled"].checked=true;e["pos-exchange-rate"].value="";s.sync();
            eq(s.form.dataset.oldBatteryBuying,"true");eq(button.disabled,true);eq(s.submit.disabled,true);
            eq(e["sale-total-label"].textContent,"Cash Payout (KD)");eq(e["pos-checkout-title"].textContent,"Old Battery Purchase");
            e["pos-exchange-rate"].value="3.000";s.sync();
            eq(e["sale-total"].value,"3.000");eq(button.disabled,false);eq(s.submit.disabled,false);
            const first=s.post(true);s.post(true);eq(first.event.defaultPrevented,true);eq(s.payoutRequests.length,1);
            eq(s.payoutRequests[0].data.get("Token"),"same-token");eq(s.payoutRequests[0].data.get("Quantity"),"1");eq(s.payoutRequests[0].data.get("Confirmed"),null);
            eq(s.payoutRequests[0].data.get("UnitPrice"),"3.000");eq(s.submit.disabled,true);
            s.payoutRequests[0].resolve({ok:true,redirected:false,headers:{get:()=>"application/json"},json:async()=>({id:1,number:"OB-2-000001",nextToken:"next-token",receiptUrl:"/Sales/OldBatteryPurchaseReceipt/1"})});
            await first.posting;
            eq(e["pos-old-battery-token"].value,"next-token");eq(e["pos-old-battery-receipt"].hidden,false);
            eq(s.printTabs.length,1);eq(s.printTabs[0].url,"/Sales/OldBatteryPurchaseReceipt/1?");
            eq(e["pos-exchange-enabled"].checked,false);eq(s.submit.disabled,true);eq(s.select.value,"");
            eq(e["sale-total-label"].textContent,"Net Payable (KD)");eq(s.submit.textContent,"Save invoice");
        },
        "Three old batteries at 5 KD pay 15 KD once and send separate unit price":async()=>{
            const s=setup(false,true,"",false,false,true,true,0,true),e=s.els;
            e["pos-exchange-enabled"].checked=true;e["pos-exchange-rate"].value="5.000";
            for(const quantity of ["","0","1.5","101"]){
                e["pos-exchange-quantity"].value=quantity;s.sync();eq(s.submit.disabled,true);
            }
            e["pos-exchange-quantity"].value="3";s.sync();
            eq(e["sale-total"].value,"15.000");eq(s.submit.disabled,false);
            const first=s.post(false);eq(s.payoutRequests.length,1);
            eq(s.payoutRequests[0].data.get("Quantity"),"3");
            eq(s.payoutRequests[0].data.get("UnitPrice"),"5.000");
            s.payoutRequests[0].resolve({ok:true,redirected:false,headers:{get:()=>"application/json"},json:async()=>({id:4,number:"OB-2-000004",nextToken:"next-token"})});
            await first.posting;eq(e["pos-exchange-quantity"].value,"1");
        },
        "Empty cart footer Save records cash receipt without opening print":async()=>{
            const s=setup(false,true,"",false,false,true,true,0,true);
            const e=s.els;e["pos-exchange-enabled"].checked=true;e["pos-exchange-rate"].value="3";s.sync();
            const first=s.post(false);eq(first.event.defaultPrevented,true);eq(s.payoutRequests.length,1);
            s.payoutRequests[0].resolve({ok:true,redirected:false,headers:{get:()=>"application/json"},json:async()=>({id:2,number:"OB-2-000002",nextToken:"next-token",receiptUrl:"/Sales/OldBatteryPurchaseReceipt/2"})});
            await first.posting;
            eq(s.printTabs.length,0);eq(e["pos-old-battery-receipt"].hidden,false);
        },
        "Cash purchase rejected response retains token and input for retry":async()=>{
            const s=setup(false,true,"",false,false,true,true,0,true);
            const e=s.els;e["pos-exchange-enabled"].checked=true;e["pos-exchange-rate"].value="3";s.sync();
            const first=s.post(true);eq(s.payoutRequests.length,1);
            s.payoutRequests[0].resolve({ok:false,redirected:false,headers:{get:()=>"application/json"},json:async()=>({message:"Check receipt history"})});
            await first.posting;
            eq(s.form.inert,false);eq(s.error.textContent,"Check receipt history");
            eq(e["pos-old-battery-token"].value,"same-token");eq(e["pos-exchange-rate"].value,"3");
            eq(s.printTabs[0].closed,true);
            const retry=s.post(false);eq(s.payoutRequests[1].data.get("Token"),"same-token");
            s.payoutRequests[1].resolve({ok:true,redirected:false,headers:{get:()=>"application/json"},json:async()=>({id:3,number:"OB-2-000003",nextToken:"next-token"})});
            await retry.posting;eq(e["pos-exchange-enabled"].checked,false);
        },
        "Legacy category Bosch Piece product auto-links without a second product selector":async()=>{
            const s=setup(false,true,"",false,false,true,true,0,true);
            s.scan.value="111";s.enter();s.complete(0,true,"9.000","48.000","1",true,"Bosch");await s.flush();
            eq(s.submit.disabled,false);s.els["pos-exchange-enabled"].checked=true;s.els["pos-exchange-rate"].value="";s.sync();
            eq(s.els["pos-exchange-product"].value,"1");eq(s.els["sale-total"].value,"48.000");
            eq(s.submit.disabled,false);eq(s.form.dataset.oldBatteryBuying,"false");
        },
        "Tick before selecting product stays ticked without reusing a cash-purchase price":async()=>{
            const s=setup(false,true,"",false,false,true,true,0,true);
            s.els["pos-exchange-enabled"].checked=true;s.els["pos-exchange-rate"].value="3.000";s.sync();
            eq(s.form.dataset.oldBatteryBuying,"true");
            s.scan.value="111";s.enter();s.complete(0,true,"9.000","48.000","1",true,"Bosch");await s.flush();
            eq(s.els["pos-exchange-enabled"].checked,true);eq(s.els["pos-exchange-rate"].value,"");
            eq(s.els["sale-total"].value,"48.000");eq(s.els["pos-exchange-product"].value,"1");eq(s.submit.disabled,false);
        },
        "Cash default can be replaced by another enabled tender":async()=>{
            const s=setup(false,true,"",false,false,true,true,0,true,true);
            s.scan.value="111";s.enter();s.complete(0);await s.flush();
            s.method(1);eq(s.methods[0].pressed,false);eq(s.methods[1].pressed,true);
            eq(s.tender.value,"0.000");eq(s.otherTender.value,"5.000");eq(s.submit.disabled,false);
            s.qty.value="2";s.sync();
            eq(s.otherTender.value,"10.000");eq(s.tender.value,"0.000");
            s.cash();eq(s.methods[0].pressed,true);eq(s.methods[1].pressed,false);
            eq(s.tender.value,"10.000");eq(s.otherTender.value,"0.000");
        },
        "No default cash when cash is unavailable or form is not fresh":async()=>{
            const unavailable=setup(false,false,"",false,false,true,true,0,true);
            eq(unavailable.methods[0].pressed,false);
            const draft=setup(false,true,"",false,false,true,true,0,false);
            eq(draft.methods[0].pressed,false);
            draft.scan.value="111";draft.enter();draft.complete(0);await draft.flush();
            eq(draft.submit.disabled,true);eq(Number(draft.tender.value),0);
        },
        "Customer selection cannot silently create credit and a changed total cancels credit approval":async()=>{
            const s=setup(false,true,"",false,false,true,true);
            s.customer.value="7";s.scan.value="111";s.enter();s.complete(0);await s.flush();
            eq(s.submit.disabled,true);
            s.credit();eq(s.els["counter-credit-choice"].value,"credit");eq(s.submit.disabled,false);
            s.qty.value="2";s.sync();eq(s.submit.disabled,true);eq(s.els["counter-credit-choice"].value,"");
        },
        "Short cash after adding an item cannot silently become partial credit":async()=>{
            const s=setup(false,true,"",false,false,true,true);
            s.customer.value="7";
            s.scan.value="111";s.enter();s.complete(0);await s.flush();s.cash();
            const received=s.els["counter-received"];received.value="6";received.input();s.sync();
            eq(s.submit.disabled,false);eq(s.els["sale-change-value"].textContent,"1.000");
            s.qty.value="2";s.sync();eq(s.submit.disabled,true);eq(s.els["sale-due"].textContent,"4.000");
            received.value="10";received.input();s.sync();eq(s.submit.disabled,false);
        },
        "Counter exact mobile resolves the existing customer, stale lookup cannot replace it":async()=>{
            const s=setup(false,true,"",false,false,true,true),phone=s.els["pos-customer-mobile"];
            phone.value="12345678";phone.input();
            phone.value="87654321";phone.input();
            s.requests[1].resolve({ok:true,json:async()=>[{id:7,customerName:"Ahmed",customerMobile:"87654321"}]});await s.flush();
            s.requests[0].resolve({ok:true,json:async()=>[]});await s.flush();
            eq(s.customer.value,"7");eq(s.els["pos-customer-name"].value,"Ahmed");
            phone.value="";phone.input();eq(s.customer.value,"");eq(s.els["pos-customer-name"].value,"Ahmed");
            eq(s.els["counter-contact"].dataset.blocked,"true");
            s.els["counter-customer-clear"].click();eq(s.els["pos-customer-name"].value,"");
        },
        "Partial mobile and keyboard selection load outstanding and clear it on edit":async()=>{
            const s=setup(false,true,"",true,false,true,true);
            const phone=s.els["pos-customer-mobile"],name=s.els["pos-customer-name"];
            phone.value="876";phone.input();
            eq(s.requests[0].q,"876");eq(s.requests[0].field,"mobile");
            s.requests[0].resolve({ok:true,json:async()=>[
                {id:3,customerName:"Ali",customerMobile:"87650000",text:"Ali"},
                {id:7,customerName:"Ahmed",customerMobile:"87654321",text:"Ahmed"}
            ]});await s.flush();
            eq(s.els["counter-contact"].dataset.blocked,"true");
            for(const key of ["ArrowDown","ArrowUp","Enter"])phone.keydown({key,preventDefault(){},stopPropagation(){}});
            eq(s.customer.value,"7");eq(name.value,"Ahmed");eq(phone.value,"87654321");
            eq(s.accountRequests[0].id,"7");
            s.accountRequests[0].resolve({ok:true,json:async()=>({customerId:7,outstanding:"14.000"})});await s.flush();
            eq(s.els["pos-customer-outstanding"].textContent,"14.000");
            name.value="Moh";name.input();
            eq(s.customer.value,"");eq(phone.value,"87654321");eq(s.requests[1].field,"name");
            eq(s.els["pos-customer-account"].hidden,true);
            s.els["counter-customer-clear"].click();
            s.requests[1].resolve({ok:true,json:async()=>[{id:8,customerName:"Moh"}]});await s.flush();
            eq(name.value,"");eq(phone.value,"");eq(s.els["counter-matches"].items.length,0);
        },
        "Counter name search lists more than six customers and supports click":async()=>{
            const s=setup(false,true,"",false,false,true,true);
            const name=s.els["pos-customer-name"];
            name.value="Ali";name.input();eq(s.requests[0].field,"name");
            s.requests[0].resolve({ok:true,json:async()=>Array.from({length:8},(_,i)=>({id:i+1,customerName:"Ali "+i,text:"Ali "+i}))});await s.flush();
            const list=s.els["counter-matches"].items;
            eq(list.length,8);list[7].click();eq(s.customer.value,"8");eq(name.value,"Ali 7");
        },
        "Duplicate mobile and conflicting name never silently select a customer":async()=>{
            const s=setup(false,true,"",false,false,true,true);
            const phone=s.els["pos-customer-mobile"],name=s.els["pos-customer-name"];
            const record={id:5,customerMobile:"98765432",customerName:"Ahmed",text:"Ahmed"};
            phone.value=record.customerMobile;phone.input();
            s.requests[0].resolve({ok:true,json:async()=>[record,{...record,id:6}]});await s.flush();
            eq(s.customer.value,"");eq(s.els["counter-contact"].dataset.blocked,"true");
            eq(s.els["counter-matches"].items.length,2);
            name.value="Ali";name.input();
            s.requests[1].resolve({ok:true,json:async()=>[record]});await s.flush();
            eq(s.customer.value,"");eq(name.value,"Ali");eq(s.els["counter-contact"].dataset.blocked,"true");
            name.keydown({key:"Escape",preventDefault(){},stopPropagation(){}});
            eq(s.els["counter-matches"].items.length,0);
        },
        "Counter new mobile and name are ready for invoice without creating an ID":async()=>{
            const s=setup(false,true,"",false,false,true,true);
            const phone=s.els["pos-customer-mobile"],name=s.els["pos-customer-name"];
            phone.value="12345678";phone.input();s.requests[0].resolve({ok:true,json:async()=>[]});await s.flush();
            eq(s.els["counter-contact"].dataset.blocked,"true");
            name.value="Ahmed";name.input();s.requests[1].resolve({ok:true,json:async()=>[]});await s.flush();
            eq(s.els["counter-contact"].dataset.ready,"true");eq(s.customer.value,"");
        },
        "Explicit cash fills total and calculates change without anonymous credit":async()=>{
            const s=setup(false,true,"",false,false,true,true);
            s.scan.value="111";s.enter();s.complete(0);await s.flush();s.cash();
            const received=s.els["counter-received"];
            eq(received.value,s.els["sale-total"].value);eq(s.submit.disabled,false);
            received.value="10";received.input();s.sync();eq(s.els["cash-received-0"].value,"10.000");
            received.value="1";s.sync();eq(s.submit.disabled,true);
        },
        "Counter F2 opens product search on demand without touching the cart":async()=>{
            const s=setup(false,false,"",false,false,true);
            eq(s.catalogRequests,0);eq(s.key("F2"),true);
            eq(s.els["pos-product-search-dialog"].open,true);eq(s.catalogRequests,1);
            eq(s.select.value,"");eq(s.focus.at(-1),"product-search");
        },
        "Counter without setup cannot post, while an assigned counter can":async()=>{
            const s=setup(false,false,"",false,false,true);
            s.form.dataset.counterReady="false";s.scan.value="111";s.enter();
            s.complete(0,true,"8.000","5.000");await s.flush();
            s.tender.value="5.000";s.sync();eq(s.submit.disabled,true);
            s.form.dataset.counterReady="true";s.sync();eq(s.submit.disabled,false);
        },
        "Counter passes both item filters to the catalogue without changing barcode scanning":async()=>{
            const s=setup(false,false,"",false,false,true);
            s.els["pos-filter-brand"].value="5";s.els["pos-filter-category"].value="14";
            s.scan.value="N-150H";s.els["pos-open-product-search"].click();await s.flush();
            eq(s.catalogQueries[0].get("q"),"N-150H");
            eq(s.catalogQueries[0].get("brandId"),"5");eq(s.catalogQueries[0].get("categoryId"),"14");
            eq(s.catalogQueries[0].get("page"),"1");
            eq(s.els["pos-dialog-brand"].value,"5");eq(s.els["pos-dialog-category"].value,"14");
            s.els["pos-dialog-brand"].value="7";s.els["pos-dialog-brand"].change();await s.flush();
            eq(s.els["pos-filter-brand"].value,"7");eq(s.catalogQueries.at(-1).get("brandId"),"7");eq(s.catalogQueries.at(-1).get("categoryId"),"14");eq(s.catalogQueries.at(-1).get("page"),"1");
            s.els["pos-product-search-dialog"].close();s.scan.value="123";s.enter();
            eq(s.requests[0].barcode,"123");s.complete(0);await s.flush();eq(s.select.value,"1");
        },
        "Counter PCS shows serial and warranty without a master flag or exchange":async()=>{
            const s=setup(false,false,"",false,false,true);
            s.sync();eq(s.els["pos-exchange-panel"].hidden,false);
            s.scan.value="111";s.enter();s.complete(0);await s.flush();
            eq(s.els["pos-exchange-panel"].hidden,false);
            eq(s.battery.hidden,false);
            eq(s.els["pos-exchange-fields"].disabled,true);
            s.els["pos-exchange-enabled"].checked=true;s.sync();
            eq(s.els["pos-exchange-product"].value,"1");
        },
        "Counter non-PCS does not expose the battery fields or exchange":async()=>{
            const s=setup(false,false,"",false,false,true);
            s.scan.value="111";s.enter();s.complete(0,true,"8.000","35.000","KG");await s.flush();
            eq(s.battery.hidden,true);eq(s.els["pos-exchange-panel"].hidden,false);
        },
        "A new exchange accepts a typed brand without quantity input":async()=>{
            const s=setup(false,false,"",false,false,true);
            s.scan.value="111";s.enter();s.complete(0,true,"8.000","35.000");await s.flush();
            s.tax.selectedOptions[0].dataset.rate="0";
            s.els["pos-exchange-enabled"].checked=true;
            s.els["pos-exchange-brand"].value="Brand outside the catalogue";
            s.els["pos-exchange-rate"].value="5.000";
            s.tender.value="30.000";s.sync();
            eq(s.els["sale-total"].value,"30.000");eq(s.submit.disabled,false);
            for(const rate of ["-1","5.0001"]){
                s.els["pos-exchange-rate"].value=rate;s.sync();eq(s.submit.disabled,true);
            }
        },
        "Old battery quantity defaults to one and can be increased independently":async()=>{
            const s=setup(false,false,"",false,false,true);
            s.scan.value="111";s.enter();s.complete(0,true,"8.000","35.000");await s.flush();
            s.qty.value="2";s.tax.selectedOptions[0].dataset.rate="0";
            s.els["pos-exchange-enabled"].checked=true;
            s.els["pos-exchange-rate"].value="5.000";
            s.tender.value="65.000";s.sync();
            eq(s.els["sale-exchange-total"].textContent,"5.000");
            eq(s.els["sale-total"].value,"65.000");eq(s.submit.disabled,false);
            s.qty.value="5";s.sync();
            eq(s.els["sale-exchange-total"].textContent,"5.000");
            eq(s.els["sale-total"].value,"170.000");
            s.qty.value="1";s.els["pos-exchange-quantity"].value="3";s.tender.value="20.000";s.sync();
            eq(s.els["sale-exchange-total"].textContent,"15.000");eq(s.els["sale-total"].value,"20.000");eq(s.submit.disabled,false);
            for(const quantity of ["","0","-1","1.5","101"]){
                s.els["pos-exchange-quantity"].value=quantity;s.sync();eq(s.submit.disabled,true);
            }
        },
        "Old battery credit is deducted once before VAT and cannot exceed the line":async()=>{
            const s=setup(false,false,"",false,false,true);s.scan.value="111";s.enter();
            s.complete(0,true,"8.000","43.000");await s.flush();
            s.tax.selectedOptions[0].dataset.rate="5";
            s.els["pos-exchange-enabled"].checked=true;s.els["pos-exchange-rate"].value="5.000";
            s.tender.value="39.900";s.sync();
            eq(s.els["sale-subtotal"].textContent,"43.000");eq(s.els["sale-discount-total"].textContent,"0.000");
            eq(s.els["sale-exchange-total"].textContent,"5.000");eq(s.els["sale-vat"].textContent,"1.900");eq(s.els["sale-total"].value,"39.900");eq(s.submit.disabled,false);
            s.els["pos-exchange-brand"].value="   ";s.sync();eq(s.submit.disabled,false);
            s.els["pos-exchange-brand"].value="x".repeat(81);s.sync();eq(s.submit.disabled,true);
            s.els["pos-exchange-brand"].value=" شركة بطاريات جديدة ";s.sync();eq(s.submit.disabled,false);


            s.els["pos-exchange-rate"].value="44.000";s.sync();eq(s.submit.disabled,true);
        },
        "Counter negotiated price stays the invoice rate, not a discount":async()=>{
            const s=setup(false,false,"",false,false,true);s.scan.value="111";s.enter();
            s.complete(0,true,"8.000","35.000");await s.flush();
            s.rate.value="36.000";s.tender.value="36.000";s.rateInput();s.rateCommit();
            eq(s.rate.value,"36.000");eq(s.els["sale-total"].value,"36.000");eq(s.submit.disabled,false);
            s.rate.value="30.000";s.tender.value="30.000";s.rateInput();s.rateCommit();
            eq(s.rate.value,"30.000");eq(Number(s.discount.value),0);eq(s.els["sale-subtotal"].textContent,"30.000");eq(s.els["sale-discount-total"].textContent,"0.000");eq(s.els["sale-total"].value,"30.000");eq(s.submit.disabled,false);
            s.qty.value="2";s.tender.value="60.000";s.sync();
            eq(s.rate.value,"30.000");eq(Number(s.discount.value),0);eq(s.els["sale-subtotal"].textContent,"60.000");eq(s.els["sale-discount-total"].textContent,"0.000");eq(s.els["sale-total"].value,"60.000");eq(s.submit.disabled,false);
        },
        "Only manually entered discount is deducted after negotiated rate and quantity":async()=>{
            const s=setup(false,false,"",false,false,true);s.scan.value="111";s.enter();
            s.complete(0,true,"8.000","35.000");await s.flush();
            s.rate.value="30.000";s.tender.value="30.000";s.rateInput();s.rateCommit();
            s.qty.value="2";s.discount.value="2.000";s.tender.value="58.000";s.discountInput();
            eq(s.rate.value,"30.000");eq(s.discount.value,"2.000");eq(s.els["sale-subtotal"].textContent,"60.000");eq(s.els["sale-discount-total"].textContent,"2.000");eq(s.els["sale-total"].value,"58.000");eq(s.submit.disabled,false);
            s.rate.value="32.000";s.tender.value="62.000";s.rateInput();s.rateCommit();
            eq(s.rate.value,"32.000");eq(s.discount.value,"2.000");eq(s.els["sale-total"].value,"62.000");
            s.qty.value="3";s.tender.value="94.000";s.sync();eq(s.discount.value,"2.000");eq(s.els["sale-total"].value,"94.000");
            s.discount.value="0.000";s.tender.value="96.000";s.discountInput();
            eq(s.rate.value,"32.000");eq(s.discount.value,"0.000");eq(s.els["sale-discount-total"].textContent,"0.000");eq(s.els["sale-total"].value,"96.000");eq(s.submit.disabled,false);
        },
        "Counter rate reduction requires existing discount permission":async()=>{
            const s=setup(false,false,"",false,false,true,false,0,false,false,false);s.scan.value="111";s.enter();
            s.complete(0,true,"8.000","35.000");await s.flush();
            eq(s.rate.min,"35.000");
            s.rate.value="34.000";s.tender.value="34.000";s.sync();eq(s.submit.disabled,true);
            s.rate.value="36.000";s.tender.value="36.000";s.sync();eq(s.submit.disabled,false);
        },
        "confirmed cash preserves gross received and net amount; changed cart invalidates confirmation":async()=>{
            const s=setup(false,true);s.scan.value="A";s.enter();s.complete(0,true,"99.000","34.500");await s.flush();
            s.tender.value="34.500";s.els["cash-received-0"].value="35.000";s.sync();
            eq(s.tender.value,"34.500");eq(s.els["sale-received-value"].textContent,"35.000");eq(s.els["sale-change-value"].textContent,"0.500");eq(s.submit.disabled,false);
            s.qty.value="2";s.sync();eq(s.els["cash-received-0"].value,"");eq(s.tender.value,"0.000");eq(s.els["sale-change-summary"].hidden,true);
        },
        "exact confirmed cash shows zero change":async()=>{
            const s=setup(false,true);s.scan.value="A";s.enter();s.complete(0);await s.flush();s.tender.value="5.000";s.els["cash-received-0"].value="5.000";s.sync();eq(s.els["sale-change-value"].textContent,"0.000");eq(s.submit.disabled,false);
        },
        "branch required customer blocks even fully paid walk-in invoice":async()=>{
            const s=setup();s.scan.value="A";s.enter();s.complete(0);await s.flush();
            s.tender.value="5.000";s.customer.value="";s.form.dataset.requireCustomer="true";s.sync();eq(s.submit.disabled,true);
            s.customer.value="1";s.sync();eq(s.submit.disabled,false);
            s.customer.value="";s.form.dataset.requireCustomer="false";s.sync();eq(s.submit.disabled,false);
        },
        "barcode-only mode avoids catalogue calls and keeps scanning after adding":async()=>{
            const s=setup(false,false,"barcode");eq(s.catalogRequests,0);s.scan.value="A";s.enter();s.complete(0);await s.flush();eq(s.select.value,"1");eq(s.scan.value,"");eq(s.catalogRequests,0);s.scan.value="A";s.enter();s.complete(1);await s.flush();eq(s.qty.value,"2");eq(s.catalogRequests,0);
        },
        "barcode-only mode rejects empty barcode without lookup":async()=>{
            const s=setup(false,false,"barcode");s.enter();await s.flush();eq(s.requests.length,0);eq(s.error.textContent,"Barcode not found.");
        },
        "Counter POS shows customer balance without adding it to this sale":async()=>{
            const s=setup(false,false,"",true);
            s.scan.value="A";s.enter();s.complete(0);await s.flush();
            s.accountRequests[0].resolve({ok:true,json:async()=>({customerId:1,outstanding:"99.000"})});await s.flush();
            eq(s.els["pos-customer-outstanding"].textContent,"99.000");
            eq(s.els["sale-total"].value,"5.000");eq(s.els["sale-due"].textContent,"5.000");
        },
        "barcode-only checkout does not load a customer account panel":async()=>{
            const s=setup(false,false,"barcode",true);eq(s.accountRequests.length,0);
        },
        "customer account ignores outdated responses and clears old links":async()=>{
            const s=setup(false,false,"customer",true);eq(s.accountRequests[0].id,"1");s.customer.value="2";s.customer.change();eq(s.accountRequests[1].id,"2");
            s.accountRequests[1].resolve({ok:true,json:async()=>({customerId:2,outstanding:"15.000"})});await s.flush();eq(s.els["pos-customer-outstanding"].textContent,"15.000");eq(s.accountLink.href,"/Sales/Ledger?customerId=2");
            s.accountRequests[0].resolve({ok:true,json:async()=>({customerId:1,outstanding:"99.000"})});await s.flush();eq(s.els["pos-customer-outstanding"].textContent,"15.000");
            s.customer.value="";s.customer.change();eq(s.els["pos-customer-account"].hidden,true);eq(s.accountLink.href,undefined);
        },
        "customer account failure is not shown as zero and permits retry":async()=>{
            const s=setup(false,false,"customer",true);s.accountRequests[0].resolve({ok:false});await s.flush();eq(s.els["pos-customer-outstanding"].textContent,"Account error");eq(s.els["pos-customer-account-retry"].hidden,false);eq(s.accountLink.href,undefined);
            s.els["pos-customer-account-retry"].click();s.accountRequests[1].resolve({ok:true,json:async()=>({customerId:1,outstanding:"0.000"})});await s.flush();eq(s.els["pos-customer-outstanding"].textContent,"0.000");eq(s.els["pos-customer-account-retry"].hidden,true);
        },
        "customer sale requires customer before saving":async()=>{
            const s=setup(false,false,"customer");s.form.dataset.requireCustomer="true";s.scan.value="A";s.enter();s.complete(0);await s.flush();s.tender.value="5.000";s.customer.value="";s.sync();eq(s.submit.disabled,true);s.customer.value="1";s.sync();eq(s.submit.disabled,false);
        },
        "barcode mode reports unknown barcode and leaves cart unchanged":async()=>{
            const s=setup(false,false,"barcode");s.scan.value="BAD";s.enter();s.complete(0,false);await s.flush();eq(s.error.textContent,"Barcode not found.");eq(s.select.value,"");eq(s.scan.value,"BAD");
        },
        "barcode mode search button scans actual barcode":async()=>{
            const s=setup(false,false,"barcode");s.scan.value="A";s.button.click();eq(s.requests.length,1);s.complete(0);await s.flush();eq(s.select.value,"1");eq(s.scan.value,"");
        },
        "repeated Enter does not duplicate barcode lookup":async()=>{
            const s=setup();s.scan.value="A";s.enter();s.enter();eq(s.requests.length,1);s.complete(0);await s.flush();eq(s.qty.value,"1");
        },
        "new input survives prior successful response":async()=>{
            const s=setup();s.scan.value="A";s.enter();s.scan.value="B";s.complete(0);await s.flush();eq(s.scan.value,"B");eq(s.select.value,"1");
        },
        "Rapid scans are processed in order without another Enter":async()=>{
            const s=setup();
            for(const code of ["A","B","B"]){s.scan.value=code;s.enter();}
            eq(s.requests.length,1);eq(s.scan.value,"");
            for(const [i,code] of ["A","B","B"].entries()){
                eq(s.submit.disabled,true);eq(s.requests[i].barcode,code);
                s.complete(i);await s.flush();
            }
            eq(s.qty.value,"3");eq(s.submit.disabled,false);
        },
        "Failed queued scan blocks save until successful rescan":async()=>{
            const s=setup();s.scan.value="A";s.enter();s.scan.value="B";s.enter();
            s.complete(0,false);await s.flush();s.complete(1);await s.flush();
            eq(s.qty.value,"1");eq(s.submit.disabled,true);
            s.scan.value="A";s.enter();s.complete(2);await s.flush();
            eq(s.qty.value,"2");eq(s.submit.disabled,false);
        },
        "Cash reselection keeps 50 received and 17 change on a 33 KD bill":async()=>{
            const s=setup(false,true,"",false,false,true,true);
            s.scan.value="A";s.enter();s.complete(0,true,"5.000","33.000");await s.flush();
            s.cash();const field=s.els["counter-received"];field.value="50";field.input();s.sync();s.cash();
            eq(field.value,"50");eq(s.els["sale-change-value"].textContent,"17.000");
            eq(s.els["cash-received-0"].value,"50.000");eq(s.submit.disabled,false);
        },
        "50-line draft uses one lookup and restores saved exchange by product ID":async()=>{
            const s=setup(false,false,"",false,false,true,false,50);
            eq(s.requests.length,1);eq(s.requests[0].ids.split(",").length,50);
            const items=Array.from({length:50},(_,i)=>({id:50-i,unit:"PCS",rate:"33.000",text:"Battery"}));
            s.requests[0].resolve({ok:true,json:async()=>items});await s.flush();
            eq(s.els["pos-exchange-product"].value,"2");eq(s.els["sale-total"].value,"1645.000");
        },
        "Missing saved exchange battery cannot move credit to another line":async()=>{
            const s=setup(false,false,"",false,false,true,false,2);
            s.requests[0].resolve({ok:true,json:async()=>[{id:1,unit:"PCS",rate:"33.000"}]});await s.flush();
            eq(s.els["pos-exchange-product"].value,"2");eq(s.submit.disabled,true);
        },
        "Zero balance explains why posting is disabled":async()=>{
            const s=setup(false,false,"",false,false,true);s.form.dataset.zeroTotal="Check exchange";
            s.scan.value="A";s.enter();s.complete(0);await s.flush();
            s.els["pos-exchange-enabled"].checked=true;s.els["pos-exchange-rate"].value="5";s.sync();
            eq(s.submit.disabled,true);eq(s.els["sale-status"].textContent,"Check exchange");
        },
        "failed lookup keeps barcode for retry":async()=>{
            const s=setup();s.scan.value="BAD";s.enter();s.complete(0,false);await s.flush();eq(s.scan.value,"BAD");eq(s.error.hidden,false);
        },
        "failed lookup does not overwrite newer input":async()=>{
            const s=setup();s.scan.value="BAD";s.enter();s.scan.value="B";s.complete(0,false);await s.flush();eq(s.scan.value,"B");eq(s.error.hidden,false);
        },
        "intentional repeated scan increments quantity exactly once":async()=>{
            const s=setup();s.scan.value="A";s.enter();s.complete(0);await s.flush();s.scan.value="A";s.enter();s.complete(1);await s.flush();eq(s.qty.value,"2");
        },
        "PCS quantity plus minus changes one unit and keeps one row":async()=>{
            const s=setup();s.scan.value="A";s.enter();s.complete(0);await s.flush();
            s.adjust(1);eq(s.qty.value,"2");s.adjust(-1);eq(s.qty.value,"1");s.adjust(-1);eq(s.qty.value,"1");
            eq(s.els["sale-total"].value,"5.000");
        },
        "zero selling price is rejected before cart insertion":async()=>{
            const f=setup(true);f.scan.value="A";f.enter();f.complete(0,true,"10.000","0.000");await f.flush();
            eq(f.select.value,"");eq(f.error.textContent,"Selling price is not configured.");
        },
        "zero stock is rejected before cart insertion":async()=>{
            const f=setup(true);f.scan.value="A";f.enter();f.complete(0,true,"0.000");await f.flush();
            eq(f.select.value,"");eq(f.error.textContent,"Insufficient stock balance.");
        },
        "repeat scan and increment cannot exceed stock":async()=>{
            const s=setup(true);s.scan.value="A";s.enter();s.complete(0,true,"1.000");await s.flush();
            eq(s.select.value,"1");s.adjust(1);eq(s.qty.value,"1");eq(s.error.textContent,"Insufficient stock balance.");
            s.scan.value="A";s.enter();s.complete(1,true,"1.000");await s.flush();eq(s.qty.value,"1");
            s.qty.value="2";s.sync();eq(s.submit.disabled,true);eq(s.els["sale-status"].textContent,"Insufficient stock balance.");
        },
        "negative stock ON permits repeat scans, quantity increase and payment":async()=>{
            const s=setup(false,false,"",false,false,false,false,0,false,false,true,true);
            s.scan.value="A";s.enter();s.complete(0,true,"-2.000");await s.flush();
            eq(s.select.value,"1");eq(s.qty.value,"1");
            s.scan.value="A";s.enter();s.complete(1,true,"-2.000");await s.flush();
            eq(s.qty.value,"2");s.adjust(1);eq(s.qty.value,"3");
            eq(s.els["sale-total"].value,"15.000");
            s.tender.value="15.000";s.sync();eq(s.submit.disabled,false);
        },
        "negative stock OFF rejects a signed negative balance without adding a cart line":async()=>{
            const f=setup(true);f.scan.value="A";f.enter();f.complete(0,true,"-2.000");await f.flush();
            eq(f.select.value,"");eq(f.error.textContent,"Insufficient stock balance.");
        },
        "fractional negative stock remains signed but does not allow negative sale quantity":async()=>{
            const s=setup(false,false,"",false,false,false,false,0,false,false,true,true);
            s.scan.value="A";s.enter();s.complete(0,true,"-0.125","5.000","KG");await s.flush();
            s.adjust(1);eq(s.qty.value,"2");
            s.qty.value="-1";s.sync();eq(s.submit.disabled,true);
        },
        "inventory off allows zero balance":async()=>{
            const s=setup();s.scan.value="A";s.enter();s.complete(0,true,"0.000");await s.flush();eq(s.select.value,"1");
        },
        "numeric unit code with PCS master name enables whole-piece battery fields":async()=>{
            const s=setup(false,false,"",false,false,true);s.scan.value="A";s.enter();s.complete(0,true,"99.000","35.000","1",true);await s.flush();
            eq(s.battery.hidden,false);eq(s.els["pos-exchange-panel"].hidden,false);eq(s.qty.step,"1");
            s.qty.value="1.001";s.sync();eq(s.submit.disabled,true);
            s.qty.value="1";s.tax.selectedOptions[0].dataset.rate="0";s.els["pos-exchange-enabled"].checked=true;
            s.els["pos-exchange-brand"].value="Other brand";s.els["pos-exchange-rate"].value="5.000";s.tender.value="30.000";s.sync();
            eq(s.els["sale-total"].value,"30.000");eq(s.submit.disabled,false);
        },
        "numeric code with non-piece unit does not enable battery fields":async()=>{
            const s=setup(false,false,"",false,false,true);s.scan.value="A";s.enter();s.complete(0,true,"99.000","5.000","2",false);await s.flush();
            eq(s.battery.hidden,true);eq(s.els["pos-exchange-panel"].hidden,false);eq(s.qty.step,"0.001");
        },
        "PCS fractional quantity cannot be posted":async()=>{
            const s=setup();s.scan.value="A";s.enter();s.complete(0);await s.flush();
            s.qty.value="1.001";s.sync();eq(s.submit.disabled,true);
        },
        "posting stays disabled during lookup and recovers":async()=>{
            const s=setup();s.scan.value="A";s.enter();eq(s.submit.disabled,true);s.complete(0);await s.flush();eq(s.submit.disabled,false);
        },
        "empty input never sends request":async()=>{const s=setup();s.enter();eq(s.requests.length,0);},
        "invoice summary reconciles subtotal discount VAT and total":async()=>{
            const s=setup();s.scan.value="A";s.enter();s.complete(0);await s.flush();
            s.qty.value="2.000";s.discount.value="0.750";s.tax.selectedOptions[0].dataset.rate="5.000";s.sync();
            eq(s.els["sale-subtotal"].textContent,"10.000");eq(s.els["sale-discount-total"].textContent,"0.750");
            eq(s.els["sale-taxable"].textContent,"9.250");eq(s.els["sale-vat"].textContent,"0.463");eq(s.els["sale-total"].value,"9.713");
        },
        "invalid lines hide summary and disable saving":async()=>{
            const s=setup();s.scan.value="A";s.enter();s.complete(0);await s.flush();
            s.discount.value="9";s.sync();eq(s.els["sale-taxable"].textContent,"—");eq(s.submit.disabled,true);
        },
        "shortcuts focus controls without posting or repeating actions":async()=>{
            const s=setup();eq(s.key("F9"),false);s.key("F2");s.key("F4");s.key("F8");
            s.scan.value="A";s.enter();s.complete(0);await s.flush();s.key("F9");s.key("F10");s.key("F4",{repeat:true});
            eq(s.focus.join(","),"barcode,add,payment,save,print");eq(s.requests.length,1);
            eq(s.key("F2",{ctrlKey:true}),false);
        },
        "POS arrow navigation uses shared next and previous, not scanner Enter":async()=>{
            const s=setup(),field={form:s.form,matches:()=>true,closest:()=>null};
            eq(s.key("ArrowDown",{target:field}),true);eq(s.key("ArrowUp",{target:field}),true);
            eq(s.moves.join(","),"1,-1");eq(s.key("ArrowDown",{target:s.scan}),false);eq(s.key("Enter",{target:field}),false);
        }
    };
    const results=[];
    for(const [name,fn] of Object.entries(cases)){try{await fn();results.push({name,pass:true});}catch(e){results.push({name,pass:false,error:e.message});}}
    return results;
}
const fs=require("node:fs");
const path=require("node:path");
const posSaveSource=fs.readFileSync(path.join(__dirname,"..","wwwroot","js","pos-save.js"),"utf8");
run(fs.readFileSync(path.join(__dirname,"..","wwwroot","js","pos-product-cards.js"),"utf8")+"\n"+fs.readFileSync(path.join(__dirname,"..","wwwroot","js","sales.js"),"utf8")).then(results=>{
    for(const r of results)console.log((r.pass?"PASS ":"FAIL ")+r.name+(r.error?": "+r.error:""));
    console.log(results.filter(r=>r.pass).length+"/"+results.length+" barcode lookup checks passed");
    if(results.some(r=>!r.pass))process.exitCode=1;
});
