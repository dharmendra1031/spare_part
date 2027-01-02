// One non-POS feedback dialog. It observes server-rendered outcomes, not guessed success.
(()=>{
    const dialog=document.getElementById("erp-save-feedback");
    if(!dialog)return;
    const content=dialog.querySelector(".erp-feedback-content"),title=dialog.querySelector("h2"),
        icon=dialog.querySelector(".erp-feedback-icon"),ok=dialog.querySelector(".erp-feedback-ok");
    let timer=0,returnFocus=null;
    const dismiss=()=>{
        clearTimeout(timer);
        if(dialog.open)dialog.close();
        if(returnFocus?.isConnected) returnFocus.focus({preventScroll:true});
        returnFocus=null;
    };
    function show(kind,nodes,delay=3000){
        clearTimeout(timer);
        dialog.dataset.kind=kind;
        title.textContent=dialog.dataset[kind];
        icon.textContent=kind==="success"?"✓":kind==="error"?"×":kind==="warning"?"!":"";
        content.replaceChildren();
        for(const node of nodes)content.append(node.cloneNode(true));
        // Copies retain safe server-rendered links but not duplicate element IDs.
        content.querySelectorAll("[id]").forEach(el=>el.removeAttribute("id"));
        ok.hidden=kind==="processing";
        if(!dialog.open){
            returnFocus=document.activeElement;
            dialog.showModal();
        }
        if(kind==="success"&&document.documentElement.dataset.printFallback!=="true")timer=setTimeout(dismiss,delay);
    }
    const message=text=>{const p=document.createElement("p");p.textContent=text;return p;};
    dialog.addEventListener("cancel",e=>{if(dialog.dataset.kind==="processing")e.preventDefault();else{e.preventDefault();dismiss();}});
    ok.addEventListener("click",dismiss);
    document.addEventListener("erp:save-feedback",e=>{
        const kind=e.detail?.kind;
        if(kind==="processing")show(kind,[message(dialog.dataset.wait)]);
        else if(kind==="error"||kind==="warning")show(kind,[message(String(e.detail?.text??""))]);
    });
    const main=document.getElementById("main-content");
    const summaries=[...document.querySelectorAll("main .validation-summary-errors")].filter(el=>el.textContent.trim());
    const sources=[...document.querySelectorAll("[data-erp-feedback-source]")];
    const errs=[...sources.filter(el=>el.dataset.erpFeedbackSource==="error"),...summaries];
    const warnings=sources.filter(el=>el.dataset.erpFeedbackSource==="warning");
    const successes=sources.filter(el=>el.dataset.erpFeedbackSource==="success");
    if(errs.length||warnings.length||successes.length){
        const active=errs.length?errs:warnings.length?warnings:successes;
        const nodes=active.flatMap(el=>[...el.childNodes]);
        const brief=active.length===1 && active[0].dataset.erpFeedbackBrief==="true";
        show(errs.length?"error":warnings.length?"warning":"success",nodes,brief?1000:3000);
        if(errs.length)returnFocus=main?.querySelector(".input-validation-error:not([type=hidden]),[aria-invalid=true]")||returnFocus;
    }
    // Run after form validation, custom submit guards, and the existing duplicate-submit handler.
    document.addEventListener("submit",e=>{
        const form=e.target;
        if(e.defaultPrevented||!form.matches("form[method=post]")||form.target==="_blank"||
           e.submitter?.formTarget==="_blank"||form.matches("[data-document-preview],[data-no-save-feedback]")||form.closest(".topbar"))return;
        if(form.querySelector("#sales-form")||form.id==="sales-form")return;
        show("processing",[message(dialog.dataset.wait)]);
    });
    window.addEventListener("pageshow",e=>{if(e.persisted&&dialog.dataset.kind==="processing")dismiss();});
})();
