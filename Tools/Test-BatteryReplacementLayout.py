"""Bilingual responsive browser fixture using the production replacement JS/CSS and Select2."""
from pathlib import Path
from playwright.sync_api import sync_playwright
import os
import json
root=Path(__file__).resolve().parent.parent
css=(root/'wwwroot/css/site.css').read_text(encoding='utf-8')+(root/'wwwroot/css/battery-replacement.css').read_text(encoding='utf-8')
scripts=[root/'wwwroot/lib/jquery/jquery.min.js',root/'wwwroot/lib/select2/select2.min.js',root/'wwwroot/js/battery-replacement.js']
def fixture(rtl=False):
    return f"""<!doctype html><html dir="{'rtl' if rtl else 'ltr'}"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1"><style>{css}</style></head><body><main class="content"><form class="form-panel transaction-workspace br-workspace" id="replacement-form" data-info-url="/invoice" data-error="Invalid" data-stock-error="Insufficient stock" data-payment-error="Payment required" data-source-error="Clear items" data-invoice-error="Invoice error" data-under="Under warranty" data-expired="Expired" data-empty="Empty" data-no-warranty="Not recorded" data-no-serial="No eligible battery" data-serial-error="New serial required" data-duplicate-serial="Duplicate serial">
<div class="br-meta"><div>Replacement No. <strong>BR-2-000001</strong></div><div>Branch <strong>2</strong></div><div>Cashier <strong>Operator</strong></div></div>
<section class="br-panel"><h2>Customer</h2><div class="br-grid"><div class="field"><label>Original Invoice</label><select id="br-invoice" name="InvoiceId"><option value="">Optional</option><option value="1">INV-2-000001</option></select></div><div class="field"><input id="br-customer"></div><div class="field"><input id="br-mobile"></div><div class="field" id="br-purchase-wrap" hidden><input id="br-purchase-date" readonly></div><div class="field" id="br-warranty-wrap" hidden><input id="br-expiry" readonly><small id="br-warranty"></small></div></div></section>
<div class="br-entry"><section class="br-panel"><h2>Old battery</h2><div class="br-grid"><div class="field br-wide"><select id="br-old"><option value="">Choose</option><option value="1">Amaron AM-60L</option></select></div><div class="field"><input id="br-old-serial" list="br-serial-options"><datalist id="br-serial-options"></datalist></div><div class="field"><select id="br-reason"><option value="">Choose reason</option><option value="1">Not working</option></select></div></div></section>
<section class="br-panel"><h2>New battery</h2><div class="br-grid"><div class="field br-wide"><select id="br-new"><option value="">Choose</option><option value="2">Bosch S4-60L</option></select></div><div class="field"><input id="br-new-serial"></div><div class="field"><input id="br-quantity" type="number" value="1"></div><div class="br-available br-wide">Available <strong id="br-available">—</strong></div></div></section>
<section class="br-panel br-charges"><h2>Charges</h2><div class="field"><input id="br-charge" inputmode="decimal"></div><div class="br-total"><span>Total</span><strong id="br-total">0.000</strong></div><div class="field" id="br-payment-wrap" hidden><select id="br-payment" name="PaymentTypeId"><option value="">Select</option><option value="1">Cash</option></select></div><div class="br-add-row"><button id="br-add" type="button">Add Item</button></div></section></div>
<section class="br-panel"><div class="br-table-header"><h2>Replacement items <span id="br-count"></span></h2></div><div class="table-scroll"><table class="data-table br-table"><thead><tr>{''.join('<th>Column</th>' for _ in range(8))}</tr></thead><tbody id="br-lines"></tbody></table></div><div id="br-hidden-lines"></div><p id="br-error" hidden></p></section>
<footer class="transaction-actions br-actions"><button id="save" type="submit">Save &amp; Print</button></footer><script type="application/json" id="br-initial">[]</script></form></main></body></html>"""
with sync_playwright() as p:
    executable=os.getenv("TEST_CHROMIUM")
    browser=p.chromium.launch(executable_path=executable,headless=True,args=["--no-sandbox"]) if executable else p.chromium.launch(channel="msedge",headless=True)
    for rtl in (False,True):
        page=browser.new_page(viewport={"width":1366,"height":768})
        errors=[]
        page.on("pageerror",lambda e:errors.append(str(e)))
        page.route("http://replacement.test/**",lambda r:r.fulfill(content_type="text/html",body=fixture(rtl)) if r.request.url.endswith("/") else r.fulfill(content_type="application/json",body=json.dumps({"customerName":"Sample Customer","customerMobile":"12345678","purchaseDate":"2026-01-01","lines":[{"productId":1,"text":"Amaron AM-60L","remaining":1,"requiresSerial":True,"units":[{"serial":"ORIG-001","expiry":"2027-01-01"}]}]})))
        page.goto("http://replacement.test/")
        for script in scripts: page.add_script_tag(path=str(script))
        page.evaluate("""()=>{document.querySelector('form').addEventListener('submit',e=>{if(e.defaultPrevented)return;e.preventDefault();window.saved=Object.fromEntries(new FormData(e.target));});}""")
        assert page.locator("#br-payment-wrap").is_hidden()
        assert page.locator("#br-purchase-wrap").is_hidden()
        assert page.locator("#br-warranty-wrap").is_hidden()
        page.select_option("#br-invoice","1")
        page.wait_for_function("document.getElementById('br-customer').value==='Sample Customer'")
        assert page.locator("#br-old").input_value()=="1"
        assert page.locator("#br-old-serial").input_value()=="ORIG-001"
        assert page.locator("#br-purchase-wrap").is_visible()
        assert page.locator("#br-expiry").input_value()=="2027-01-01"
        # Clearing the optional source must not retain the previous customer.
        page.select_option("#br-invoice","")
        assert page.locator("#br-customer").input_value()==""
        assert page.locator("#br-mobile").input_value()==""
        assert page.locator("#br-purchase-wrap").is_hidden()
        page.select_option("#br-invoice","1")
        page.wait_for_function("document.getElementById('br-old-serial').value==='ORIG-001'")
        page.evaluate("""()=>{$('#br-new').val('2').trigger({type:'select2:select',params:{data:{id:'2',available:5}}});}""")
        page.select_option("#br-reason","1")
        page.locator("#save").click()
        assert page.evaluate("typeof window.saved==='undefined'")
        assert page.locator("#br-error").text_content()=="New serial required"
        page.locator("#br-new-serial").fill("NEW-001")
        page.locator("#save").click()
        page.wait_for_function("window.saved?.['Lines[0].Charge']==='0.000'")
        assert page.evaluate("window.saved['Lines[0].OldProductId']")=="1"
        assert page.evaluate("window.saved.PaymentTypeId===undefined")
        # New page: actual positive amount, single save, payment, no additional review step.
        page.reload()
        for script in scripts: page.add_script_tag(path=str(script))
        page.evaluate("""()=>{document.querySelector('form').addEventListener('submit',e=>{if(e.defaultPrevented)return;e.preventDefault();window.saved=Object.fromEntries(new FormData(e.target));});$('#br-old').val('1');$('#br-new').val('2').trigger({type:'select2:select',params:{data:{id:'2',available:2}}});}""")
        page.select_option("#br-reason","1")
        page.locator("#br-charge").fill("2.500")
        assert page.locator("#br-payment-wrap").is_visible()
        assert page.locator("#br-total").inner_text()=="2.500"
        assert page.locator("#br-payment").input_value()==""
        page.locator("#save").click()
        assert page.evaluate("typeof window.saved==='undefined'")
        assert page.locator("#br-error").text_content()=="Payment required"
        page.select_option("#br-payment","1")
        page.locator("#save").click()
        page.wait_for_function("window.saved?.['Lines[0].Charge']==='2.500'")
        assert page.evaluate("window.saved.PaymentTypeId")=="1"
        for width,height in ((1920,1065),(1366,768),(1008,561),(390,844),(320,568)):
            page.set_viewport_size({"width":width,"height":height})
            assert page.evaluate("document.documentElement.scrollWidth<=innerWidth+2"),f"page overflow {rtl} {width}"
            assert page.locator("#save").is_visible()
            # Every outer section must span the same full row, not the shared workspace columns.
            assert page.evaluate("""()=>{const form=document.querySelector("#replacement-form"), sections=[form.querySelector(".br-meta"),form.querySelector(":scope > .br-panel"),form.querySelector(".br-entry"),form.querySelector(":scope > .br-panel:last-of-type"),form.querySelector(".br-actions")];const rect=sections.map(x=>x.getBoundingClientRect());return rect.every((r,i)=>Math.abs(r.width-rect[0].width)<2&&Math.abs(r.x-rect[0].x)<2&&(i===0||r.top>=rect[i-1].bottom-1));}"""),f"outer grid rows collapsed {rtl} {width}"
            # On desktop, the three battery/charges cards sit side by side and the item table fits.
            if width>=1008:
                assert page.evaluate("""()=>{const cards=[...document.querySelector(".br-entry").children].map(x=>x.getBoundingClientRect());const table=document.querySelector(".br-workspace .table-scroll");return cards.every(r=>Math.abs(r.top-cards[0].top)<2)&&table.scrollWidth<=table.clientWidth+2;}"""),f"desktop cards or table did not fit {rtl} {width}"
        assert not errors,errors
        page.close()
    browser.close()
print("Replacement bilingual browser fixture: zero and paid, invoice auto-fill/reset, serial/payment guard, Save, 5 widths and full-width rows PASS")
