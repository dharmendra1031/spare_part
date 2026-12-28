# Exercise the real shared picker and supplier-stock JS in Edge, with fixture-only HTTP.
from pathlib import Path
from playwright.sync_api import sync_playwright
import json
root=Path(__file__).resolve().parent.parent
css=(root/'wwwroot/css/site.css').read_text(encoding='utf-8')+'\n'+(root/'wwwroot/css/direct-purchase-premium.css').read_text(encoding='utf-8')
scripts='\n'.join((root/'wwwroot/js'/p).read_text(encoding='utf-8') for p in ('direct-purchase-lookup.js','inventory-item-picker.js','supplier-stock-return.js'))
def field(label,control):return f'<div class="field"><label>{label}</label>{control}</div>'
header=''.join([
    field('Store Code','<input id="direct-store-code" readonly value="2">'),
    field('Store Name','<input id="direct-store-name" readonly value="Bait Batariyat">'),
    field('Supplier Code','<div class="item-picker direct-lookup-field"><input id="direct-supplier-code" readonly><button type="button" class="button secondary" data-direct-lookup="supplier">⌕</button></div>'),
    field('Supplier Name','<input id="direct-supplier-name" readonly>'),
    field('Mobile No.','<input id="direct-supplier-mobile" readonly>'),
    field('Trans No.','<input id="direct-transaction-number" readonly value="PUR-RET-2-000001">'),
    field('Invoice No.','<div class="item-picker direct-lookup-field"><input id="Reference" name="Reference" required data-enter-native><button type="button" class="button secondary" data-direct-lookup="invoice">⌕</button><button id="return-load" type="submit" class="button secondary">Load</button></div>'),
    field('Supplier Stock','<label class="return-stock-check"><input id="SupplierStock" name="SupplierStock" type="checkbox" value="true"> Invoice optional</label>'),
    field('Date','<input readonly value="27-12-2026">'),
    field('Trans Date','<input readonly value="27-12-2026">'),
    field('Net Cost (KD)','<input readonly data-return-net value="0.000">'),
    field('Net Sale (KD)','<input readonly data-return-sale value="0.000">'),
    '<div class="field wide direct-purchase-notes" data-stock-mode hidden><label>Reason *</label><textarea id="Note" name="Note"></textarea></div>'
])
supplier_dialog='''<dialog id="direct-lookup-dialog" class="stock-product-dialog" data-url="/Purchase/ReturnLookup" data-invoice-url="/PurchaseBilling/ReturnInvoiceLookup" data-invoice-title="Select invoice" data-invoice-number="Invoice No." data-invoice-reference="Supplier Invoice No." data-code-label="Code" data-name-label="Name" data-supplier-title="Supplier" data-store-title="Store" data-loading="Loading" data-empty="No result" data-error="Error">
<div class="stock-dialog-heading"><h2 id="direct-lookup-title"></h2><button data-direct-close type="button">×</button></div>
<div class="stock-dialog-search"><input data-direct-query><button data-direct-go type="button">Search</button></div>
<p data-direct-status hidden></p><div class="table-scroll stock-dialog-results"><table class="data-table"><thead><tr><th data-direct-code-head>Code</th><th data-direct-name-head>Name</th><th data-direct-mobile-head>Mobile</th><th data-direct-invoice-head hidden>Date</th><th data-direct-invoice-head hidden>Total</th></tr></thead><tbody data-direct-results></tbody></table></div>
<button data-direct-prev type="button">Previous</button><span data-direct-page></span><button data-direct-next type="button">Next</button></dialog>'''
item_dialog='''<dialog id="transaction-product-dialog" class="stock-product-dialog" data-picker-cost="true" data-picker-stock="true" data-picker-brand="true" data-out-of-stock="Out of stock" data-error="Error" data-empty="No products" data-loading="Loading">
<div class="stock-dialog-heading"><h2>Select product</h2><button type="button" data-picker-close>×</button></div>
<div class="stock-dialog-search"><input data-picker-query><select data-picker-brand-filter><option value="">All brands</option><option value="19">Amaron</option></select><button type="button" data-picker-go>Search</button></div>
<p data-picker-status hidden></p><div class="table-scroll stock-dialog-results"><table class="data-table"><thead><tr><th>#</th><th>Barcode</th><th>Brand</th><th>Part No</th><th>Unit</th><th>Cost</th><th>Stock</th><th>Sale</th></tr></thead><tbody data-picker-results></tbody></table></div>
<button data-picker-prev type="button">Previous</button><span data-picker-page></span><button data-picker-next type="button">Next</button></dialog>'''
labels=''.join(f'<span>{x}</span>' for x in ('#','Barcode','Brand','Part No','Unit','Stock Qty','Return Qty','Cost Price','Sale Price','Return total',''))
def page(rtl):return f'''<!doctype html><html dir="{'rtl' if rtl else 'ltr'}"><head><meta name="viewport" content="width=device-width,initial-scale=1"><style>{css}</style></head><body>
<div class="app"><aside class="sidebar"><div class="brand">Keifac Retail</div></aside><div class="workspace"><header class="topbar"><span>Workspace / Purchase Return</span></header>
<main class="content" id="main-content"><div class="page-heading"><h1>Purchase Return</h1><button class="button secondary">History</button></div>
<form id="purchase-form" class="form-panel direct-purchase-premium purchase-return-editor" method="post" data-product-url="/PurchaseBilling/SupplierStockProducts" data-barcode-enabled="true" data-missing-cost="Actual cost unavailable" data-scan-pending="Wait for barcode lookup" data-no-supplier="Select supplier first" data-duplicate="Product already added" data-invalid="Check quantities and available stock">
<input type="hidden" id="DirectStoreId" value="2"><input type="hidden" name="SupplierId" id="SupplierId">
<div class="form-grid direct-purchase-header">{header}</div>
<div class="section-heading direct-purchase-products-heading"><h2>Products</h2></div>
<div class="transaction-item-grid direct-purchase-grid purchase-return-grid supplier-return-grid"><div class="transaction-item-row transaction-item-head">{labels}</div><div id="supplier-return-lines"></div><div id="purchase-entry" class="transaction-item-row" data-stock-mode hidden><span data-entry-seq>1</span><div class="item-picker"><input id="supplier-return-search" data-entry-barcode type="text"><button id="supplier-return-add" data-entry-search type="button" class="button secondary">⌕</button></div>{"<span></span>"*9}</div><p id="return-invoice-hint">Select supplier and invoice.</p></div>
<div class="purchase-footer-shell direct-purchase-footer"><div class="direct-totals-footer"><span>Net Cost: <strong data-net>0.000</strong> KD</span><span>VAT: <strong data-tax>0.000</strong> KD</span><span>Supplier Credit: <strong data-total>0.000</strong> KD</span><span>Net Sale: <strong data-sale>0.000</strong> KD</span></div>
<input type="hidden" id="ConfirmedTotal" name="ConfirmedTotal" value="0.000"><p id="return-error" class="validation" hidden></p><div class="form-actions"><button id="return-save" class="button primary" data-return-save disabled>Save</button><button type="submit" name="print" value="true" data-return-save disabled>Save &amp; Print</button><button type="button" class="button secondary">Cancel</button></div></div></form>
{supplier_dialog}{item_dialog}</main></div></div><script>{scripts}
window.submissions=[];document.getElementById('purchase-form').addEventListener('submit',e=>{{e.preventDefault();window.submissions.push(Object.fromEntries(new FormData(e.target)));}});
</script></body></html>'''
with sync_playwright() as p:
    browser=p.chromium.launch(channel='msedge',headless=True)
    for w,h in [(1366,768),(1008,561),(390,844)]:
        for rtl in [False,True]:
            pg=browser.new_page(viewport={'width':w,'height':h})
            errors=[];requests=[]
            pg.on("pageerror",lambda e:errors.append(str(e)))
            def route(r):
                url=r.request.url
                if 'ReturnLookup?' in url:
                    r.fulfill(json={'items':[{'id':7,'code':'SUP-7','name':'Supplier Seven','mobile':'12345678'}],'hasMore':False})
                elif 'ReturnInvoiceLookup?' in url:
                    r.fulfill(json={'items':[{'id':9,'code':'PUR-INV-2-000003','name':'REF-3','date':'27-12-2026','total':'28.000'}],'hasMore':False})
                elif 'SupplierStockProducts?' in url:
                    requests.append(url)
                    good={'id':31,'barcode':'123','brand':'Amaron','name':'N100','unit':'PCS','unitCode':'1','cost':'28.000000000','tax':'0.000000000','stock':'2.000','sale':'35.000','source':None}
                    missing={**good,'id':32,'barcode':'456','name':'Unknown cost','cost':None}
                    r.fulfill(json={'items':[good] if 'exactBarcode=true' in url else [good,missing],'hasMore':False})
                else:r.fulfill(content_type='text/html',body=page(rtl))
            pg.route("http://return.test/**",route)
            pg.goto('http://return.test/')
            assert pg.locator('#Reference').evaluate('(x)=>x.required')
            assert pg.locator('#return-load').is_visible() and pg.locator('#return-save').is_visible() and pg.locator('#return-save').is_disabled()
            pg.locator('[data-direct-lookup="supplier"]').click()
            pg.locator('[data-direct-results] button').first.click()
            assert pg.locator('#SupplierId').input_value()=='7'
            pg.locator('[data-direct-lookup="invoice"]').click()
            pg.locator('[data-direct-results] button').first.click()
            assert pg.locator('#Reference').input_value()=='PUR-INV-2-000003'
            assert pg.evaluate('window.submissions[0].Reference')=='PUR-INV-2-000003'
            pg.locator('#SupplierStock').check()
            assert pg.locator('#return-save').is_enabled() and pg.locator('button[name=print]').is_enabled()
            pg.locator('#Reference').fill('')
            pg.locator('#Note').click() # apply reference change before loading stock
            assert not pg.locator('#Reference').evaluate('(x)=>x.required')
            pg.locator('#Note').fill('Warranty return')
            assert pg.locator('#purchase-entry [data-entry-barcode]').is_visible()
            assert pg.locator('#purchase-entry [data-entry-seq]').inner_text()=='1'
            pg.locator('#supplier-return-search').fill('123')
            pg.locator('#supplier-return-search').press('Enter')
            pg.wait_for_function("document.querySelector('#ConfirmedTotal').value==='28.000'")
            assert any('exactBarcode=true' in x for x in requests)
            pg.locator('[data-remove]').click()
            pg.locator('#supplier-return-add').click()
            pg.locator('[data-picker-brand-filter]').select_option('19')
            pg.locator('[data-picker-results] .stock-result-select').last.wait_for()
            assert pg.locator('[data-picker-results] .stock-result-select').last.is_disabled()
            pg.locator('[data-picker-results] .stock-result-select').first.click()
            assert any('brandId=19' in x and 'supplierId=7' in x for x in requests)
            assert pg.locator('#supplier-return-lines .transaction-item-row').count()==1
            assert pg.locator('#purchase-entry [data-entry-seq]').inner_text()=='2'
            assert pg.locator('#ConfirmedTotal').input_value()=='28.000'
            assert pg.locator('.direct-totals-footer [data-total]').inner_text()=='28.000'
            assert pg.locator('[data-qty]').get_attribute('max')=='2.000'
            pg.locator('[data-qty]').fill('3')
            assert pg.locator('#ConfirmedTotal').input_value()=='0.000'
            pg.locator('[data-qty]').fill('1')
            pg.locator('#return-save').click()
            assert pg.evaluate('window.submissions[1].ConfirmedTotal')=='28.000'
            assert pg.evaluate('window.submissions[1].SupplierStock')=='true'
            assert pg.evaluate('window.submissions[1].Reference')==''
            pg.locator('#SupplierStock').uncheck()
            assert pg.locator('#supplier-return-lines [data-row]').count()==0
            assert pg.locator('#Reference').evaluate('(x)=>x.required')
            assert pg.evaluate('document.documentElement.scrollWidth')<=w+2
            assert not errors,errors
            print(f'PASS supplier stock return {w}x{h} {"RTL" if rtl else "LTR"}: supplier popup, brand, optional invoice, inline row, precise 28 credit, stock limit, linked reset')
            pg.close()
    # Linked return uses a single form; paid transactions expose required refund inline.
    linked_js=(root/'wwwroot/js/purchase-return.js').read_text(encoding='utf-8')
    for paid in (0,56000):
        pg=browser.new_page(viewport={'width':1366,'height':768})
        paid_kd=f'{paid/1000:.3f}'
        pg.set_content(f"""<form id="linked-return-form" data-invoice-paid="{paid_kd}" data-invoice-total="56.000" data-invoice-returned="0.000" data-can-refund="true" data-invalid="Check quantities">
        <div data-return-line data-quantity="2.000" data-returned="0.000" data-net="56.000" data-tax="0.000" data-returned-net="0.000" data-returned-tax="0.000" data-sale="35.000">
        <input type="number" name="qty" min="0" max="2" step="1" value="0"><output></output></div>
        <input data-return-net><input data-return-sale><span data-return-footer-net></span><span data-return-tax></span><span data-return-footer-sale></span><span data-return-total></span>
        <input type="hidden" id="linked-return-total" name="ConfirmedTotal"><input type="hidden" id="linked-refund-amount" name="RefundAmount">
        <section id="linked-refund" hidden><input data-refund-due readonly><select id="RefundPaymentTypeId" name="RefundPaymentTypeId"><option value="">Select</option><option value="1">Cash</option></select>
        <input id="RefundReference" name="RefundReference"><label><input id="ConfirmRefund" name="Confirmed" type="checkbox" value="true">Actual refund received</label></section>
        <button id="linked-return-save" type="submit">Save return</button><p data-linked-return-error hidden></p></form>
        <script>{linked_js}
        window.submissions=[];document.getElementById('linked-return-form').addEventListener('submit',e=>{{e.preventDefault();window.submissions.push(Object.fromEntries(new FormData(e.target)));}});
        </script>""")
        pg.locator('input[name=qty]').fill('1')
        assert pg.locator('#linked-return-total').input_value()=='28.000'
        if not paid:
            assert not pg.locator('#linked-refund').is_visible()
            pg.locator('#linked-return-save').click()
            assert pg.evaluate('window.submissions[0].RefundAmount')=='0.000'
            assert not pg.evaluate("'Confirmed' in window.submissions[0]")
        else:
            assert pg.locator('#linked-refund').is_visible()
            assert pg.locator('#linked-refund-amount').input_value()=='28.000'
            pg.locator('#linked-return-save').click()
            assert pg.evaluate('window.submissions.length')==0
            pg.locator('#RefundPaymentTypeId').select_option('1')
            pg.locator('#RefundReference').fill('ACTUAL-28')
            pg.locator('#ConfirmRefund').check()
            pg.locator('input[name=qty]').fill('2')
            assert not pg.locator('#ConfirmRefund').is_checked()
            pg.locator('input[name=qty]').fill('1')
            pg.locator('#ConfirmRefund').check()
            pg.locator('#linked-return-save').click()
            assert pg.evaluate('window.submissions[0].RefundAmount')=='28.000'
            assert pg.evaluate('window.submissions[0].Confirmed')=='true'
        print(f'PASS linked purchase return single Save: {"paid with inline confirmed refund" if paid else "credit without review or refund"}')
        pg.close()
    browser.close()
