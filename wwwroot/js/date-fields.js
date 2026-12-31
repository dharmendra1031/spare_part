// Keep the browser's ISO value and calendar; display and edit dates as dd-MM-yyyy.
(() => {
    const fields = new WeakMap();
    const rtl = document.documentElement.dir === "rtl";
    const message = rtl ? "أدخل تاريخاً صحيحاً بصيغة يوم-شهر-سنة" : "Enter a valid date in dd-MM-yyyy format.";
    const display = value => value ? value.split("-").reverse().join("-") : "";
    const selector = 'input[type="date"]';

    function refresh(input, force = false) {
        const state = fields.get(input);
        if (!state) return;
        state.text.disabled = input.disabled;
        state.text.readOnly = input.readOnly;
        state.text.required = input.required;
        state.button.disabled = input.disabled || input.readOnly;
        if (force || state.value !== input.value) {
            state.value = input.value;
            if (force) state.committed = input.value;
            state.text.value = display(input.value);
            state.text.setCustomValidity("");
        }
    }

    function enhance(input) {
        if (fields.has(input) || typeof input.showPicker !== "function") return;
        const wrapper = document.createElement("span");
        wrapper.className = "erp-date-field";
        const text = document.createElement("input");
        text.type = "text";
        text.className = input.className;
        text.placeholder = "dd-mm-yyyy";
        text.maxLength = 10;
        text.dir = "ltr";
        text.autocomplete = "off";
        text.dataset.dateDisplay = "";
        text.setAttribute("aria-label", [...input.labels].map(label => label.textContent.trim()).join(" ") || (rtl ? "التاريخ" : "Date"));
        const button = document.createElement("button");
        button.type = "button";
        button.className = "erp-date-picker";
        button.tabIndex = -1;
        button.setAttribute("aria-label", rtl ? "فتح التقويم" : "Open calendar");
        button.innerHTML = '<svg viewBox="0 0 24 24" width="18" height="18" fill="none" stroke="currentColor" stroke-width="1.7" aria-hidden="true"><rect x="4" y="5" width="16" height="16" rx="2"/><path d="M8 3v4m8-4v4M4 10h16"/></svg>';
        input.before(wrapper);
        wrapper.append(text, input, button);
        input.tabIndex = -1;
        input.classList.add("erp-date-value");
        const state = { text, button, value: undefined, committed: input.value };
        fields.set(input, state);
        refresh(input);

        function readText() {
            const value = text.value.trim();
            const match = /^(\d{2})-(\d{2})-(\d{4})$/.exec(value);
            input.value = match ? `${match[3]}-${match[2]}-${match[1]}` : "";
            state.value = input.value;
            const valid = !value || (match && display(input.value) === value);
            text.setCustomValidity(valid ? (input.validity.rangeUnderflow || input.validity.rangeOverflow || input.validity.stepMismatch ? input.validationMessage : "") : message);
            if (valid && text.validity.valid) input.dispatchEvent(new Event("input", { bubbles: true }));
        }

        text.addEventListener("input", event => {
            event.stopPropagation();
            readText();
        });
        text.addEventListener("change", event => {
            event.stopPropagation();
            if (!text.reportValidity()) return;
            text.value = display(input.value);
            if (state.committed !== input.value) {
                state.committed = input.value;
                input.dispatchEvent(new Event("change", { bubbles: true }));
            }
        });
        input.addEventListener("input", () => refresh(input));
        input.addEventListener("change", () => {
            refresh(input);
            state.committed = input.value;
        });
        input.addEventListener("invalid", event => {
            event.preventDefault();
            const ownMessage = text.validationMessage;
            text.setCustomValidity(ownMessage || input.validationMessage);
            text.reportValidity();
            if (!ownMessage) text.setCustomValidity("");
        });
        input.addEventListener("focus", () => text.focus());
        button.addEventListener("click", () => {
            try { input.showPicker(); } catch { text.focus(); }
        });
        text.addEventListener("keydown", event => {
            if (event.altKey && event.key === "ArrowDown") {
                event.preventDefault();
                button.click();
            } else if (event.key === "Enter" && !text.reportValidity()) {
                event.preventDefault();
                event.stopPropagation();
            } else if (event.key === "Enter" && text.closest("dialog")) {
                // Existing lookup dialogs bind Enter directly to their ISO inputs.
                input.dispatchEvent(new KeyboardEvent("keydown", { key: "Enter", bubbles: true, cancelable: true }));
                event.preventDefault();
                event.stopPropagation();
            }
        });
    }

    function scan(root) {
        if (root.matches?.(selector)) enhance(root);
        root.querySelectorAll?.(selector).forEach(enhance);
    }

    window.DateFields = {
        refresh,
        valid(input) { return fields.get(input)?.text.reportValidity() ?? true; },
        // Warranty units clone a row. Remove only the generated controls first.
        unwrap(root) {
            root.querySelectorAll(".erp-date-field").forEach(wrapper => {
                const input = wrapper.querySelector(selector);
                input.classList.remove("erp-date-value");
                input.removeAttribute("tabindex");
                wrapper.replaceWith(input);
            });
        }
    };
    scan(document);
    new MutationObserver(records => {
        for (const record of records) {
            if (record.type === "attributes") refresh(record.target);
            else record.addedNodes.forEach(node => { if (node.nodeType === 1) scan(node); });
        }
    }).observe(document.body, { subtree: true, childList: true, attributes: true, attributeFilter: ["disabled", "readonly", "required"] });
    document.addEventListener("reset", event => setTimeout(() => {
        event.target.querySelectorAll(selector).forEach(input => refresh(input, true));
    }, 0));
})();
