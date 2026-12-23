(() => {
    const get = id => document.getElementById(id);
    const on = id => !!get(id)?.checked;
    if (!get("SpareParts")) return;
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
        let total = 0;
        ["common","parts"].forEach(group => {
            const panel = form?.querySelector('[data-module-group="' + group + '"]');
            const count = panel?.querySelectorAll("input[type=checkbox]:checked").length ?? 0;
            const output = get("module-" + group + "-count");
            if (output) output.textContent = String(count);
            total += count;
        });
        if (get("module-total")) get("module-total").textContent = String(total);
    };
    const sync = () => {
        const parts = on("SpareParts"), sales = on("Sales"), customer = on("Customer"), inventory = parts && on("Inventory");
        set("NegativeStock",inventory);
        set("AutoCreateProductSubcategory",parts);
        set("BarcodeScanning",parts && sales);
        set("CreditSales",sales && parts && customer);
        set("SplitPayment",sales && parts);
        set("Warranty",sales && parts);
        refreshSummary();
    };
    form?.addEventListener("change", sync);
    get("module-reset")?.addEventListener("click", () => { form.reset(); sync(); });
    sync();
})();
