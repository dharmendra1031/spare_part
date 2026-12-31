(() => {
    const open = document.getElementById("pos-day-closing-open");
    const dialog = document.getElementById("pos-day-closing-dialog");
    if (!open || !dialog) return;
    const body = document.getElementById("pos-day-closing-body");
    const status = document.getElementById("pos-day-closing-status");
    const close = document.getElementById("pos-day-closing-close");
    let request;
    open.addEventListener("click", async () => {
        if (dialog.open) return;
        request = new AbortController();
        const current = request;
        body.replaceChildren();
        status.textContent = dialog.dataset.loading;
        status.hidden = false;
        dialog.showModal();
        close.focus();
        try {
            const response = await fetch(dialog.dataset.url, { signal: current.signal, cache: "no-store", headers: { Accept: "text/html" } });
            if (!response.ok || response.redirected) throw new Error("Day closing unavailable");
            const template = document.createElement("template");
            template.innerHTML = await response.text();
            if (!dialog.open || current !== request) return;
            const report = template.content.querySelector('[data-day-closing-popup-content="true"]');
            if (!report) throw new Error("Day closing unavailable");
            body.replaceChildren(report);
            status.hidden = true;
        } catch (error) {
            if (!current.signal.aborted && current === request && dialog.open) status.textContent = dialog.dataset.error;
        }
    });
    close.addEventListener("click", () => dialog.close());
    dialog.addEventListener("close", () => {
        request?.abort();
        body.replaceChildren();
        status.hidden = true;
        open.focus();
    });
})();
