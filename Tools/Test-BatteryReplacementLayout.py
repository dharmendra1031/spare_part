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
INVOICE={"customerName":"Sample Customer","customerMobile":"12345678","purchaseDate":"2026-01-01","warrantyAsOf":"2027-01-01","lines":[{"productId":1,"text":"Amaron AM-60L","remaining":1,"rate":"28.750","requiresSerial":True,"units":[{"serial":"ORIG-001","expiry":"2027-01-01"}]}]}
def fixture(rtl=False):
    return f"""<!doctype html><html dir="{'rtl' if rtl else 'ltr'}"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1"><style>{css}@media(max-width:1199px){{.fixture-sidebar{{display:none}}}}</style></head><body><div class="app"><aside class="sidebar fixture-sidebar"><div class="brand">Keifac Automotive ERP</div><nav><div class="nav-link">Dashboard</div><div class="nav-link">Sales</div><div class="nav-link">Counter POS</div><div class="nav-link active">Battery Replacement</div><div class="nav-link">Old Battery Return</div><div class="nav-link">Inventory</div><div class="nav-link">Purchase</div><div class="nav-link">Reports</div></nav></aside><div class="workspace"><div class="topbar"><strong>Workspace / Battery Replacement</strong><span class="topbar-tag">Sample branch</span></div><main id="main-content" class="content"><header class="page-heading br-heading"><h1>Battery Replacement</h1><div class="transaction-actions"><button type="button" class="button secondary">Replacement History</button><button type="button" class="button secondary">Damaged Battery Stock</button></div></header><form class="form-panel transaction-workspace br-workspace" id="replacement-form" data-info-url="/invoice" data-products-url="/products" data-error="Invalid" data-stock-error="Insufficient stock" data-payment-error="Payment required" data-source-error="Clear items" data-invoice-error="Invoice error" data-under="Under warranty" data-expired="Expired" data-empty="Empty" data-invoice-rate="Invoice rate" data-sale-rate="Sale price" data-select-new="Search new battery (F2)" data-no-warranty="Not recorded" data-no-serial="No eligible battery" data-serial-error="New serial required" data-duplicate-serial="Duplicate serial" data-search-error="Search failed" data-search-empty="No results" data-searching="Searching" data-stock-label="Available" data-out-of-stock="Out of stock" data-add-label="Select" data-barcode-label="Barcode" data-oem-label="OEM" data-price-not-set="Price not set">
<div class="br-meta"><div><span>Replacement No.</span><strong>BR-2-000001</strong></div><div><span>Branch No.</span><strong>2</strong></div><div class="br-time"><span>Kuwait date / time</span><strong>29-12-2026 13:27</strong></div><div><span>Cashier</span><strong>Operator</strong></div><div><span>POS No.</span><strong>201</strong></div></div>
<div class="br-entry"><section class="br-customer"><h2 class="br-visually-hidden">Customer</h2><div class="br-grid"><div class="field"><label>Original Invoice (optional)</label><select id="br-invoice" name="InvoiceId"><option value="">Optional</option><option value="1">INV-2-000001</option><option value="2">INV-2-000002</option></select></div><div class="field"><label>Customer name (optional)</label><input id="br-customer"></div><div class="field"><label>Mobile no. (optional)</label><input id="br-mobile"></div><div class="field" id="br-purchase-wrap" hidden><label>Purchase date</label><input id="br-purchase-date" readonly></div></div></section>
<section class="br-search"><label for="br-query">New battery / barcode</label><div class="pos-catalog-toolbar br-search-bar"><input id="br-query" type="search" placeholder="Scan barcode or search Brand / Part No."><button class="button secondary" id="br-search" type="button">Search (F2)</button></div><dialog id="pos-product-search-dialog" class="pos-product-search-dialog" data-photo-label="Photo" data-part-label="Part No." data-brand-label="Brand" data-price-label="Sale Price" data-stock-label="Stock"><div class="pos-dialog-heading"><h2>Product Search</h2><button type="button" id="pos-close-product-search">Close</button></div><div class="pos-search-controls"><div class="pos-search-query"><label>Part or Brand</label><input id="pos-product-query" type="search"></div><div class="pos-search-filters pos-dialog-filters"><div class="field"><label>Brand</label><select id="pos-dialog-brand"><option value="">All brands</option><option value="1">Amaron</option><option value="2">Bosch</option></select></div><div class="field"><label>Category</label><select id="pos-dialog-category" disabled><option>Battery</option></select></div></div><label class="pos-compare-option"><input type="checkbox" id="pos-compare-mode" data-brand-label="Brand" data-part-label="Part No." data-price-label="Sale Price" data-qty-label="Available" data-table-title="Matching items" data-table-hint="Select part" data-items-label="items" data-chart-title="Sale comparison" data-chart-current-page="Page" data-chart-same-part="Same part" data-chart-low="Low" data-chart-high="High" data-chart-no-price="No price" data-chart-note="Current page">Compare brands</label></div><div class="pos-catalog-view-options"><button type="button" data-catalog-view="grid">Grid</button><button type="button" data-catalog-view="list">List</button></div><div class="pos-catalog-status" id="sale-catalog-status" hidden></div><div class="pos-catalog-grid" id="sale-catalog-grid"></div><div class="pos-catalog-pages"><button type="button" id="sale-catalog-first">First</button><button type="button" id="sale-catalog-prev">Prev</button><span id="sale-catalog-page"></span><button type="button" id="sale-catalog-next">Next</button><button type="button" id="sale-catalog-last">Last</button></div></dialog></section></div>
<section class="br-panel br-items"><div class="br-table-header"><h2>Replacement items <span class="pos-count" id="br-count"></span></h2></div><div class="table-scroll"><table class="data-table br-table"><thead><tr><th>New Battery / Serial</th><th>Old Battery / Serial</th><th>Reason</th><th>Qty</th><th>Extra Charge (KD)</th><th aria-label="Remove item">×</th></tr></thead><tbody id="br-lines"></tbody></table></div>
<template id="br-row"><tr><td class="br-product"><div class="br-product-caption"><strong data-new-label></strong><small data-stock class="br-available"></small><small data-new-rate class="muted" hidden></small></div><input data-field="NewSerial" placeholder="New serial (if tracked)"></td><td class="br-product"><select data-field="OldProductId"><option value="">Choose</option><option value="1">Amaron AM-60L</option></select><input data-field="OldSerial" placeholder="Old serial (if available)"><datalist></datalist><div class="br-product-caption"><small data-old-rate class="muted" hidden></small><small data-warranty></small></div></td><td><select data-field="Reason"><option value="">Choose reason</option><option value="1">Not working</option></select></td><td><input data-field="Quantity" type="number" value="1"></td><td><input data-field="Charge"></td><td><button class="button secondary" data-remove type="button">×</button></td></tr></template>
<div id="br-hidden-lines"></div><p id="br-error" hidden></p></section>
<aside class="br-panel br-summary"><h2>Summary</h2><div class="br-bottom"><div class="pos-summary"><div class="field pos-grand-total"><label for="br-total">Extra charge (KD)</label><input id="br-total" type="text" value="0.000" readonly dir="ltr"></div></div><fieldset id="br-payment-wrap" class="br-payment"><legend class="pos-payment-heading">Payment mode</legend><div class="pos-payment-options br-payment-options"><label class="button secondary pos-payment-choice br-payment-choice"><input type="radio" name="PaymentTypeId" value="1" data-code="CASH" disabled><span>Cash</span></label><label class="button secondary pos-payment-choice br-payment-choice"><input type="radio" name="PaymentTypeId" value="2" disabled><span>KNET</span></label><label class="button secondary pos-payment-choice br-payment-choice"><input type="radio" name="PaymentTypeId" value="3" disabled><span>WAMD</span></label><label class="button secondary pos-payment-choice br-payment-choice"><input type="radio" name="PaymentTypeId" value="4" disabled><span>LINK</span></label></div></fieldset><div class="field"><label>Remarks (optional)</label><input id="br-note"></div></div></aside>
<footer class="transaction-actions br-actions"><button id="save" class="button secondary br-save" type="submit">Save</button><button id="save-print" class="button primary br-save-print" type="submit">Save &amp; Print</button><a class="button secondary">Cancel</a></footer><script type="application/json" id="br-initial">[]</script></form></main></div></div></body></html>"""
def route(r,rtl):
    url=urlparse(r.request.url)
    if url.path=="/": r.fulfill(content_type="text/html",body=fixture(rtl));return
    if url.path=="/products":
        q=parse_qs(url.query).get("q",[""])[0].lower()
        brand=parse_qs(url.query).get("brandId",[""])[0]
        items=[x for x in PRODUCTS if (q in x["text"].lower() or q==x["barcode"]) and (not brand or str(x["brandId"])==brand)]
        data={"items":items,"page":1,"lastPage":1,"hasMore":False}
    else:
        data=INVOICE if parse_qs(url.query).get("id",["1"])[0]=="1" else {**INVOICE,"customerName":"Multiple Batteries","lines":INVOICE["lines"]+[{"productId":3,"text":"Amaron 60L","remaining":1,"requiresSerial":False,"units":[]}]}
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
        assert page.locator("#br-payment-wrap").is_visible()
        assert page.locator('input[name="PaymentTypeId"]:disabled').count()==4
        assert page.locator('input[name="PaymentTypeId"]:checked').count()==0
        assert page.locator("#br-purchase-wrap").is_hidden()
        page.select_option("#br-invoice","2")
        page.wait_for_function("document.getElementById('br-customer').value==='Multiple Batteries'")
        assert page.locator("#br-count").inner_text()=="1"
        assert field(page,"OldProductId").input_value()==""
        page.select_option("#br-invoice","1")
        page.wait_for_function("document.getElementById('br-customer').value==='Sample Customer'")
        assert field(page,"OldProductId").input_value()=="1"
        assert field(page,"OldSerial").input_value()=="ORIG-001"
        assert page.locator("[data-new-label]").inner_text()=="Search new battery (F2)"
        assert field(page,"NewSerial").is_disabled()
        assert page.locator("[data-old-rate]").inner_text()=="Invoice rate: 28.750 KD"
        assert page.locator("[data-new-rate]").is_hidden()
        page.locator("#save").click()
        assert page.evaluate("typeof window.saved==='undefined'")
        page.select_option("#br-invoice","")
        assert page.locator("#br-count").inner_text()=="0"
        assert page.locator("#br-customer").input_value()==""
        assert page.locator("#br-mobile").input_value()==""
        assert page.locator("#br-purchase-wrap").is_hidden()
        page.select_option("#br-invoice","1")
        page.wait_for_function("document.getElementById('br-customer').value==='Sample Customer'")
        assert field(page,"OldProductId").input_value()=="1"
        pick(page)
        assert page.locator("#br-count").inner_text()=="1"
        assert field(page,"NewSerial").is_enabled()
        assert page.locator("[data-new-rate]").inner_text()=="Sale price: 30.000 KD"
        assert page.locator("[data-old-rate]").inner_text()=="Invoice rate: 28.750 KD"
        assert page.locator("#br-total").input_value()=="0.000"
        assert field(page,"OldProductId").input_value()=="1"
        assert field(page,"OldSerial").input_value()=="ORIG-001"
        assert page.locator("[data-warranty]").inner_text()=="01-01-2027 · Under warranty"
        assert page.locator("#br-purchase-date").input_value() == "01-01-2026"
        if not rtl:
            out=Path(os.environ.get("RUNNER_TEMP","."))/"quotation-layout"
            out.mkdir(parents=True,exist_ok=True)
            page.screenshot(path=str(out/"battery-replacement-invoice-zero.png"),full_page=True)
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
        assert page.locator("#br-total").input_value()=="2.500"
        assert page.locator("#br-payment-wrap").is_visible()
        assert page.locator('input[name="PaymentTypeId"]:checked').input_value()=="1"
        assert page.locator('input[name="PaymentTypeId"]:disabled').count()==0
        page.locator(".br-payment-choice").filter(has_text="KNET").click()
        assert page.locator('input[name="PaymentTypeId"]:checked').input_value()=="2"
        field(page,"Charge").fill("3.500")
        assert page.locator('input[name="PaymentTypeId"]:checked').input_value()=="2"
        field(page,"Charge").fill("0.000")
        assert page.locator("#br-payment-wrap").is_visible()
        assert page.locator('input[name="PaymentTypeId"]:disabled').count()==4
        assert page.locator('input[name="PaymentTypeId"]:checked').count()==0
        field(page,"Charge").fill("2.500")
        assert page.locator('input[name="PaymentTypeId"]:checked').input_value()=="1"
        assert page.locator(".br-payment-choice").filter(has_text="Cash").evaluate("e=>getComputedStyle(e).backgroundColor")=="rgb(7, 94, 80)"
        assert page.locator("#save").evaluate("e=>getComputedStyle(e).backgroundColor")=="rgb(23, 76, 128)"
        assert page.locator("#save-print").evaluate("e=>getComputedStyle(e).backgroundColor")=="rgb(6, 82, 47)"
        field(page,"NewSerial").focus()
        assert field(page,"NewSerial").evaluate("e=>getComputedStyle(e).outlineOffset")=="-2px"
        for width,height in ((1366,768),(1366,600)):
            page.set_viewport_size({"width":width,"height":height})
            mismatches=page.evaluate("""()=>{const ref=document.createElement("form");
                ref.id="sales-form";ref.className="pos-simple-counter";
                ref.style.cssText="position:fixed;visibility:hidden;pointer-events:none";
                ref.innerHTML='<div class="field"><input id="ref-text"></div><div class="pos-catalog-toolbar"><input id="ref-search"><button class="button secondary" id="pos-open-product-search">Search</button></div><div class="stock-line"><button class="button secondary" data-sale-remove>×</button></div><div class="pos-cart-head">Qty</div><div class="pos-payment-options"><button class="button secondary pos-payment-choice" aria-pressed="true">Cash</button></div><footer class="transaction-actions"><button class="button secondary" id="sale-save">Save</button><button class="button primary" id="sale-save-print">Print</button></footer>';
                document.body.append(ref);
                const fields=["fontFamily","fontSize","minHeight","borderTopColor","borderTopLeftRadius","paddingTop","paddingLeft","color","backgroundColor"];
                const pairs=[["#ref-text",'[data-field="NewSerial"]',fields],
                    ["#ref-search","#br-query",fields],["#pos-open-product-search","#br-search",fields],
                    ["[data-sale-remove]","[data-remove]",["fontSize","minHeight","color","borderTopColor","backgroundColor"]],
                    [".pos-cart-head",".br-table th",["fontFamily","fontSize","fontWeight","color","backgroundColor"]],
                    ['.pos-payment-choice[aria-pressed="true"]','.br-payment-choice:has(input:checked)',["fontSize","color","backgroundColor","borderTopColor"]],
                    ["#sale-save","#save",["fontSize","color","backgroundColor","borderTopColor"]],
                    ["#sale-save-print","#save-print",["fontSize","color","backgroundColor","borderTopColor"]]];
                const bad=pairs.flatMap(([left,right,props])=>{const a=getComputedStyle(document.querySelector(left)),b=getComputedStyle(document.querySelector(right));return props.filter(p=>a[p]!==b[p]).map(p=>[left,right,p,a[p],b[p]])});
                ref.remove();return bad}""")
            assert not mismatches,mismatches
        page.set_viewport_size({"width":1366,"height":768})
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
            assert page.evaluate("""()=>{const f=document.querySelector("#replacement-form").getBoundingClientRect(),r=s=>document.querySelector(s).getBoundingClientRect();return [".br-meta",".br-entry",".br-items",".br-summary",".br-actions"].every(s=>r(s).left>=f.left-1&&r(s).right<=f.right+1)&&r(".br-meta").bottom<=r(".br-entry").top+1&&r(".br-entry").bottom<=r(".br-items").top+1&&Math.max(r(".br-items").bottom,r(".br-summary").bottom)<=r(".br-actions").top+1;}"""),f"layout overlap {rtl} {width}"
            assert page.locator("#br-total").evaluate("e=>e.readOnly && e.type==='text' && getComputedStyle(e).overflowY!=='scroll'")
            assert page.locator("#br-total").input_value()=="2.500"
            if width>=1366:
                assert page.evaluate("""()=>{const a=document.querySelector(".br-items").getBoundingClientRect(),b=document.querySelector(".br-summary").getBoundingClientRect(),f=document.querySelector(".br-actions").getBoundingClientRect();return Math.abs(a.top-b.top)<2&&b.bottom<=a.bottom+2&&(a.right<=b.left+1||b.right<=a.left+1)&&f.bottom<=innerHeight+1;}"""),f"desktop POS columns/footer {rtl} {width}"
                assert page.evaluate("""()=>{const table=document.querySelector(".br-workspace .table-scroll");return table.scrollWidth<=table.clientWidth+2;}"""),f"desktop table overflow {rtl} {width}"
            else:
                assert page.evaluate("""()=>document.querySelector(".br-items").getBoundingClientRect().bottom<=document.querySelector(".br-summary").getBoundingClientRect().top+1"""),f"mobile stack {rtl} {width}"
            if not rtl and width in (1920,1366,390):
                out=Path(os.environ.get("RUNNER_TEMP","."))/"quotation-layout"
                out.mkdir(parents=True,exist_ok=True)
                page.screenshot(path=str(out/f"battery-replacement-compact-{width}.png"),full_page=True)
        assert not errors,errors
        page.close()
    browser.close()
print("Replacement bilingual browser fixture: shared POS popup/list/compare, brand filter, search-to-row, invoice auto-fill, serial, stock, zero/paid, remove, 5 widths PASS")
