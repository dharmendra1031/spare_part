const { chromium } = require("playwright");
const assert = require("node:assert/strict");
const path = require("node:path");

(async () => {
    const browser = await chromium.launch({
        headless: true,
        ...(process.env.CHROMIUM_PATH ? { executablePath: process.env.CHROMIUM_PATH } : {}),
        args: ["--no-sandbox"]
    });
    try {
        for (const [locale, dir] of [["en-US", "ltr"], ["ar-KW", "rtl"]]) {
            const page = await browser.newPage({ locale, viewport: { width: 360, height: 640 } });
            await page.setContent(`<html dir="${dir}"><body><main id="main-content"><form id="dates">
              <div class="field"><label for="start">Start date</label><input id="start" name="from" type="date" value="2026-12-31" required></div>
              <div class="field"><label for="end">End date</label><input id="end" name="to" type="date" max="2026-12-31"></div>
              <div class="field"><label for="readonly">Readonly date</label><input id="readonly" type="date" readonly value="2026-01-02"></div>
              <div id="units"><div class="field" id="unit"><label for="warranty">Warranty</label><input id="warranty" name="InstallDate" type="date" value="2026-12-03"></div></div>
              <button type="submit">Save</button></form></main></body></html>`);
            await page.addStyleTag({ path: path.resolve("wwwroot/css/site.css") });
            await page.addScriptTag({ path: path.resolve("wwwroot/js/date-fields.js") });
            const shown = id => page.locator(`.erp-date-field:has(#${id}) [data-date-display]`);
            assert.equal(await shown("start").inputValue(), "31-12-2026");
            assert.equal(await shown("readonly").inputValue(), "02-01-2026");
            assert.equal(await shown("readonly").evaluate(el => el.readOnly), true);
            await shown("start").fill("29-02-2024");
            await shown("end").fill("31-02-2026");
            assert.equal(await page.locator("#start").inputValue(), "2024-02-29");
            assert.equal(await shown("end").evaluate(el => el.checkValidity()), false);
            await shown("end").fill("01-01-2027");
            assert.equal(await shown("end").evaluate(el => el.checkValidity()), false);
            await shown("end").fill("31-12-2026");
            assert.equal(await page.locator("#dates").evaluate(form => form.checkValidity()), true);
            assert.deepEqual(await page.locator("#dates").evaluate(form => Object.fromEntries(new FormData(form))),
                { from: "2024-02-29", to: "2026-12-31", InstallDate: "2026-12-03" });
            // Native calendar changes propagate to the display.
            await page.locator("#end").evaluate(el => {
                el.value = "2026-11-09";
                el.dispatchEvent(new Event("input", { bubbles: true }));
                el.dispatchEvent(new Event("change", { bubbles: true }));
            });
            assert.equal(await shown("end").inputValue(), "09-11-2026");
            // Actual POS clone pattern: preserve only the real date control.
            await page.evaluate(() => {
                const row = document.getElementById("unit").cloneNode(true);
                DateFields.unwrap(row);
                row.id = "unit-2";
                row.querySelector("input").id = "warranty-2";
                row.querySelector("label").htmlFor = "warranty-2";
                row.querySelector("input").name = "ExtraInstallDate";
                document.getElementById("units").append(row);
                row.querySelector("input").value = "2026-12-04";
            });
            await shown("warranty-2").waitFor();
            assert.equal(await shown("warranty-2").inputValue(), "04-12-2026");
            await page.locator("#warranty-2").evaluate(el => el.disabled = true);
            assert.equal(await shown("warranty-2").isDisabled(), true);
            await shown("end").fill("bad");
            await page.locator("#end").evaluate(el => { el.value = ""; DateFields.refresh(el, true); });
            assert.equal(await shown("end").inputValue(), "");
            assert.equal(await shown("end").evaluate(el => el.checkValidity()), true);
            await page.locator("label[for=start]").click();
            assert.equal(await shown("start").evaluate(el => el === document.activeElement), true);
            await page.locator("#dates").evaluate(form => form.reset());
            await page.waitForFunction(() => document.querySelector("[data-date-display]").value === "31-12-2026");
            console.log(`PASS ${locale}: exact format, leap year, invalid date, max date, ISO payload, native changes, clone, readonly, reset and label focus`);
            await page.close();
        }
    } finally { await browser.close(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
