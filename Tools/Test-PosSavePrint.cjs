// Exercise the production POS submit handler without SQL, a live sale, or a printer.
const assert=require("node:assert/strict");
const fs=require("node:fs");
const vm=require("node:vm");
const path=require("node:path");
const source=fs.readFileSync(path.join(__dirname,"../wwwroot/js/pos-save.js"),"utf8");
async function scenario({print=true,blocked=false,responseOk=true,printUrl="/Sales/Print/42",token="csrf-token",failPost=false}={}){
    const error={hidden:true,textContent:""};
    const submitter={name:print?"print":"",value:print?"true":"",disabled:false};
    const buttons=[{disabled:false},{disabled:false}];
    const form={dataset:{saveError:"Save uncertain"},inert:false,action:"https://pos.example/Sales/Create",
        querySelectorAll:()=>buttons,addEventListener:(event,fn)=>{assert.equal(event,"submit");form.submit=fn;}};
    const navigation=[],posts=[],opens=[];
    const popup={closed:false,opener:{},close(){this.closed=true;},location:{replace(){throw Error("Unexpected details navigation");}}};
    popup.document={
        body:{appendChild(element){assert.equal(element.method,"POST");}},
        createElement(tag){
            if(tag==="input")return {};
            assert.equal(tag,"form");
            return {fields:[],appendChild(field){this.fields.push(field);},submit(){
                if(failPost)throw Error("blocked");
                posts.push({action:this.action,target:this.target,method:this.method,fields:this.fields});
            }};
        }
    };
    class FakeFormData {
        constructor(f){assert.equal(f,form);this.fields=new Map([["__RequestVerificationToken",token]]);}
        set(k,v){this.fields.set(k,v);}
        get(k){return this.fields.get(k);}
    }
    let saves=0;
    const fetch=async(url,options)=>{
        saves++;assert.equal(url,form.action);assert.equal(options.method,"POST");
        assert.equal(options.body.get("print"),print?"true":undefined);
        return {ok:responseOk,redirected:false,headers:{get:()=>"application/json"},
            json:async()=>responseOk?{id:42,invoiceUrl:"/Sales/Details/42?print=true",printUrl,nextUrl:"/Sales/Create?savedId=42"}:{errors:["Posting failed"]}};
    };
    const location={href:"https://pos.example/Sales/Create",origin:"https://pos.example",replace:s=>navigation.push(s)};
    const window={fetch,FormData:FakeFormData,open:(url,target)=>{
        opens.push({url,target});return blocked?null:popup;
    }};
    vm.runInNewContext(source,{document:{getElementById:id=>id==="sales-form"?form:error},window,fetch,FormData:FakeFormData,location,URL});
    await form.submit({defaultPrevented:false,preventDefault(){},submitter});
    assert.equal(saves,1);
    return {form,error,buttons,popup,navigation,posts,opens};
}
async function invoiceDateScenario(){
    const dateSource=fs.readFileSync(path.join(__dirname,"../wwwroot/js/pos-invoice-date.js"),"utf8");
    const element=(value="")=>({value,hidden:true,disabled:false,handlers:{},addEventListener(k,fn){this.handlers[k]=fn;},focus(){},reportValidity(){return !!this.value;}});
    const date=Object.assign(element("2027-01-02"),{min:"1900-01-01",max:"2027-01-02",dispatchEvent(e){this.handlers.change(e);}}),
        approval=element(),password=element(),error=element(),confirm=element(),cancel=element(),pending=element(),today=element();
    const dialog=Object.assign(element(),{open:false,dataset:{url:"/Sales/AuthorizeInvoiceDate",error:"Try again"},showModal(){this.open=true;},close(){this.open=false;this.handlers.close();}});
    const form={dataset:{},querySelector:s=>({value:s.includes("Verification")?"csrf":"bill-token"})};
    const elements={"sales-form":form,"pos-sale-date":date,"pos-invoice-date-dialog":dialog,"pos-date-approval":approval,"pos-date-password":password,"pos-date-error":error,"pos-date-confirm":confirm,"pos-date-cancel":cancel,"pos-pending-invoice-date":pending,"pos-date-today":today};
    class Payload{fields=new Map();set(k,v){this.fields.set(k,v);}}
    let okay=false;
    const fetch=async(url,options)=>{
        assert.equal(url,"/Sales/AuthorizeInvoiceDate");assert.equal(options.body.fields.get("token"),"bill-token");
        assert.equal(options.body.fields.get("__RequestVerificationToken"),"csrf");
        if(options.body.fields.get("saleDate")==="2027-01-02"){
            assert.equal(options.body.fields.get("password"),"");
            return {ok:true,json:async()=>({approval:""})};
        }
        assert.equal(options.body.fields.get("saleDate"),"2027-01-01");
        assert.equal(options.body.fields.get("password"),okay?"right":"wrong");
        return {ok:okay,json:async()=>okay?{approval:"signed-grant"}:{message:"Incorrect password"}};
    };
    const dateWindow={DateFields:{refresh(){}}};
    vm.runInNewContext(dateSource,{document:{getElementById:id=>elements[id]},window:dateWindow,fetch,AbortController,FormData:Payload,Event:class{stopImmediatePropagation(){}}});
    const pick=value=>{date.value=value;date.handlers.change({stopImmediatePropagation(){}});};
    pick("2027-01-01");assert.equal(dialog.open,true);assert.equal(date.value,"2027-01-02");assert.equal(pending.textContent,"01-01-2027");
    password.value="wrong";await confirm.handlers.click();assert.equal(error.textContent,"Incorrect password");assert.equal(date.value,"2027-01-02");assert.equal(password.value,"");assert.equal(approval.value,"");
    okay=true;password.value="right";await confirm.handlers.click();assert.equal(date.value,"2027-01-01");assert.equal(approval.value,"signed-grant");assert.equal(password.disabled,true);assert.equal(dialog.open,false);
    pick("2026-12-31");cancel.handlers.click();assert.equal(date.value,"2027-01-01");assert.equal(approval.value,"signed-grant");assert.equal(dialog.open,false);
    assert.equal(today.hidden,false);
    assert.equal(dateWindow.requirePosInvoiceDateApproval(true),true);assert.equal(dialog.open,true);assert.equal(date.value,"2027-01-01");
    password.value="right";await confirm.handlers.click();assert.equal(approval.value,"signed-grant");
    await today.handlers.click();assert.equal(date.value,"2027-01-02");assert.equal(approval.value,"");assert.equal(dialog.open,false);assert.equal(today.hidden,true);
    console.log("PASS POS date password popup: rollback, correct approval, cancel, expiry reapproval, Today server reset.");
}
(async()=>{
    await invoiceDateScenario();
    const success=await scenario();
    assert.deepEqual(success.opens,[{url:"about:blank",target:"_blank"}]);
    assert.equal(success.popup.opener,null);
    assert.equal(success.posts.length,1);
    assert.equal(success.posts[0].action,"https://pos.example/Sales/Print/42");
    assert.equal(success.posts[0].target,"_self");
    assert.deepEqual(success.posts[0].fields.map(x=>[x.name,x.value]),[["id","42"],["__RequestVerificationToken","csrf-token"]]);
    assert.deepEqual(success.navigation,["https://pos.example/Sales/Create?savedId=42"]);
    const save=await scenario({print:false});assert.equal(save.opens.length,0);assert.equal(save.posts.length,0);assert.equal(save.navigation.length,1);
    const failure=await scenario({responseOk:false});assert.equal(failure.popup.closed,true);assert.equal(failure.posts.length,0);assert.equal(failure.navigation.length,0);assert.equal(failure.form.inert,false);assert.equal(failure.error.textContent,"Posting failed");
    const blocked=await scenario({blocked:true});assert.equal(blocked.posts.length,0);assert.equal(blocked.navigation.length,1);
    const unsafe=await scenario({printUrl:"https://other.example/Print/42"});assert.equal(unsafe.posts.length,0);assert.equal(unsafe.popup.closed,true);assert.equal(unsafe.navigation.length,1);
    const missingToken=await scenario({token:""});assert.equal(missingToken.posts.length,0);assert.equal(missingToken.popup.closed,true);assert.equal(missingToken.navigation.length,1);
    const failedPrint=await scenario({failPost:true});assert.equal(failedPrint.posts.length,0);assert.equal(failedPrint.popup.closed,true);assert.equal(failedPrint.navigation.length,1);
    console.log("PASS 7 POS Save & Print cases: direct protected POST, Save, failure, popup block, external URL, missing token, print submission failure.");
})().catch(e=>{console.error(e);process.exit(1);});


async function counterRefresh(){
 const assert=require('node:assert/strict'),vm=require('node:vm');
 let form,saves=[],gets=[],nav=[],hist=[],inits=[],saved=0,stale=false;
 const identity={'pos-branch-code':{textContent:'2'},'pos-terminal-code':{textContent:'201'}};
 const build=(id,token=id)=>({dataset:{counterPos:'true',savedInvoiceId:String(id),counterReady:'true'},inert:false,action:'https://pos.example/Sales/Create',token:'token-'+token,csrf:'csrf-'+id,buttons:[{disabled:false}],querySelectorAll(){return this.buttons;},querySelector(s){return {value:s.includes('Verification')?this.csrf:s==='#terminal'?'2':this.token};},addEventListener(event,fn){assert.equal(event,'submit');assert.equal(this.submit,undefined);this.submit=fn;}});
 form=build(0);
 const current={contains:node=>node===form,replaceChildren(node){form=node;},querySelectorAll:()=>[]};
 const error={hidden:true,textContent:''};
 const document={documentElement:{lang:'en',dir:'ltr'},getElementById:id=>id==='sales-form'?form:id==='sale-error'?error:id==='main-content'?current:identity[id],querySelector:()=>({textContent:'Cashier A'}),importNode:node=>node};
 class FakeFormData{constructor(f){this.f=f;}set(){}get(k){return k==='Token'?this.f.token:this.f.csrf;}}
 const fetch=async(url,opts)=>{if(opts.method==='POST'){saves.push(opts.body.get('Token'));saved++;return {ok:true,redirected:false,headers:{get:()=> 'application/json'},json:async()=>({id:saved,invoiceUrl:'/Sales/Details/'+saved,nextUrl:'/Sales/Create?savedId='+saved})};}gets.push(url);return {ok:true,redirected:false,text:async()=>String(saved)};};
 class Parser{parseFromString(value){const bill=build(Number(value),stale?Number(value)-1:Number(value));const main={querySelector:()=>bill,querySelectorAll:()=>[],childNodes:[bill]};return {documentElement:document.documentElement,querySelector:document.querySelector,getElementById:id=>id==='main-content'?main:identity[id]};}}
 const location={href:form.action,origin:'https://pos.example',replace:url=>nav.push(url)};
 const window={fetch,FormData:FakeFormData,DOMParser:Parser,history:{replaceState:(_,__,url)=>hist.push(url)},initializePosSales:()=>inits.push('sales'),initializePosInvoiceHistory:()=>inits.push('history'),initializePosClock:()=>inits.push('clock'),initializeSearchSelects:()=>inits.push('selects')};
 vm.runInNewContext(source,{document,window,fetch,FormData:FakeFormData,location,URL});
 const event=()=>({defaultPrevented:false,preventDefault(){},submitter:{name:'',disabled:false}});
 const first=form;
 for(let i=1;i<=20;i++){await form.submit(event());assert.equal(form.token,'token-'+i);}
 assert.notEqual(form,first);assert.equal(first.inert,true);assert.equal(nav.length,0);assert.equal(hist.length,20);assert.equal(inits.length,80);
 window.initializePosSave();stale=true;await form.submit(event());assert.equal(nav.length,1);assert.equal(form.inert,true);assert.deepEqual(saves,Array.from({length:21},(_,i)=>'token-'+i));assert.equal(gets.length,21);
 console.log('PASS counter refresh sequence: 20 new tokens and one submit handler; stale refresh falls back to GET only.');
}
counterRefresh().catch(e=>{console.error(e);process.exit(1);});
