// Preview only; the controller validates and posts the receipt independently.
(() => {
    const qty = document.getElementById("old-battery-quantity");
    const price = document.getElementById("old-battery-price");
    const total = document.getElementById("ob-receipt-total");
    if (!qty || !price || !total) return;
    function preview() {
        const q = qty.value, p = price.value;
        // Calculate in thousandths of KD, without floating point rounding.
        if (!qty.validity.valid || !price.validity.valid || !/^\d{1,6}$/.test(q) || !/^(?:\d{1,15}(?:\.\d{0,3})?|\.\d{1,3})$/.test(p)) {
            total.value = "—";
            return;
        }
        const [whole, fraction = ""] = p.split(".");
        const amount = BigInt(q) * (BigInt(whole || "0") * 1000n + BigInt(fraction.padEnd(3, "0")));
        if (amount > 999999999999999999n) { total.value = "—"; return; }
        total.value = (amount / 1000n).toString().replace(/\B(?=(\d{3})+(?!\d))/g, ",") + "." + (amount % 1000n).toString().padStart(3, "0");
    }
    qty.addEventListener("input", preview);
    price.addEventListener("input", preview);
    preview();
})();
