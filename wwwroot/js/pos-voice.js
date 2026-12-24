// Optional voice UI. No microphone access until the cashier clicks Listen.
// Recognition is browser-provided; commands only prepare the existing cart.
((root)=>{
    "use strict";
    const digits=value=>String(value).replace(/[٠-٩۰-۹०-९]/g,c=>{
        const n=c.charCodeAt(0);
        return String(n>=0x966&&n<=0x96f?n-0x966:n>=0x6f0?n-0x6f0:n-0x660);
    });
    const numbers={"one":"1","two":"2","three":"3","four":"4","five":"5","six":"6","seven":"7","eight":"8","nine":"9","ten":"10","एक":"1","दो":"2","तीन":"3","चार":"4","पांच":"5","पाँच":"5","واحد":"1","اثنان":"2","ثلاثة":"3","أربعة":"4","خمسة":"5"};
    const numeric=v=>numbers[v]||v;
    const positiveInt=v=>/^[1-9]\d{0,2}$/.test(numeric(v))?Number(numeric(v)):null;
    function parse(raw){
        const original=digits(raw).trim().replace(/[.!?؟।]+$/u,"").trim();
        if(!original || original.length>150)return null;
        const normalized=original.toLowerCase().replace(/\s+/g," ");
        if(/^(total|read total|amount|कुल|टोटल|रकम|الإجمالي|المجموع|المبلغ)$/u.test(normalized))return {kind:"total"};
        if(/^(cash|pay cash|नकद|कैश|نقد|نقداً)$/u.test(normalized))return {kind:"payment",code:"CASH"};
        if(/^(knet|k-net|k net|pay knet|केनेट|كي نت|كي-نت)$/u.test(normalized))return {kind:"payment",code:"KNET"};
        let match=/^(?:select|choose|चुनें|चुनो|اختر)\s+(\S+)$/u.exec(normalized);
        if(match){const index=positiveInt(match[1]);return index?{kind:"select",index}:null;}
        match=/^(?:quantity|qty|मात्रा|क्वांटिटी|كمية)\s+(?:(\S+)\s+(?:to|से|إلى)\s+)?(\S+)$/u.exec(normalized);
        if(match){
            const index=match[1]?positiveInt(match[1]):null;
            const quantity=numeric(match[2]);
            return (!match[1]||index)&&/^\d{1,9}(?:\.\d{1,3})?$/.test(quantity)&&Number(quantity)>0
                ?{kind:"quantity",index,quantity}:null;
        }
        // No save, submit, refund or other financial action can be invoked by voice.
        if(/^(?:save|submit|print|refund|cancel|delete|post|pay|select|choose|quantity|qty|सहेजें|सेव|प्रिंट|चुनें|मात्रा|حفظ|طباعة|اختر|كمية)(?:\s|$)/u.test(normalized))return null;
        if(/^(?:search|find|add|खोजें|खोजो|بحث|ابحث|إضافة)$/iu.test(original))return null;
        const query=original.replace(/^(?:search|find|add|खोजें|खोजो|بحث|ابحث|إضافة)\s+/iu,"").trim();
        return query?{kind:"search",query}:null;
    }
    const allowedLanguages=new Set(["en-KW","en-US","ar-KW","hi-IN"]);
    const speechLocale=lang=>lang==="en-KW"?"en-US":lang;
    function speak(amount,language){
        if(!/^\d+\.\d{3}$/.test(amount)||!allowedLanguages.has(language)||!root.speechSynthesis||!root.SpeechSynthesisUtterance)return false;
        const [dinar,fils]=amount.split(".");
        const text=language==="ar-KW"?Number(dinar)+" دينار كويتي و "+Number(fils)+" فلس":
            language==="hi-IN"?Number(dinar)+" कुवैती दीनार और "+Number(fils)+" फिल्स":
            Number(dinar)+" Kuwaiti dinars and "+Number(fils)+" fils";
        try{
            const synthesis=root.speechSynthesis;
            const localVoices=synthesis.getVoices().filter(v=>v.localService);
            const voice=localVoices.find(v=>v.lang.toLowerCase()===speechLocale(language).toLowerCase())||
                localVoices.find(v=>v.lang.toLowerCase().startsWith(language.slice(0,2).toLowerCase()));
            if(!voice)return false;
            const speech=new root.SpeechSynthesisUtterance(text);
            speech.voice=voice;speech.lang=voice.lang;
            synthesis.cancel();synthesis.speak(speech);return true;
        }catch{return false;}
    }
    function bind(form,dialog,execute,speakTotal){
        const doc=form.ownerDocument;
        const get=id=>doc.getElementById(id);
        const listen=get("pos-voice-listen"),input=get("pos-voice-command"),language=get("pos-voice-language"),
            status=get("pos-voice-status"),apply=get("pos-voice-apply");
        if(!listen||!input||!language||!status||!apply)return;
        const Recognition=root.SpeechRecognition||root.webkitSpeechRecognition;
        let recognition=null,generation=0,busy=false;
        const current=()=>form.isConnected!==false&&!form.dataset.submitting&&form.dataset.historyBound!=="true";
        const report=text=>status.textContent=text;
        const stop=()=>{
            generation++;
            const r=recognition;recognition=null;
            if(r){try{r.abort();}catch{}}
            listen.disabled=!Recognition||!root.isSecureContext;
        };
        const lang=()=>allowedLanguages.has(language.value)?language.value:"en-KW";
        const open=()=>{
            if(!current()||busy||dialog.open)return;
            input.value="";report("");
            try{const saved=root.localStorage.getItem("pos.voice.language");if(allowedLanguages.has(saved))language.value=saved;}catch{}
            listen.disabled=!Recognition||!root.isSecureContext;
            if(listen.disabled)report(dialog.dataset.unsupported);
            dialog.showModal();input.focus();
        };
        try{const saved=root.localStorage.getItem("pos.voice.language");if(allowedLanguages.has(saved))language.value=saved;}catch{}
        form.querySelectorAll("[data-pos-voice-open]").forEach(b=>b.addEventListener("click",open));
        get("pos-voice-close")?.addEventListener("click",()=>{stop();dialog.close();});
        dialog.addEventListener("close",stop);
        dialog.addEventListener("cancel",stop);
        language.addEventListener("change",()=>{stop();try{root.localStorage.setItem("pos.voice.language",lang());}catch{}});
        listen.addEventListener("click",()=>{
            if(!current()||!dialog.open||!Recognition||!root.isSecureContext||recognition)return;
            const ticket=++generation;
            try{
                const r=new Recognition();recognition=r;
                r.lang=speechLocale(lang());r.continuous=false;r.interimResults=false;r.maxAlternatives=1;
                listen.disabled=true;report(dialog.dataset.listening);
                const active=()=>ticket===generation&&dialog.open&&current();
                r.onresult=e=>{
                    if(!active())return;
                    const result=e.results?.[e.resultIndex??0];
                    if(!result||!result.isFinal)return;
                    input.value=String(result[0]?.transcript||"").slice(0,150);
                    report(dialog.dataset.ready);
                };
                r.onerror=()=>{if(active())report(dialog.dataset.failed);};
                r.onend=()=>{if(ticket===generation){recognition=null;listen.disabled=false;if(active()&&!input.value)report(dialog.dataset.failed);}};
                r.start();
            }catch{stop();report(dialog.dataset.failed);}
        });
        async function run(){
            if(busy||!current()||!dialog.open)return;
            const command=parse(input.value);
            if(!command){report(dialog.dataset.invalid);return;}
            stop();busy=true;apply.disabled=true;
            dialog.close();
            try{
                const ok=await execute(command,lang());
                if(!ok&&current()){
                    dialog.showModal();report(dialog.dataset.invalid);
                }
            }catch{if(current()){if(!dialog.open)dialog.showModal();report(dialog.dataset.invalid);}}
            finally{busy=false;apply.disabled=false;}
        }
        input.addEventListener("keydown",e=>{
            if(e.key==="Enter"&&!e.isComposing){e.preventDefault();e.stopPropagation();if(!e.repeat)run();}
        });
        dialog.addEventListener("keydown",e=>{
            if(e.key==="Enter"&&e.target.tagName!=="BUTTON"){e.preventDefault();e.stopPropagation();}
        });
        apply.addEventListener("click",run);
        const read=get("pos-voice-total");
        read?.addEventListener("click",()=>{if(current())speakTotal(lang());});
    }
    const api={parse,speak,bind};
    if(typeof module==="object"&&module.exports)module.exports=api;
    else root.PosVoice=api;
})(typeof window!=="undefined"?window:globalThis);
