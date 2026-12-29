"""Bilingual browser fixture: POS-style search appends an editable replacement row."""
from pathlib import Path
from playwright.sync_api import sync_playwright
import os
import json
from urllib.parse import urlparse, parse_qs
root=Path(__file__).resolve().parent.parent
css=(root/'wwwroot/css/site.css').read_text(encoding='utf-8')+(root/'wwwroot/css/battery-counter.css').read_text(encoding='utf-8')+(root/'wwwroot/css/battery-replacement.css').read_text(encoding='utf-8')
scripts=[root/'wwwroot/js/fils.js',root/'wwwroot/lib/jquery/jquery.min.js',root/'wwwroot/lib/select2/select2.min.js',root/'wwwroot/js/pos-product-cards.js',root/'wwwroot/js/battery-replacement.js']
PRODUCTS=[{"id":2,"text":"Bosch S4-60L","partNumber":"S4-60L","brand":"Bosch","brandId":2,"available":2,"barcode":"123456","rate":"30.000","unit":"PCS"},{"id":3,"text":"Amaron 60L","partNumber":"60L","brand":"Amaron","brandId":1,"available":0,"barcode":"999999","rate":"25.000","unit":"PCS"},{"id":1,"text":"Amaron AM-60L","partNumber":"AM-60L","brand":"Amaron","brandId":1,"available":5,"barcode":"111111","rate":"35.000","unit":"PCS"}]
INVOICE={"customerName":"Sample Customer","customerMobile":"12345678","purchaseDate":"2026-01-01","lines":[{"productId":1,"text":"Amaron AM-60L","remaining":1,"requiresSerial":True,"units":[{"serial":"ORIG-001","expiry":"2027-01-01"}]}]}
def fixture(rtl=False):
    return f"""<!doctype html><html dir="{'rtl' if rtl else 'ltr'}"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1"><style>{css}</style></head><body><main class="content"><form class="form-panel transaction-workspace br-workspace" id="replacement-form" data-info-url="/invoice" data-products-url="/products" data-error="Invalid" data-stock-error="Insufficient stock" data-payment-error="Payment required" data-source-error="Clear items" data-invoice-error="Invoice error" data-under="Under warranty" data-expired="Expired" data-empty="Empty" data-no-warranty="Not recorded" data-no-serial="No eligible battery" data-serial-error="New serial required" data-duplicate-serial="Duplicate serial" data-search-error="Search failed" data-search-empty="No results" data-searching="Searching" data-stock-label="Available" data-out-of-stock="Out of stock" data-add-label="Select" data-barcode-label="Barcode" data-oem-label="OEM" data-price-not-set="Price not set">
<div class="br-meta"><div>Replacement No. <strong>BR-2-000001</strong></div><div>Branch <strong>2</strong></div><div>Cashier <strong>Operator</strong></div></div>
<section class="br-panel"><h2>Customer</h2><div class="br-grid"><div class="field"><label>Original Invoice</label><select id="br-invoice" name="InvoiceId"><option value="">Optional</option><option value="1">INV-2-000001</option></select></div><div class="field"><input id="br-customer"></div><div class="field"><input id="br-mobile"></div><div class="field" id="br-purchase-wrap" hidden><input id="br-purchase-date" readonly></div></div></section>
<section class="br-panel br-search"><h2>New Battery Search</h2><div class="br-search-bar"><input id="br-query" type="search"><button id="br-search" type="button">Search</button></div><dialog id="pos-product-search-dialog" class="pos-product-search-dialog" data-photo-label="Photo" data-part-label="Part No." data-brand-label="Brand" data-price-label="Sale Price" data-stock-label="Stock"><div class="pos-dialog-heading"><h2>Product Search</h2><button type="button" id="pos-close-product-search">Close</button></div><div class="pos-search-controls"><div class="pos-search-query"><label>Part or Brand</label><input id="pos-product-query" type="search"></div><div class="pos-search-filters pos-dialog-filters"><div class="field"><label>Brand</label><select id="pos-dialog-brand"><option value="">All brands</option><option value="1">Amaron</option><option value="2">Bosch</option></select></div><div class="field"><label>Category</label><select id="pos-dialog-category" disabled><option>Battery</option></select></div></div><label class="pos-compare-option"><input type="checkbox" id="pos-compare-mode" data-brand-label="Brand" data-part-label="Part No." data-price-label="Sale Price" data-qty-label="Available" data-table-title="Matching items" data-table-hint="Select part" data-items-label="items" data-chart-title="Sale comparison" data-chart-current-page="Page" data-chart-same-part="Same part" data-chart-low="Low" data-chart-high="High" data-chart-no-price="No price" data-chart-note="Current page">Compare brands</label></div><div class="pos-catalog-view-options"><button type="button" data-catalog-view="grid">Grid</button><button type="button" data-catalog-view="list">List</button></div><div class="pos-catalog-status" id="sale-catalog-status" hidden></div><div class="pos-catalog-grid" id="sale-catalog-grid"></div><div class="pos-catalog-pages"><button type="button" id="sale-catalog-first">First</button><button type="button" id="sale-catalog-prev">Prev</button><span id="sale-catalog-page"></span><button type="button" id="sale-catalog-next">Next</button><button type="button" id="sale-catalog-last">Last</button></div></dialog></section>
<section class="br-panel"><div class="br-table-header"><h2>Replacement items <span id="br-count"></span></h2></div><div class="table-scroll"><table class="data-table br-table"><thead><tr>{''.join('<th>Column</th>' for _ in range(8))}</tr></thead><tbody id="br-lines"></tbody></table></div>
<template id="br-row"><tr><td><strong data-new-label></strong><small data-stock class="br-available"></small></td><td><input data-field="NewSerial"></td><td><select data-field="OldProductId"><option value="">Choose</option><option value="1">Amaron AM-60L</option></select></td><td><input data-field="OldSerial"><datalist></datalist><small data-warranty></small></td><td><select data-field="Reason"><option value="">Choose reason</option><option value="1">Not working</option></select></td><td><input data-field="Quantity" type="number" value="1"></td><td><input data-field="Charge"></td><td><button data-remove type="button">Remove</button></td></tr></template>
<div id="br-hidden-lines"></div><div class="br-bottom"><input id="br-note"><div class="field" id="br-payment-wrap" hidden><select id="br-payment" name="PaymentTypeId"><option value="">Select</option><option value="1">Cash</option></select></div><div class="br-total"><span>Total</span><strong id="br-total">0.000</strong></div></div><p id="br-error" hidden></p></section>
<footer class="transaction-actions br-actions"><button id="save" type="submit">Save &amp; Print</button></footer><script type="application/json" id="br-initial">[]</script></form></main></body></html>"""
def route(r,rtl):
    url=urlparse(r.request.url)
    if url.path=="/": r.fulfill(content_type="text/html",body=fixture(rtl));return
    if url.path=="/products":
        q=parse_qs(url.query).get("q",[""])[0].lower()
        brand=parse_qs(url.query).get("brandId",[""])[0]
        items=[x for x in PRODUCTS if (q in x["text"].lower() or q==x["barcode"]) and (not brand or str(x["brandId"])==brand)]
        data={"items":items,"page":1,"lastPage":1,"hasMore":False}
    else: data=INVOICE
    r.fulfill(content_type="application/json",body=json.dumps(data))
def setup(page):
    page.goto("http://replacement.test/")
    for script in scripts: page.add_script_tag(path=str(script))
    page.evaluate("""()=>{document.querySelector('form').addEventListener('submit',e=>{if(e.defaultPrevented)return;e.preventDefault();window.saved=Object.fromEntries(new FormData(e.target));});}""")
def pick(page,q="123456"):
    page.locator("#br-query").fill(q)
    page.locator("#br-search").click()
    page.wait_for_function("document.querySelector('dialog').open && document.querySelectorAll('.pos-product-card,.pos-compare-pick').length>0")
    page.locator("#pos-product-query").press("Enter")
    page.wait_for_function("!document.querySelector('dialog').open")
def field(page,key,i=0):return page.locator('#br-lines [data-field="'+key+'"]').nth(i)
with sync_playwright() as p:
    executable=os.getenv("TEST_CHROMIUM")
    browser=p.chromium.launch(executable_path=executable,headless=True,args=["--no-sandbox"]) if executable else p.chromium.launch(channel="msedge",headless=True)
    for rtl in (False,True):
        page=browser.new_page(viewport={"width":1366,"height":768})
        errors=[]
        page.on("pageerror",lambda e:errors.append(str(e)))
        page.route("http://replacement.test/**",lambda r:route(r,rtl))
        setup(page)
        assert page.locator("#br-payment-wrap").is_hidden()
        assert page.locator("#br-purchase-wrap").is_hidden()
        page.select_option("#br-invoice","1")
        page.wait_for_function("document.getElementById('br-customer').value==='Sample Customer'")
        page.select_option("#br-invoice","")
        assert page.locator("#br-customer").input_value()==""
        assert page.locator("#br-mobile").input_value()==""
        assert page.locator("#br-purchase-wrap").is_hidden()
        page.select_option("#br-invoice","1")
        page.wait_for_function("document.getElementById('br-customer').value==='Sample Customer'")
        pick(page)
        assert field(page,"OldProductId").input_value()=="1"
        assert field(page,"OldSerial").input_value()=="ORIG-001"
        assert "2027-01-01" in page.locator("[data-warranty]").inner_text()
        field(page,"Reason").select_option("1")
        page.locator("#save").click()
        assert page.evaluate("typeof window.saved==='undefined'")
        assert page.locator("#br-error").text_content()=="New serial required"
        field(page,"NewSerial").fill("NEW-001")
        page.locator("#save").click()
        page.wait_for_function("window.saved?.['Lines[0].Charge']==='0.000'")
        assert page.evaluate("window.saved['Lines[0].OldProductId']")=="1"
        assert page.evaluate("window.saved.PaymentTypeId===undefined")
        setup(page)
        page.locator("#br-query").fill("60L")
        page.locator("#br-search").click()
        page.wait_for_function("document.querySelectorAll('.pos-product-card').length===3")
        assert page.locator(".pos-product-card[data-product-id='3']").is_disabled()
        if not rtl:
            out=Path(os.environ.get("RUNNER_TEMP","."))/"quotation-layout"
            out.mkdir(parents=True,exist_ok=True)
            page.locator("[data-catalog-view=list]").click()
            page.screenshot(path=str(out/"battery-replacement-shared-pos-popup.png"))
        page.select_option("#pos-dialog-brand","2")
        page.wait_for_function("document.querySelectorAll('.pos-product-card').length===1")
        page.locator("[data-catalog-view=list]").click()
        assert page.locator(".pos-compact-row").count()==1
        assert page.locator("#pos-dialog-category").is_disabled()
        page.locator("#pos-compare-mode").check()
        assert page.locator(".pos-compare-pick").count()==1
        page.locator(".pos-compare-pick").click()
        assert not page.locator("dialog").is_visible()
        field(page,"OldProductId").select_option("1")
        field(page,"Reason").select_option("1")
        field(page,"Charge").fill("2.500")
        assert page.locator("#br-total").inner_text()=="2.500"
        assert page.locator("#br-payment-wrap").is_visible()
        assert page.locator("#br-payment").input_value()==""
        page.locator("#save").click()
        assert page.evaluate("typeof window.saved==='undefined'")
        assert page.locator("#br-error").text_content()=="Payment required"
        page.select_option("#br-payment","1")
        pick(page)
        page.wait_for_function("document.querySelectorAll('#br-lines tr:not(.br-empty-row)').length===2")
        field(page,"OldProductId",1).select_option("1")
        field(page,"Reason",1).select_option("1")
        field(page,"Quantity",1).fill("2")
        page.locator("#save").click()
        assert page.locator("#br-error").text_content()=="Insufficient stock"
        field(page,"Quantity",1).fill("1")
        page.locator("[data-remove]").nth(1).click()
        assert page.locator("#br-count").inner_text()=="1"
        page.locator("#save").click()
        page.wait_for_function("window.saved?.['Lines[0].Charge']==='2.500'")
        assert page.evaluate("window.saved.PaymentTypeId")=="1"
        assert page.evaluate("window.saved['Lines[1].NewProductId']===undefined")
        for width,height in ((1920,1065),(1366,768),(1008,561),(390,844),(320,568)):
            page.set_viewport_size({"width":width,"height":height})
            assert page.evaluate("document.documentElement.scrollWidth<=innerWidth+2"),f"page overflow {rtl} {width}"
            assert page.locator("#save").is_visible()
            assert page.evaluate("""()=>{const form=document.querySelector("#replacement-form"), sections=[form.querySelector(".br-meta"),...form.querySelectorAll(":scope > .br-panel"),form.querySelector(".br-actions")];const rect=sections.map(x=>x.getBoundingClientRect());return rect.every((r,i)=>Math.abs(r.width-rect[0].width)<2&&Math.abs(r.x-rect[0].x)<2&&(i===0||r.top>=rect[i-1].bottom-1));}"""),f"outer grid rows collapsed {rtl} {width}"
            if width>=1366:
                assert page.evaluate("""()=>{const table=document.querySelector(".br-workspace .table-scroll");return table.scrollWidth<=table.clientWidth+2;}"""),f"desktop table overflow {rtl} {width}"
        assert not errors,errors
        page.close()
    browser.close()
print("Replacement bilingual browser fixture: shared POS popup/list/compare, brand filter, search-to-row, invoice auto-fill, serial, stock, zero/paid, remove, 5 widths PASS")
