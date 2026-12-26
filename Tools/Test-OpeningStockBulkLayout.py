"""Responsive fixture for the actual shared CSS and bulk-grid JS (no DB or production browser)."""
from pathlib import Path
import os
from playwright.sync_api import sync_playwright
ROOT=Path(__file__).resolve().parents[1]
CSS=(ROOT/"wwwroot/css/site.css").read_text(encoding="utf-8")
JS=(ROOT/"wwwroot/js/fils.js").read_text(encoding="utf-8")+"\n"+(ROOT/"wwwroot/js/opening-stock-bulk.js").read_text(encoding="utf-8")
VIEW=(ROOT/"Views/Inventory/OpeningStockBulk.cshtml").read_text(encoding="utf-8")
assert 'data-opening-serial' in VIEW and 'opening-stock-bulk.css' not in VIEW
# The real Razor markup keeps the master reference separate from the entered value.
cost_markup=next(line for line in VIEW.splitlines() if '<input data-opening-cost ' in line)
assert 'value="@Number(entered?.UnitCost)"' in cost_markup
assert 'placeholder="@(row.MasterPurchasePrice?.ToString(' in cost_markup
assert '@if(Model.CanViewCost)' in cost_markup and 'row.PostedUnitCost' in cost_markup
read_query=(ROOT/"Data/OpeningStockBulkRead.cs").read_text(encoding="utf-8")
assert 'CASE WHEN {canViewCost}=1 AND p.PurchasePrice>0 THEN p.PurchasePrice ELSE NULL END) MasterPurchasePrice' in read_query
out=Path(os.environ.get("RUNNER_TEMP","/tmp"))/"opening-stock-layout"
out.mkdir(parents=True,exist_ok=True)

def fixture(mobile,rtl,can_cost):
    rows=[]
    for i in range(80):
        brand="Bosch" if i%2==0 else "Exide"
        part=f"{brand} S{i+4000} SLI Battery 12V 60Ah"
        serial=i+1
        posted=i==0
        status="posted" if posted else "new"
        qty='8.000' if posted else '<input data-opening-qty type="number" min="1" step="1">'
        master_cost="—" if i==2 else "12.500"
        cost=('7.000' if posted else f'<input data-opening-cost type="number" min="0" step="0.001" placeholder="{master_cost}">') if can_cost else ""
        selling='18.000' if posted else '<input data-opening-selling type="number" placeholder="18.000">'
        rows.append(f'<tr data-opening-row data-product-id="{serial}" data-brand="{brand}" data-status="{status}" data-search="BRC{serial} {brand} {part}" data-piece="true" data-selling="18" class="opening-{"locked" if posted else "editable"}"><td data-opening-serial class="opening-serial">{serial}</td><td>BRC{serial}</td><td>{brand}</td><td>{part}</td><td>PCS</td><td>{qty}</td>{f"<td>{cost}</td>" if can_cost else ""}<td>{selling}</td><td><span class="opening-{"posted" if posted else "new"}">{"Posted / Locked" if posted else "Eligible"}</span></td></tr>')
    return f"""<!doctype html><html dir="{'rtl' if rtl else 'ltr'}"><head><meta name="viewport" content="width=device-width,initial-scale=1"><style>{CSS}</style></head><body class="app-ready">
<div class="app"><aside id="sidebar" class="sidebar" {'hidden' if mobile else ''}><div class="brand"><strong>KEIFAC</strong></div><div class="nav-link">Opening Stock</div></aside>
<div class="workspace" id="workspace"><header class="topbar"><button class="menu-toggle">☰</button><div class="topbar-title">Workspace / Opening Stock</div><div class="topbar-account"><span>MANAGE1 Anwaar Babjee</span><button class="button secondary">Account &amp; settings</button><button class="button secondary">Sign out</button></div></header>
<main id="main-content" class="content"><div class="page-heading"><div><h1>Opening Stock</h1><p class="muted">Branch: Anwaar Babjee</p></div><div class="transaction-actions"><a class="button secondary">Voucher History</a><a class="button secondary">Opening Stock Value</a><a class="button secondary">Excel upload</a></div></div>
<form id="opening-bulk" class="form-panel opening-bulk" method="post" data-keyboard-native novalidate data-qty-error="Invalid quantity" data-price-error="Invalid price" data-qty-required="Qty required" data-empty-error="Enter quantity">
<div class="opening-bulk-tools"><div class="field"><label>Search</label><input id="opening-bulk-search" type="search" placeholder="Barcode, brand or part number"></div><div class="field"><label>Brand</label><select id="opening-bulk-brand"><option value="">All brands</option><option>Bosch</option><option>Exide</option></select></div><div class="field"><label>Status</label><select id="opening-bulk-status"><option value="">All</option><option value="new">Eligible</option><option value="posted">Posted</option></select></div><span class="muted"><span id="opening-bulk-count">80</span> items</span></div>
<p class="opening-bulk-hint muted">Enter quantities for eligible items only. Blank selling price keeps the current price. Posted items are locked. {'Grey cost is the master reference only; leaving cost blank posts unknown cost.' if can_cost else ''}</p>
<div class="table-scroll opening-bulk-table"><table class="data-table"><colgroup><col class="opening-col-serial"><col class="opening-col-barcode"><col class="opening-col-brand"><col class="opening-col-part"><col class="opening-col-unit"><col class="opening-col-number">{'<col class="opening-col-number">' if can_cost else ''}<col class="opening-col-number"><col class="opening-col-status"></colgroup>
<thead><tr><th>Sr. No.</th><th>Barcode</th><th>Brand</th><th>Part No.</th><th>Unit</th><th>Opening Qty</th>{'<th>Cost Price (KD)<small class="opening-price-hint">Grey = master</small></th>' if can_cost else ''}<th>Selling Price (KD)<small class="opening-price-hint">Grey = current</small></th><th>Status</th></tr></thead><tbody>{''.join(rows)}</tbody></table><p id="opening-bulk-empty" hidden>No records</p></div>
<div class="opening-bulk-footer"><div class="opening-bulk-total"><strong>New entries: <span id="opening-entered-count">0</span></strong><strong>Total Qty: <span id="opening-entered-qty">0</span></strong>{'<span>Known Total Cost (KD): <strong id="opening-entered-cost">0.000</strong></span><span>Unknown cost rows: <span id="opening-unknown-cost">0</span></span>' if can_cost else ''}</div><div class="opening-bulk-save"><div class="field"><label>Notes</label><input id="opening-note" name="Note" required value="Opening stock entry"></div><button type="submit" id="opening-bulk-save" class="button primary" disabled>Save</button></div></div><div id="opening-post-lines"></div><p id="opening-bulk-error" class="validation" hidden></p></form>
</main><footer class="footer">Copyright 2026 KEIFAC</footer></div></div><script>{JS}</script></body></html>"""

with sync_playwright() as p:
    browser=p.chromium.launch(channel="msedge" if os.name=="nt" else "chromium",headless=True)
    for width,height in [(1920,1080),(1366,768),(1008,561),(390,844)]:
        for rtl in [False,True]:
            for can_cost in [True,False]:
                page=browser.new_page(viewport={"width":width,"height":height})
                page.set_content(fixture(width<=896,rtl,can_cost))
                metrics=page.evaluate("""()=>{const b=s=>document.querySelector(s).getBoundingClientRect();const t=document.querySelector('.opening-bulk-table');return {bodyHeight:document.documentElement.scrollHeight,bodyWidth:document.documentElement.scrollWidth,saveBottom:b('#opening-bulk-save').bottom,saveTop:b('#opening-bulk-save').top,tableBottom:b('.opening-bulk-table').bottom,tableHeight:t.clientHeight,tableScroll:t.scrollHeight,footerTop:b('.opening-bulk-footer').top,searchTop:b('#opening-bulk-search').top,brandTop:b('#opening-bulk-brand').top,statusTop:b('#opening-bulk-status').top}}""")
                label=f"{width}x{height}-{'rtl' if rtl else 'ltr'}-{'cost' if can_cost else 'no-cost'}"
                assert metrics["bodyHeight"]<=height+1 and metrics["bodyWidth"]<=width+1,(label,metrics)
                assert 0<=metrics["saveTop"]<metrics["saveBottom"]<=height+1,(label,metrics)
                assert metrics["tableHeight"]>45 and metrics["tableScroll"]>metrics["tableHeight"],(label,metrics)
                assert metrics["tableBottom"]<=metrics["footerTop"]+1,(label,metrics)
                if width>896:
                    assert abs(metrics["searchTop"]-metrics["brandTop"])<=1 and abs(metrics["brandTop"]-metrics["statusTop"])<=1,(label,metrics)
                if can_cost:
                    ref_cost=page.locator('[data-product-id="2"] [data-opening-cost]')
                    assert ref_cost.get_attribute("placeholder")=="12.500"
                    assert ref_cost.input_value()==""
                    assert page.locator('[data-product-id="3"] [data-opening-cost]').get_attribute("placeholder")=="—"
                    assert page.locator("#opening-entered-count").inner_text()=="0"
                    assert page.locator("#opening-bulk-save").is_disabled()
                else:
                    assert page.locator("[data-opening-cost]").count()==0
                    assert "12.500" not in page.content()
                page.locator('[data-product-id="2"] [data-opening-qty]').fill("2")
                if can_cost:
                    assert page.locator("#opening-unknown-cost").inner_text()=="1"
                    assert page.locator("#opening-entered-cost").inner_text()=="0.000"
                    # Actual JS submit handler must not post the placeholder as a cost.
                    page.evaluate("""()=>{const f=document.querySelector('#opening-bulk');f.addEventListener('submit',e=>e.preventDefault(),{once:true});f.requestSubmit();}""")
                    assert page.locator('#opening-post-lines input[name="Lines[0].Quantity"]').input_value()=="2.000"
                    assert page.locator('#opening-post-lines input[name="Lines[0].UnitCost"]').count()==0
                    ref_cost.fill("7.250")
                    assert page.locator("#opening-unknown-cost").inner_text()=="0"
                    assert page.locator("#opening-entered-cost").inner_text()=="14.500"
                    ref_cost.fill("")
                    assert page.locator("#opening-unknown-cost").inner_text()=="1"
                page.select_option("#opening-bulk-brand","Bosch")
                assert page.locator("#opening-bulk-count").inner_text()=="40"
                assert page.locator('tr[data-opening-row]:visible [data-opening-serial]').all_inner_texts()==[str(i) for i in range(1,41)]
                assert page.locator("#opening-entered-qty").inner_text()=="2.000"
                page.select_option("#opening-bulk-brand","")
                assert page.locator('[data-product-id="2"] [data-opening-qty]').input_value()=="2"
                assert page.locator('[data-product-id="1"] [data-opening-qty]').count()==0
                page.screenshot(path=str(out/(label+".png")))
                page.close()
                print("PASS",label,metrics)
    browser.close()
