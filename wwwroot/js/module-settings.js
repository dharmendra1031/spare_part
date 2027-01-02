(() => {
    const get = id => document.getElementById(id);
    const on = id => !!get(id)?.checked;
    if (!get("module-config")) return;
    const explain = f => {
        const label = f.closest?.("label[data-disabled-reason]");
        if (!label) return;
        if (f.disabled) label.title = label.dataset.disabledReason;
        else label.removeAttribute("title");
    };
    const set = (id, allowed) => {
        const f = get(id);
        if (!f) return;
        if (!allowed) f.checked = false;
        f.disabled = !allowed;
        explain(f);
    };
    const form = get("module-config");
    const refreshSummary = () => {
        const total = form?.querySelectorAll("input[type=checkbox]:checked").length ?? 0;
        if (get("module-total")) get("module-total").textContent = String(total);
    };
    const sync = () => {
        const sales = on("Sales"), customer = on("Customer"), inventory = on("Inventory");
        set("NegativeStock",inventory);
        const negativeWarning=get("negative-stock-warning");if(negativeWarning)negativeWarning.hidden=!on("NegativeStock");
        set("CreditSales",sales && customer && on("Accounting"));
        const warning=get("purchase-accounting-warning");if(warning)warning.hidden=!on("Purchase")||on("Accounting");
        set("SplitPayment",sales);
        set("AllowBackdatedInvoices",sales);
        refreshSummary();
    };
    form?.addEventListener("change", sync);
    get("module-reset")?.addEventListener("click", () => { form.reset(); sync(); });
    sync();
})();
