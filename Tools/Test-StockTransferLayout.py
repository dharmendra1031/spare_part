# Browser fixture running production transfer JS and CSS, with no real inventory or DB.
from pathlib import Path
import json, re, os
from playwright.sync_api import sync_playwright
root=Path(__file__).resolve().parent.parent
view=(root/'Views/Inventory/Transfer.cshtml').read_text(encoding='utf-8')
style=re.search(r'<style>(.*?)</style>',view,re.S).group(1).replace('@@media','@media')
assert re.search(r'<tbody id="transfer-lines"></tbody>\s*<tbody class="voucher-entry-body"><tr id="transfer-entry"',view)
assert 'class="transfer-action-row" id="transfer-entry"' not in view
common=(root/'wwwroot/css/voucher-item-grid.css').read_text(encoding='utf-8')
css=(root/'wwwroot/css/site.css').read_text(encoding='utf-8')+style+common
js=(root/'wwwroot/js/fils.js').read_text(encoding='utf-8')+'\n'+(root/'wwwroot/js/stock-transfer.js').read_text(encoding='utf-8')
out=Path(os.environ.get('RUNNER_TEMP','.'))/'transfer-layout'
out.mkdir(exist_ok=True)
def fixture(cost,damage=False):
    items=[dict(id=1,code='1',barcode='111111',brand='AcDelco',partNumber='55D23L',unit='PCS',balance='2.000',costValue='39.000' if cost else None,sellingPrice='30.000'),
           dict(id=2,code='2',barcode='222222',brand='GALES',partNumber='200AH',unit='PCS',balance='0.000',costValue=None,sellingPrice='60.000')]
    costhead='<th>Unit Cost</th>' if cost else ''
    totalhead='<th>Total Cost</th>' if cost else ''
    costfield='<div class="field"><label>Total Cost (KD)</label><input data-transfer-total readonly value="0.000"></div>' if cost else ''
    html=f'''<!doctype html><html><head><meta name="viewport" content="width=device-width,initial-scale=1"><style>{css}</style></head><body><div class="app"><aside class="sidebar"><div class="brand">Keifac Retail</div></aside><div class="workspace"><header class="topbar"><span>Workspace</span></header><main class="content" id="main-content">
    <div class="page-heading"><h1>Transfer Voucher</h1><a class="button secondary">Voucher history</a></div>
    <form class="form-panel transfer-voucher voucher-item-workspace" id="transfer-voucher" data-products-url="/products" data-show-cost="{str(cost).lower()}" data-barcode="true" data-insufficient="Insufficient available stock. Review highlighted rows." data-short="Insufficient stock" data-out="Out of stock" data-empty="Add an item" data-limit="Maximum 100" data-error="Error" data-none="No matching items" data-remove="Remove" data-unknown="Unknown">
    <p id="transfer-stock-warning" hidden></p><p id="transfer-error" hidden></p><input id="transfer-destination" type="hidden" value="2">
    <div class="form-grid direct-purchase-header transfer-header">
    <div class="field"><label>Year</label><input readonly value="2026"></div>
    <div class="field"><label>From Store Code</label><input readonly value="1"></div>
    <div class="field"><label>From Store Name</label><input readonly value="Anwaar Babjee Auto Spare Parts"></div>
    <div class="field"><label>To Store Code</label><div class="item-picker direct-lookup-field"><input readonly id="transfer-to-code" value="2"><button type="button" id="transfer-store-open">🔍</button></div></div>
    <div class="field"><label>To Store Name</label><input id="transfer-to-name" readonly value="Bait Batariyat"></div>
    <div class="field"><label>Transaction No. (preview)</label><input readonly value="TRF-1-000001"></div>
    <div class="field"><label>Transaction Date</label><input readonly value="2026-12-22" type="date"></div>
    <div class="field"><label>Status</label><input readonly value="New"></div>{costfield}
    <div class="field"><label>Total Selling (KD)</label><input data-transfer-sale-total readonly value="0.000"></div></div>
    <div class="section-heading voucher-products-heading"><h2>Products</h2><button type="button" class="button secondary">+ New product (new tab)</button></div><div class="table-scroll transfer-grid-scroll voucher-product-grid"><table class="data-table transfer-grid"><thead><tr><th>LN</th><th>Barcode</th><th>Brand</th><th>Part Number</th><th>UOM</th><th>Available</th><th>Qty</th>{costhead}<th>Unit Price</th>{totalhead}<th>Total Selling</th><th>Remove</th></tr></thead><tbody id="transfer-lines"></tbody><tbody class="voucher-entry-body"><tr id="transfer-entry" class="voucher-inline-entry"><td><span id="transfer-entry-seq">1</span></td><td><div class="item-picker"><input id="transfer-scan" placeholder="Barcode / search"><button type="button" class="button" id="transfer-product-open">🔍</button></div></td><td colspan="{10 if cost else 8}"></td></tr></tbody></table></div>
    <div class="field voucher-note"><label>Notes</label><textarea id="transfer-note" required>Stock transfer fixture</textarea></div>
    <div class="voucher-item-footer"><div class="voucher-footer-totals"><span>Sale: <strong data-transfer-sale-total>0.000</strong></span></div><div class="form-actions transfer-footer-actions"><button type="submit" id="transfer-save">Save / Post</button><a class="button">New</a><a class="button">History / Print</a></div></div></form>
    <dialog id="transfer-store-dialog" class="transfer-lookup"><input id="transfer-store-query"><table><tr data-store-id="2" data-store-code="2" data-store-name="Bait Batariyat"><td>2</td></tr></table></dialog>
    <dialog id="transfer-product-dialog" class="transfer-lookup stock-product-dialog"><div class="stock-dialog-heading"><h2>Select Item</h2><button type="button" data-transfer-close>×</button></div><div class="transfer-search-controls"><input id="transfer-product-query"><label for="transfer-brand">Brand</label><select id="transfer-brand"><option value="">All brands</option><option value="1">AcDelco</option></select><button type="button" id="transfer-search-button">Search</button></div><p id="transfer-search-status"></p><div class="table-scroll"><table class="data-table"><thead><tr><th>Barcode</th><th>Brand</th><th>Part Number</th><th>UOM</th><th>Available</th>{costhead}<th>Unit Selling (KD)</th></tr></thead><tbody id="transfer-results"></tbody></table></div><div class="pager"><button id="transfer-prev">Previous</button><span id="transfer-page">1</span><button id="transfer-next">Next</button><button type="button" data-transfer-close>Close</button></div></dialog>
    <script type="application/json" id="transfer-initial">[]</script></main></div></div></body></html>'''
    if damage:
        html=html.replace('Transfer Voucher','Damage Voucher').replace('class="form-panel transfer-voucher voucher-item-workspace"','class="form-panel transfer-voucher voucher-item-workspace damage-voucher" data-damage="true"').replace('<input id="transfer-destination" type="hidden" value="2">','')
        html=re.sub(r'<div class="field"><label>To Store Code.*?</div></div>','',html,flags=re.S)
        html=re.sub(r'<div class="field"><label>To Store Name.*?</div>','',html,flags=re.S)
        html=re.sub(r'<dialog id="transfer-store-dialog".*?</dialog>','',html,flags=re.S)
        html=html.replace('<div class="field"><label>Status','<div class="field"><label>Reference No.</label><input name="ReferenceNumber" value="DMG-REF-01"></div><div class="field"><label>Reference Date</label><input name="ReferenceDate" type="date" value="2026-12-22"></div><div class="field"><label>Invoice Type (reference)</label><select name="ReferenceInvoiceType"><option value="Credit">Credit</option></select></div><div class="field damage-description"><label>Description</label><input name="Note" required value="Broken packaging"></div><div class="field"><label>Status')
        html=html.replace('<div class="field"><label>Notes</label><textarea id="transfer-note" required>Stock transfer fixture</textarea></div>','<div class="damage-summary">Sale amount is a reference value only.</div>').replace('TRF-1-000001','DMG-1-000001')
        html=html.replace(common,(root/'wwwroot/css/damage-voucher.css').read_text(encoding='utf-8')+common)
    return html,items
with sync_playwright() as p:
 b=p.chromium.launch(channel='msedge',headless=True)
 for width,height in [(1920,1080),(1366,768),(1008,561)]:
  for cost,damage in [(True,False),(False,False),(True,True),(False,True)]:
   page=b.new_page(viewport={'width':width,'height':height})
   html,items=fixture(cost,damage)
   def route(r):
    if '/products' in r.request.url:
     from urllib.parse import urlparse,parse_qs
     params=parse_qs(urlparse(r.request.url).query)
     matching=items if not params.get('barcode') else [i for i in items if i['barcode']==params['barcode'][0]]
     r.fulfill(json={'items':matching,'hasMore':False})
    else:r.fulfill(body=html,content_type='text/html')
   page.route('http://transfer.fixture/**',route)
   page.goto('http://transfer.fixture/')
   page.add_script_tag(content=js)
   assert page.locator('#transfer-save').is_disabled()
   assert page.locator('#transfer-entry-seq').inner_text()=='1'
   grid=page.locator('.transfer-grid-scroll').bounding_box();entry=page.locator('#transfer-entry').bounding_box();head=page.locator('.transfer-grid th').nth(1).bounding_box();bar=page.locator('#transfer-entry td').nth(1).bounding_box()
   assert entry['y']>=grid['y'] and entry['y']+entry['height']<=grid['y']+grid['height']+1,(width,height,damage,grid,entry)
   assert abs(head['x']-bar['x'])<1 and abs(head['width']-bar['width'])<1
   assert page.locator('#transfer-entry').evaluate("el=>el.closest('.transfer-grid-scroll')!==null")
   assert page.locator('#transfer-save').bounding_box()['y']+page.locator('#transfer-save').bounding_box()['height']<=height+1,(width,height,damage)
   page.locator('#transfer-product-open').click()
   page.locator('#transfer-results tr').nth(1).wait_for()
   assert page.locator('#transfer-results tr').count()==2
   assert page.locator('#transfer-results button').count()==0
   assert page.locator('#transfer-results tr').nth(1).get_attribute('aria-disabled')=='true'
   disabled_row=page.locator('#transfer-results tr').nth(1).bounding_box()
   assert disabled_row and disabled_row['width']>0 and disabled_row['height']>0
   page.mouse.click(disabled_row['x']+disabled_row['width']/2,disabled_row['y']+disabled_row['height']/2)
   assert page.locator('#transfer-lines tr').count()==0 and page.locator('#transfer-product-dialog').is_visible()
   if width==1366 and cost:page.screenshot(path=str(out/('damage_search_admin.png' if damage else 'transfer_search_admin.png')))
   page.locator('#transfer-results tr').first.click()
   assert page.locator('#transfer-lines tr').count()==1 and page.locator('#transfer-save').is_enabled()
   assert page.locator('#transfer-entry-seq').inner_text()=='2'
   assert page.locator('input[data-transfer-sale-total]').input_value()=='30.000'
   if cost:assert page.locator('[data-transfer-total]').input_value()=='19.500'
   else:assert page.locator('[data-transfer-total]').count()==0 and '19.500' not in page.locator('#transfer-lines').inner_text()
   qty=page.locator('#transfer-lines input[type=number]')
   qty.fill('3')
   assert page.locator('#transfer-lines tr.transfer-insufficient').count()==1
   assert page.locator('#transfer-stock-warning').is_visible() and page.locator('#transfer-save').is_disabled()
   assert page.locator('input[data-transfer-sale-total]').input_value()=='90.000'
   if cost:assert page.locator('[data-transfer-total]').input_value()=='Unknown'
   if width==1366 and cost:page.screenshot(path=str(out/('damage_insufficient_admin.png' if damage else 'transfer_insufficient_admin.png')))
   qty.fill('2')
   assert page.locator('#transfer-save').is_enabled()
   scan=page.locator('#transfer-scan');scan.fill('222222');scan.press('Enter')
   page.locator('#transfer-product-dialog').wait_for(state='visible')
   assert page.locator('#transfer-lines tr').count()==1
   page.locator('#transfer-product-dialog [data-transfer-close]').first.click()
   assert page.evaluate("document.documentElement.scrollWidth<=innerWidth+1")
   assert 90<scan.bounding_box()['width']<300
   assert page.locator('strong[data-transfer-sale-total]').inner_text()=='60.000'
   if damage:
    assert page.locator('#transfer-destination').count()==0
    assert page.locator('[name=ReferenceNumber]').input_value()=='DMG-REF-01'
    assert page.locator('[name=ReferenceDate]').input_value()=='2026-12-22'
    assert page.locator('[name=ReferenceInvoiceType]').input_value()=='Credit'
    assert page.locator('input[data-transfer-sale-total]').input_value()=='60.000'
    if cost: assert page.locator('[data-transfer-total]').input_value()=='39.000'
   print('PASS','Damage' if damage else 'Transfer',width,height,'Admin/Manager' if cost else 'normal user','row click, zero-stock block, totals, red warning, scan guard, no page horizontal overflow')
   page.close()
 b.close()
