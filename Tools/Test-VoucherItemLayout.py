# Browser layout fixture for the common voucher CSS. No database or production actions.
from pathlib import Path
import os
from playwright.sync_api import sync_playwright
root=Path(__file__).resolve().parent.parent
css=(root/'wwwroot/css/site.css').read_text(encoding='utf-8')+(root/'wwwroot/css/voucher-item-grid.css').read_text(encoding='utf-8')+(root/'wwwroot/css/direct-purchase-premium.css').read_text(encoding='utf-8')
for path,entry in [('Views/Inventory/Create.cshtml','stock-input-row'),('Views/SalesQuotations/Edit.cshtml','purchase-entry'),('Views/Purchase/Edit.cshtml','purchase-entry')]:
    view=(root/path).read_text(encoding='utf-8')
    if path=='Views/Purchase/Edit.cshtml':
        assert 'direct-purchase-premium' in view and 'direct-purchase-grid' in view and entry in view,path
    else:
        assert 'voucher-item-workspace' in view and 'voucher-product-grid' in view and entry in view,path
def fixture(mode,rtl):
    stock=mode.startswith('stock')
    premium=mode=='purchase-quote'
    taxes=mode=='sales-quote-vat'
    fid='stock-form' if stock else 'purchase-form' if mode=='purchase-quote' else 'quotation-form'
    grid='stock-entry-table stock-detail-grid' if stock else 'transaction-item-grid'
    row='stock-entry-line' if stock else 'transaction-item-row'
    head='stock-entry-head' if stock else 'transaction-item-head'
    entry='stock-input-row' if stock else 'purchase-entry'
    if mode=='stock-out': grid+=' stock-outbound'
    if mode=='stock-in': grid+=' stock-price-grid'
    if mode=='stock-adjustment': grid+=' stock-adjustment-grid'
    if taxes or premium:grid+=' has-item-tax'
    cols=['#','Barcode / search','Code','Part No.','UOM','Qty','Cost price','Total cost','Remove'] if stock else ['#','Barcode / search','Code','Part No.','UOM','Qty','Rate','Discount','Total','Remove']
    if premium: cols=['#','Barcode / search','Code','Part No.','UOM','Qty','Cost price','Sale price','Discount','VAT','Total cost','Total sale','Remove']
    if mode=='stock-out':cols=cols[:6]+['Remove']
    if mode=='stock-in':cols.insert(-1,'Sale price')
    if mode=='stock-adjustment':cols.insert(5,'Before');cols.insert(7,'After')
    if taxes:cols.insert(-2,'VAT')
    fields=['Store Code','Store Name','Type','Trans No.','Trans Date','Reason'] if stock else ['Customer / Supplier','Date','Valid until','Quotation discount','Notes','Terms and conditions']
    if premium: fields=['Store Code','Store Name','Supplier Code','Supplier Name','Mobile No.','Supplier Reference','Date','Valid until','Trans No.','Quotation Total','Payment Terms','Net Cost','Net Sale','Notes']
    header=''.join('<div class="field'+(' stock-store-name' if stock and v=='Store Name' else ' stock-note' if stock and v=='Reason' else '')+(' quotation-wide-field' if mode.startswith('sales-quote') and v in ('Notes','Terms and conditions') else ' direct-purchase-metric' if premium and v in ('Net Cost','Net Sale') else ' direct-purchase-notes' if premium and v=='Notes' else '')+'"><label>'+v+'</label>'+('<textarea>Sample</textarea>' if v in ('Notes','Terms and conditions') else '<input value="Sample">')+'</div>' for v in fields)
    headerclass=" stock-voucher-header" if stock else " direct-purchase-header" if premium else ""
    frame="direct-purchase-premium" if premium else "voucher-item-workspace"
    product_grid="direct-purchase-grid" if premium else "voucher-product-grid"
    bar="direct-purchase-products-heading" if premium else "voucher-products-heading"
    footer="direct-purchase-footer" if premium else "voucher-item-footer"
    workspace_class=' transaction-workspace' if mode.startswith('sales-quote') else ''
    cells=''.join('<span>'+v+'</span>' for v in cols)
    sample=''.join('<span>'+('Invoice Item' if i==3 else '1')+'</span>' for i in range(len(cols)))
    picker='<span>1</span><div class="item-picker"><input placeholder="Barcode / search"><button type="button">🔍</button></div>'+''.join('<span></span>' for _ in range(len(cols)-2))
    return f'''<!doctype html><html dir="{"rtl" if rtl else "ltr"}"><head><style>{css}</style></head><body><div class="app"><aside class="sidebar"><div class="brand">Retail</div></aside><div class="workspace"><header class="topbar">Workspace</header><main class="content"><div class="page-heading"><h1>{mode}</h1><button>History</button></div>
    <form id="{fid}" class="form-panel {frame}{workspace_class}"><div class="form-grid{headerclass}">{header}</div><div class="section-heading {bar}"><h2>Products</h2><button class="button secondary" type="button">+ New product (new tab)</button></div>
    <div class="{grid} {product_grid}"><div class="{row} {head}">{cells}</div><div id="rows"></div><div id="{entry}" class="{row}">{picker}</div></div>
    <div class="{footer}"><div class="{"direct-totals-footer" if premium else "voucher-footer-totals"}">Net: 0.000 KD</div><div class="form-actions"><button class="button primary" type="submit">Save</button>{"<button class=\"button secondary\" type=\"submit\" name=\"print\" value=\"true\">Save &amp; Print</button>" if premium else ""}<button type="button">Cancel</button></div></div></form></main></div></div></body></html>''',f'<div class="{row}">{sample}</div>'
with sync_playwright() as p:
    browser=p.chromium.launch(channel='msedge',headless=True)
    screenshots=Path(os.environ.get('RUNNER_TEMP',str(root)))/'quotation-layout'
    screenshots.mkdir(parents=True,exist_ok=True)
    for width,height in [(1920,1080),(1366,768),(1008,561),(390,844)]:
        for mode in ['stock-in','stock-out','stock-adjustment','purchase-quote','sales-quote','sales-quote-vat']:
            for rtl in [False,True]:
                page=browser.new_page(viewport={'width':width,'height':height})
                html,sample=fixture(mode,rtl);page.set_content(html)
                premium=mode=='purchase-quote'
                product_grid='.direct-purchase-grid' if premium else '.voucher-product-grid'
                frame='.direct-purchase-premium' if premium else '.voucher-item-workspace'
                bar='.direct-purchase-products-heading' if premium else '.voucher-products-heading'
                footer='.direct-purchase-footer' if premium else '.voucher-item-footer'
                grid=page.locator(product_grid);entry=page.locator('#stock-input-row,#purchase-entry')
                assert entry.evaluate("(el,sel)=>el.closest(sel)!==null",product_grid)
                assert grid.bounding_box()['y']<entry.bounding_box()['y']
                form=page.locator(frame).bounding_box()
                for selector in ['.form-grid',bar,product_grid,footer]:
                    box=page.locator(selector).bounding_box()
                    assert abs(box['width']-form['width'])<=3,(width,height,mode,rtl,selector,box,form)
                if mode.startswith("stock") and width>=901:
                    boxes=page.locator('.stock-voucher-header>.field').evaluate_all('els=>els.map(e=>({x:e.offsetLeft,y:e.offsetTop,w:e.offsetWidth}))')
                    assert boxes[1]['w']>boxes[0]['w'] and boxes[-1]['w']>boxes[1]['w'],(width,height,mode,rtl,boxes)
                if mode.startswith('sales-quote') and width>=901:
                    boxes=page.locator('.form-grid>.field').evaluate_all('els=>els.map(e=>({x:e.offsetLeft,y:e.offsetTop,w:e.offsetWidth}))')
                    assert len(set(v['y'] for v in boxes[:4]))==1,(width,height,mode,rtl,boxes)
                    assert len(set(v['x'] for v in boxes[:4]))==4
                    assert boxes[4]['y']==boxes[5]['y'] and boxes[4]['w']>boxes[0]['w']
                    if not rtl and mode=='sales-quote' and width in (1920,1008):page.screenshot(path=str(screenshots/f'sales-quotation-{width}.png'))
                assert page.evaluate('document.documentElement.scrollWidth <= innerWidth+2'),(width,height,mode,rtl)
                page.locator('#rows').evaluate('(el,html)=>el.innerHTML=html.repeat(50)',sample)
                assert grid.evaluate('el=>el.scrollHeight>el.clientHeight'),(width,height,mode,rtl)
                grid.evaluate('el=>el.scrollTop=el.scrollHeight')
                if width>=901:
                    save=page.locator(footer+' .primary').bounding_box()
                    assert save['y']+save['height']<=height+1,(width,height,mode,rtl,save)
                    if mode.startswith('sales-quote'):
                        assert page.locator('.content').evaluate('e=>e.scrollHeight <= e.clientHeight+2'),(width,height,mode,rtl,'outer scroll')
                else:
                    page.locator('.voucher-item-footer .primary').scroll_into_view_if_needed()
                print('PASS',width,height,mode,'RTL' if rtl else 'LTR','inline row, internal item scroll and Save accessible')
                page.close()
    browser.close()
