(() => {
    const form=document.querySelector("[data-price-change]");
    if(!form)return;
    // Typing a new price selects that row; users can uncheck it to exclude it.
    form.addEventListener("input", event=>{
        const field=event.target;
        if(!(field instanceof HTMLInputElement)||!field.matches("[data-price-entry]"))return;
        const row=field.closest("tr");
        const selected=row?.querySelector("[data-price-selected]");
        if(selected)selected.checked=[...row.querySelectorAll("[data-price-entry]")].some(input=>input.value.trim()!=="");
    });
})();
