# Browser fixture running production transfer JS and CSS, with no real inventory or DB.
from pathlib import Path
import json, re, os
from playwright.sync_api import sync_playwright
from InventoryPickerFixture import picker_dialog
root=Path(__file__).resolve().parent.parent
view=(root/'Views/Inventory/Transfer.cshtml').read_text(encoding='utf-8')
assert '<style>' not in view and 'damage-voucher.css' not in view
assert 'stock-voucher-header' in view and view.count('data-transfer-sale-total')==2 and view.count('data-transfer-total')==2
assert re.search(r'<tbody id="transfer-lines"></tbody>\s*<tbody class="voucher-entry-body"><tr id="transfer-entry"',view)
assert 'class="transfer-action-row" id="transfer-entry"' not in view
common=(root/'wwwroot/css/voucher-item-grid.css').read_text(encoding='utf-8')
css=(root/'wwwroot/css/site.css').read_text(encoding='utf-8')+common
js='\n'.join((root/'wwwroot/js'/file).read_text(encoding='utf-8') for file in ['fils.js','inventory-item-picker.js','stock-transfer.js'])
out=Path(os.environ.get('RUNNER_TEMP','.'))/'transfer-layout'
out.mkdir(exist_ok=True)
def fixture(cost,damage=False,rtl=False):
    items=[dict(id=1,code='1',barcode='111111',brand='AcDelco',partNumber='55D23L',unit='PCS',balance='2.000',costValue='39.000' if cost else None,sellingPrice='30.000'),
           dict(id=2,code='2',barcode='222222',brand='GALES',partNumber='200AH',unit='PCS',balance='0.000',costValue=None,sellingPrice='60.000')]
    costhead='<th>Cost price (KD)</th>' if cost else ''
    totalhead='<th>Total cost (KD)</th>' if cost else ''
    costfooter='<span>Total cost: <strong data-transfer-total>0.000</strong> KD</span>' if cost else ''
    destination='' if damage else '<input id="transfer-destination" type="hidden" value="2">'
    destination_fields='' if damage else '<div class="field"><label>To Store Code *</label><div class="item-picker direct-lookup-field"><input readonly id="transfer-to-code" value="2"><button class="button secondary" type="button" id="transfer-store-open">⌕</button></div></div><div class="field stock-store-name"><label>To Store Name</label><input id="transfer-to-name" readonly value="Bait Batariyat"></div>'
    reference_fields='<div class="field"><label>Reference No.</label><input name="ReferenceNumber" value="DMG-REF-01"></div><div class="field"><label>Reference Date</label><input name="ReferenceDate" type="date" value="2026-12-22"></div><div class="field"><label>Invoice Type (reference)</label><select name="ReferenceInvoiceType"><option value="Credit">Credit</option></select></div>' if damage else ''
    header_totals=(('<div class="field"><label>Net Cost (KD)</label><input id="damage-net-cost" data-transfer-total readonly value="0.000"></div>' if cost else '')+'<div class="field"><label>Sale Amount (KD)</label><input id="damage-sale-amount" data-transfer-sale-total readonly value="0.000"></div>') if damage else ''
    store_dialog='' if damage else '<dialog id="transfer-store-dialog" class="stock-product-dialog"><input id="transfer-store-query"><table><tr data-store-id="2" data-store-code="2" data-store-name="Bait Batariyat"><td>2</td></tr></table></dialog>'
    html=f'''<!doctype html><html dir="{"rtl" if rtl else "ltr"}"><head><meta name="viewport" content="width=device-width,initial-scale=1"><style>{css}</style></head><body><div class="app"><aside class="sidebar"><div class="brand">Keifac Retail</div></aside><div class="workspace"><header class="topbar"><span>Workspace</span></header><main class="content" id="main-content">
    <div class="page-heading"><h1>{"Damage Voucher" if damage else "Transfer Voucher"}</h1><a class="button secondary">History</a></div>
    <form class="form-panel voucher-item-workspace" id="transfer-voucher" data-damage="{str(damage).lower()}" data-products-url="/products" data-show-cost="{str(cost).lower()}" data-barcode="true" data-insufficient="Insufficient available stock. Review highlighted rows." data-short="Insufficient stock" data-out="Out of stock" data-empty="Add an item" data-limit="Maximum 100" data-error="Error" data-remove="Remove" data-unknown="Unknown">
    <p id="transfer-stock-warning" hidden></p><p id="transfer-error" hidden></p>{destination}
    <div class="form-grid stock-voucher-header">
    <div class="field"><label>Store Code</label><input readonly value="1"></div>
    <div class="field stock-store-name"><label>Store Name</label><input readonly value="Anwaar Babjee Auto Spare Parts"></div>
    {destination_fields}
    <div class="field"><label>Trans No. (preview)</label><input readonly value="{"DMG" if damage else "TRF"}-1-000001"></div>
    <div class="field"><label>Trans Date</label><input readonly value="2026-12-22" type="date"></div>
    {reference_fields}{header_totals}
    <div class="field transfer-note-field"><label>Reason / notes *</label><textarea name="Note" id="transfer-note" required>Stock transfer fixture</textarea></div></div>
    <div class="section-heading voucher-products-heading"><h2>Products</h2><button type="button" class="button secondary">+ New product (new tab)</button></div><div class="table-scroll transfer-grid-scroll voucher-product-grid"><table class="data-table transfer-grid"><thead><tr><th>#</th><th>Barcode / search</th><th>Brand</th><th>Part Number</th><th>Unit</th><th>Available Qty</th><th>Qty</th>{costhead}<th>Selling price (KD)</th>{totalhead}<th>Total selling (KD)</th><th>Remove</th></tr></thead><tbody id="transfer-lines"></tbody><tbody class="voucher-entry-body"><tr id="transfer-entry" class="voucher-inline-entry"><td><span id="transfer-entry-seq">1</span></td><td><div class="item-picker"><input id="transfer-scan" placeholder="Barcode / search"><button type="button" class="button" id="transfer-product-open">🔍</button></div></td><td colspan="{10 if cost else 8}"></td></tr></tbody></table></div>
    <div class="voucher-item-footer"><div class="voucher-footer-totals"><span>Items: <strong id="transfer-item-count">0</strong></span><span>Total Qty: <strong id="transfer-total-qty" data-mixed="Mixed units">0.000</strong></span>{costfooter}<span>Sale: <strong data-transfer-sale-total>0.000</strong> KD</span></div><div class="form-actions"><button class="button primary" type="submit" id="transfer-save">Save / Post</button><a class="button">Cancel</a></div></div></form>
    {store_dialog}
    {picker_dialog(cost)}
    <script type="application/json" id="transfer-initial">[]</script></main></div></div></body></html>'''
    return html,items
with sync_playwright() as p:
 b=p.chromium.launch(channel='msedge',headless=True)
 for width,height in [(1920,1080),(1366,768),(1008,561),(390,844)]:
  for cost,damage,rtl in [(True,False,False),(False,False,False),(True,True,False),(False,True,False),(True,False,True),(True,True,True)]:
   page=b.new_page(viewport={'width':width,'height':height})
   html,items=fixture(cost,damage,rtl)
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
   assert page.locator('[data-transfer-sale-total]').count()==(2 if damage else 1) and page.locator('#transfer-note').evaluate("e=>!!e.closest('.stock-voucher-header')")
   if not damage:
    box=page.locator('#transfer-to-code').bounding_box();button=page.locator('#transfer-store-open').bounding_box()
    assert abs(box['height']-button['height'])<=2,(width,height,box,button)
   assert page.locator('.transfer-grid th').first.evaluate("e=>getComputedStyle(e).backgroundColor")=='rgb(234, 240, 246)'
   if width>=901:assert page.locator('#transfer-save').bounding_box()['y']+page.locator('#transfer-save').bounding_box()['height']<=height+1,(width,height,damage,rtl)
   else:page.locator('#transfer-save').scroll_into_view_if_needed()
   page.locator('#transfer-product-open').click()
   page.locator('[data-picker-results] tr').nth(1).wait_for()
   assert page.locator('[data-picker-results] tr').count()==2
   assert page.locator('[data-picker-results] button').count()==2
   assert page.locator('[data-picker-results] tr').nth(1).locator('button').is_disabled()
   assert page.locator('[data-picker-results] tr').first.locator('td').first.inner_text()=='1'
   assert page.locator('[data-picker-results] tr').first.locator('td').nth(3).inner_text()=='55D23L'
   if cost: assert page.locator('[data-picker-results] tr').first.locator('td').nth(5).inner_text()=='19.500'
   else: assert page.locator('[data-picker-results] tr').first.locator('td').count()==7
   assert page.locator('[data-picker-results] tr').nth(1).get_attribute('aria-disabled')=='true'
   disabled_row=page.locator('[data-picker-results] tr').nth(1).bounding_box()
   assert disabled_row and disabled_row['width']>0 and disabled_row['height']>0
   page.locator('[data-picker-results] tr').nth(1).locator('td').first.click()
   assert page.locator('#transfer-lines tr').count()==0 and page.locator('#transaction-product-dialog').is_visible()
   if width==1366 and cost and not rtl:page.screenshot(path=str(out/('damage_search_admin.png' if damage else 'transfer_search_admin.png')))
   page.locator('[data-picker-results] tr').first.locator('button').press('Enter')
   assert page.locator('#transfer-lines tr').count()==1 and page.locator('#transfer-save').is_enabled()
   assert page.locator('#transfer-entry-seq').inner_text()=='2'
   assert page.locator('#transfer-item-count').inner_text()=='1' and page.locator('#transfer-total-qty').inner_text()=='1.000'
   assert page.locator('strong[data-transfer-sale-total]').inner_text()=='30.000'
   if cost:assert page.locator('strong[data-transfer-total]').inner_text()=='19.500'
   else:assert page.locator('[data-transfer-total]').count()==0 and '19.500' not in page.locator('#transfer-lines').inner_text()
   qty=page.locator('#transfer-lines input[type=number]')
   qty.fill('3')
   assert page.locator('#transfer-lines tr.transfer-insufficient').count()==1
   assert page.locator('#transfer-stock-warning').is_visible() and page.locator('#transfer-save').is_disabled()
   assert page.locator('strong[data-transfer-sale-total]').inner_text()=='90.000'
   if cost:assert page.locator('strong[data-transfer-total]').inner_text()=='Unknown'
   if width==1366 and cost and not rtl:page.screenshot(path=str(out/('damage_insufficient_admin.png' if damage else 'transfer_insufficient_admin.png')))
   qty.fill('2')
   assert page.locator('#transfer-save').is_enabled()
   scan=page.locator('#transfer-scan');scan.fill('222222');scan.press('Enter')
   page.locator('#transaction-product-dialog').wait_for(state='visible')
   assert page.locator('#transfer-lines tr').count()==1
   page.locator('#transaction-product-dialog [data-picker-close]').first.click()
   assert page.evaluate("document.documentElement.scrollWidth<=innerWidth+1")
   assert 90<scan.bounding_box()['width']<300
   assert page.locator('strong[data-transfer-sale-total]').inner_text()=='60.000'
   if damage:
    assert page.locator('#damage-sale-amount').input_value()=='60.000'
    if cost: assert page.locator('#damage-net-cost').input_value()=='39.000'
    else: assert page.locator('#damage-net-cost').count()==0
    assert page.locator('#transfer-destination').count()==0
    assert page.locator('[name=ReferenceNumber]').input_value()=='DMG-REF-01'
    assert page.locator('[name=ReferenceDate]').input_value()=='2026-12-22'
    assert page.locator('[name=ReferenceInvoiceType]').input_value()=='Credit'
    assert page.locator('strong[data-transfer-sale-total]').inner_text()=='60.000'
    if cost: assert page.locator('strong[data-transfer-total]').inner_text()=='39.000'
   print('PASS','Damage' if damage else 'Transfer',width,height,'Admin/Manager' if cost else 'normal user','row click, zero-stock block, totals, red warning, scan guard, no page horizontal overflow')
   page.close()
 b.close()
