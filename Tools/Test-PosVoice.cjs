const assert=require("node:assert/strict");
const {parse,speak}=require("../wwwroot/js/pos-voice.js");
const cases=[
["Amaron 55D23L",{kind:"search",query:"Amaron 55D23L"}],
["Search Amaron 55D23L.",{kind:"search",query:"Amaron 55D23L"}],
["Add Bosch",{kind:"search",query:"Bosch"}],
["खोजें Amaron",{kind:"search",query:"Amaron"}],
["بحث Bosch",{kind:"search",query:"Bosch"}],
["select 2",{kind:"select",index:2}],
["चुनें २",{kind:"select",index:2}],
["اختر ٢",{kind:"select",index:2}],
["select one",{kind:"select",index:1}],
["Quantity 2",{kind:"quantity",quantity:"2",index:null}],
["quantity 1 to 3",{kind:"quantity",quantity:"3",index:1}],
["मात्रा दो",{kind:"quantity",quantity:"2",index:null}],
["كمية ٣",{kind:"quantity",quantity:"3",index:null}],
["quantity 1.25",{kind:"quantity",quantity:"1.25",index:null}],
["cash",{kind:"payment",code:"CASH"}],
["नकद",{kind:"payment",code:"CASH"}],
["K net",{kind:"payment",code:"KNET"}],
["total",{kind:"total"}],["कुल",{kind:"total"}],["الإجمالي",{kind:"total"}],
...["","save invoice","submit","print","refund","delete item","pay card","select 0","select 1000","quantity 0","quantity -1","quantity 2.0004","quantity 0 to 2","search"].map(s=>[s,null])
];
for(const [input,expected] of cases)assert.deepEqual(parse(input),expected,input);
assert.equal(speak("3.250","en-KW"),false);
const heard=[];
globalThis.SpeechSynthesisUtterance=class {constructor(text){this.text=text;}};
globalThis.speechSynthesis={getVoices:()=>[{lang:"en-US",localService:true}],cancel(){},speak:x=>heard.push(x.text)};
assert.equal(speak("3.250","en-KW"),true);
assert.equal(heard[0],"3 Kuwaiti dinars and 250 fils");
assert.equal(speak("3.250","hi-IN"),false);
assert.equal(speak("3.2500","en-KW"),false);
assert.equal(heard.length,1);
console.log(cases.length+5+" voice command and amount assertions passed");

const {bind}=require("../wwwroot/js/pos-voice.js");
class Element extends EventTarget {
    constructor(){super();this.value="";this.disabled=false;this.dataset={};this.open=false;}
    click(){this.dispatchEvent(new Event("click"));}
    focus(){}
    showModal(){this.open=true;}
    close(){this.open=false;this.dispatchEvent(new Event("close"));}
}
async function exercise(){
    const ids=["pos-voice-listen","pos-voice-command","pos-voice-language","pos-voice-status","pos-voice-apply","pos-voice-close","pos-voice-total"];
    const elements=Object.fromEntries(ids.map(id=>[id,new Element()]));
    const dialog=new Element(),open=new Element(),calls=[];
    const form={ownerDocument:{getElementById:id=>elements[id]},dataset:{},isConnected:true,querySelectorAll:()=>[open]};
    const el=id=>elements["pos-voice-"+id];
    el("language").value="en-KW";
    let recognition,starts=0,reads=0;
    globalThis.isSecureContext=true;
    globalThis.SpeechRecognition=class{
        constructor(){recognition=this;}
        start(){starts++;}
        abort(){this.onend?.();}
    };
    bind(form,dialog,async command=>{calls.push(command);return true;},()=>{reads++;});
    open.click();
    assert.equal(starts,0);
    el("listen").click();
    assert.equal(starts,1);
    recognition.onresult({results:[{isFinal:true,0:{transcript:"search Amaron"}}]});
    assert.equal(calls.length,0);
    assert.equal(el("command").value,"search Amaron");
    el("apply").click();await Promise.resolve();await Promise.resolve();
    assert.deepEqual(calls,[{kind:"search",query:"Amaron"}]);
    assert.equal(dialog.open,false);
    open.click();el("listen").click();const stale=recognition;
    el("close").click();
    stale.onresult({results:[{isFinal:true,0:{transcript:"cash"}}]});
    assert.equal(calls.length,1);
    open.click();el("command").value="save invoice";el("apply").click();
    assert.equal(calls.length,1);
    assert.equal(dialog.open,true);
    el("close").click();
    el("total").click();assert.equal(reads,1);
    form.dataset.submitting="true";open.click();el("total").click();
    assert.equal(dialog.open,false);assert.equal(reads,1);
    console.log("Voice UI event safety assertions passed");
}
exercise().catch(error=>{console.error(error);process.exitCode=1;});
