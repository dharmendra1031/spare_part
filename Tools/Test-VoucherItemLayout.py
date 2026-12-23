# Browser layout fixture for the common voucher CSS. No database or production actions.
from pathlib import Path
from playwright.sync_api import sync_playwright
root=Path(__file__).resolve().parent.parent
css=(root/'wwwroot/css/site.css').read_text(encoding='utf-8')+(root/'wwwroot/css/voucher-item-grid.css').read_text(encoding='utf-8')
for path,entry in [('Views/Inventory/Create.cshtml','stock-input-row'),('Views/SalesQuotations/Edit.cshtml','purchase-entry'),('Views/Purchase/Edit.cshtml','purchase-entry')]:
    view=(root/path).read_text(encoding='utf-8')
    assert 'voucher-item-workspace' in view and 'voucher-product-grid' in view and entry in view,path
def fixture(mode,rtl):
    stock=mode.startswith('stock')
    taxes=mode=='sales-quote-vat'
    fid='stock-form' if stock else 'purchase-form' if mode=='purchase-quote' else 'quotation-form'
    grid='stock-entry-table stock-detail-grid' if stock else 'transaction-item-grid'
    row='stock-entry-line' if stock else 'transaction-item-row'
    head='stock-entry-head' if stock else 'transaction-item-head'
    entry='stock-input-row' if stock else 'purchase-entry'
    if mode=='stock-out': grid+=' stock-outbound'
    if mode=='stock-in': grid+=' stock-price-grid'
    if mode=='stock-adjustment': grid+=' stock-adjustment-grid'
    if taxes:grid+=' has-item-tax'
    cols=['#','Barcode / search','Code','Part No.','UOM','Qty','Cost price','Total cost','Remove'] if stock else ['#','Barcode / search','Code','Part No.','UOM','Qty','Rate','Discount','Total','Remove']
    if mode=='stock-out':cols=cols[:6]+['Remove']
    if mode=='stock-in':cols.insert(-1,'Sale price')
    if mode=='stock-adjustment':cols.insert(5,'Before');cols.insert(7,'After')
    if taxes:cols.insert(-2,'VAT')
    fields=['Type','Reason','Reference'] if stock else ['Customer / Supplier','Date','Valid until','Terms','Notes','Discount']
    header=''.join('<div class="field"><label>'+v+'</label><input value="Sample"></div>' for v in fields)
    cells=''.join('<span>'+v+'</span>' for v in cols)
    sample=''.join('<span>'+('Invoice Item' if i==3 else '1')+'</span>' for i in range(len(cols)))
    picker='<span>1</span><div class="item-picker"><input placeholder="Barcode / search"><button type="button">🔍</button></div>'+''.join('<span></span>' for _ in range(len(cols)-2))
    return f'''<!doctype html><html dir="{"rtl" if rtl else "ltr"}"><head><style>{css}</style></head><body><div class="app"><aside class="sidebar"><div class="brand">Retail</div></aside><div class="workspace"><header class="topbar">Workspace</header><main class="content"><div class="page-heading"><h1>{mode}</h1><button>History</button></div>
    <form id="{fid}" class="form-panel voucher-item-workspace"><div class="form-grid">{header}</div><div class="section-heading voucher-products-heading"><h2>Products</h2><button class="button secondary" type="button">+ New product (new tab)</button></div>
    <div class="{grid} voucher-product-grid"><div class="{row} {head}">{cells}</div><div id="rows"></div><div id="{entry}" class="{row}">{picker}</div></div>
    <div class="voucher-item-footer"><div class="voucher-footer-totals">Net: 0.000 KD</div><div class="form-actions"><button class="button primary" type="submit">Save</button><button type="button">Cancel</button></div></div></form></main></div></div></body></html>''',f'<div class="{row}">{sample}</div>'
with sync_playwright() as p:
    browser=p.chromium.launch(channel='msedge',headless=True)
    for width,height in [(1920,1080),(1366,768),(1008,561),(390,844)]:
        for mode in ['stock-in','stock-out','stock-adjustment','purchase-quote','sales-quote-vat']:
            for rtl in [False,True]:
                page=browser.new_page(viewport={'width':width,'height':height})
                html,sample=fixture(mode,rtl);page.set_content(html)
                grid=page.locator('.voucher-product-grid');entry=page.locator('#stock-input-row,#purchase-entry')
                assert entry.evaluate("el=>el.closest('.voucher-product-grid')!==null")
                assert grid.bounding_box()['y']<entry.bounding_box()['y']
                assert page.evaluate('document.documentElement.scrollWidth <= innerWidth+2'),(width,height,mode,rtl)
                page.locator('#rows').evaluate('(el,html)=>el.innerHTML=html.repeat(50)',sample)
                assert grid.evaluate('el=>el.scrollHeight>el.clientHeight'),(width,height,mode,rtl)
                grid.evaluate('el=>el.scrollTop=el.scrollHeight')
                if width>=901:
                    save=page.locator('.voucher-item-footer .primary').bounding_box()
                    assert save['y']+save['height']<=height+1,(width,height,mode,rtl,save)
                else:
                    page.locator('.voucher-item-footer .primary').scroll_into_view_if_needed()
                print('PASS',width,height,mode,'RTL' if rtl else 'LTR','inline row, internal item scroll and Save accessible')
                page.close()
    browser.close()
