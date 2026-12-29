# Read-only fixture routes exercise the shared source dialog and the common purchase frame.
from pathlib import Path
from urllib.parse import urlsplit, parse_qs
from playwright.sync_api import sync_playwright
import os
root=Path(__file__).resolve().parent.parent
css='\n'.join((root/'wwwroot/css'/x).read_text(encoding='utf-8') for x in ('site.css','direct-purchase-premium.css'))
js=(root/'wwwroot/js/direct-purchase-lookup.js').read_text(encoding='utf-8')
for path,action in [('Views/Purchase/Receive.cshtml','Receive'),('Views/PurchaseBilling/Pay.cshtml','Pay')]:
    view=(root/path).read_text(encoding='utf-8')
    for term in ('direct-purchase-premium','direct-purchase-header','_PurchaseEntryHeader','_PurchaseLookupDialog','direct-purchase-footer','data-save-print','_PurchaseEntryActions','disabled="@(!ready)"'):
        assert term in view,(path,term)

invoice_view=(root/'Views/PurchaseBilling/Invoice.cshtml').read_text(encoding='utf-8')
for term in ('direct-purchase-premium','_PurchaseEntryHeader','_PurchaseEntryActions','data-save-print','Url.Action("Receipts","Purchase",new{uninvoiced=true})'):
    assert term in invoice_view,term
assert '_PurchaseLookupDialog' not in invoice_view and 'EntrySourceTitle' not in invoice_view
sidebar=(root/'Views/Shared/_Sidebar.cshtml').read_text(encoding='utf-8')
assert 'UiText.Pick("Purchase Invoice",' not in sidebar
for label in ('Administration','Sales','Customer Accounts','Inventory','Purchase','Supplier Accounts','Cash Book','Expense Management','Reports'):
    assert f'UiText.Pick("{label}",' in sidebar,label
assert sidebar.count('data-report-workspace-link')==1
report_catalog=(root/'Data/ReportWorkspace.cs').read_text(encoding='utf-8')
assert 'CanAsync("Reports","Consolidated")' in report_catalog and '(!allScope || await access.IsAdminAsync())' in report_catalog
assert 'UiText.Pick("Purchase quotations",' not in sidebar and 'UiText.Pick("Supplier price comparison",' not in sidebar
assert 'New purchase invoice' not in (root/'Views/PurchaseBilling/Index.cshtml').read_text(encoding='utf-8')

def html(title,source,selected,rtl):
    disabled='' if selected else 'disabled'
    fields=''.join(f'<div class="field"><label>{label}</label><input readonly value="{value}"></div>' for label,value in [('Store Code','2'),('Store Name','Bait Batariyat'),('Supplier Code','7' if selected else ''),('Supplier Name','Supplier' if selected else ''),('Mobile No.','12345678' if selected else '')])
    source_input=f'<input id="entry-source" readonly value="{("DOC-17" if selected else "")}">'
    if title!='Purchase Invoice':
        source_input=f'<div class="item-picker direct-lookup-field">{source_input}<button type="button" class="button secondary" data-direct-lookup="source">⌕</button></div>'
    fields+=f'<div class="field"><label>{source}</label>{source_input}</div>'
    fields+=''.join(f'<div class="field"><label>{label}</label><input readonly value="{value}"></div>' for label,value in [('Trans No. (preview)','DOC-2-000001'),('Trans Date','28-12-2026'),('Reference',''),('Invoice total','28.000' if selected else '')])
    return f'''<!doctype html><html dir="{'rtl' if rtl else 'ltr'}"><head><meta name="viewport" content="width=device-width,initial-scale=1"><style>{css}</style></head><body><div class="app"><aside class="sidebar"><div class="brand">Keifac</div></aside><div class="workspace"><header class="topbar">Workspace / {title}</header><main class="content"><div class="page-heading"><h1>{title}</h1><a class="button secondary">History</a></div><form id="purchase-form" class="form-panel direct-purchase-premium"><div class="form-grid direct-purchase-header">{fields}</div><div class="section-heading direct-purchase-products-heading"><h2>Details</h2></div><div class="transaction-item-grid purchase-source-table"><table class="data-table"><thead><tr><th>Part No.</th><th>Qty</th><th>Amount</th></tr></thead><tbody><tr><td>{'N100' if selected else 'Select source'}</td><td>1</td><td>28.000</td></tr></tbody></table></div><div class="direct-purchase-footer"><div class="direct-totals-footer"><span>Total <strong>28.000</strong> KD</span></div><div class="form-actions"><button type="submit" class="button primary" {disabled}>Save</button><button name="print" value="true" type="submit" class="button secondary" {disabled}>Save &amp; Print</button><a class="button secondary" href=".">Cancel</a></div></div></form><dialog id="direct-lookup-dialog" class="stock-product-dialog" data-url="/entry" data-source-title="Select source" data-source-number="{source}" data-source-details="Amount" data-source-supplier="Supplier" data-loading="Loading" data-empty="No result" data-error="Error"><div class="stock-dialog-heading"><h2 id="direct-lookup-title"></h2><button data-direct-close type="button">×</button></div><div class="stock-dialog-search"><input data-direct-query type="search"><button data-direct-go type="button">Search</button></div><p data-direct-status hidden></p><div class="table-scroll stock-dialog-results"><table class="data-table"><thead><tr><th data-direct-code-head>Code</th><th data-direct-name-head>Name</th><th data-direct-mobile-head>Mobile</th><th data-direct-invoice-head hidden>Date</th><th data-direct-invoice-head data-direct-amount-head hidden>Total</th></tr></thead><tbody data-direct-results></tbody></table></div><button data-direct-prev type="button">Previous</button><span data-direct-page></span><button data-direct-next type="button">Next</button></dialog></main></div></div><script>{js}</script></body></html>'''

with sync_playwright() as p:
    chromium=os.environ.get('TEST_CHROMIUM')
    browser=p.chromium.launch(executable_path=chromium,headless=True,args=['--no-sandbox']) if chromium else p.chromium.launch(channel='msedge',headless=True)
    for title,source in [('Goods Receipt','Purchase Order No.'),('Purchase Invoice','Goods Receipt No.'),('Supplier Payment','Purchase Invoice No.')]:
        for w,h in [(1366,768),(1008,561),(390,844)]:
            for rtl in (False,True):
                page=browser.new_page(viewport={'width':w,'height':h})
                errors=[];req=[]
                page.on('pageerror',lambda e:errors.append(str(e)))
                def route(r):
                    q=parse_qs(urlsplit(r.request.url).query);req.append(q)
                    if urlsplit(r.request.url).path=='/grn':
                        r.fulfill(content_type='text/html',body='<a href="/entry?id=17">Create Invoice</a><a href="/posted?id=18">INV-18</a>')
                    elif q.get('lookup')==['true']:
                        r.fulfill(json={'items':[{'id':17,'code':'DOC-17','name':'Supplier','date':'28-12-2026','total':'28.000'}],'hasMore':False})
                    else:r.fulfill(content_type='text/html',body=html(title,source,q.get('id')==['17'],rtl))
                page.route('http://form.test/**',route)
                if title=='Purchase Invoice':
                    page.goto('http://form.test/grn')
                    assert page.get_by_role('link',name='Create Invoice').count()==1
                    page.get_by_role('link',name='Create Invoice').click()
                    page.wait_for_url('**/entry?id=17')
                    assert page.locator('[data-direct-lookup="source"]').count()==0
                    assert not any(x.get('lookup')==['true'] for x in req)
                else:
                    page.goto('http://form.test/entry')
                    assert page.get_by_role('button',name='Save',exact=True).is_disabled()
                    assert page.get_by_role('button',name='Save & Print').is_disabled()
                    page.locator('[data-direct-lookup="source"]').click()
                    page.locator('[data-direct-query]').fill('DOC-17');page.locator('[data-direct-query]').press('Enter')
                    page.wait_for_function("document.querySelector('[data-direct-results] button')!==null")
                    page.locator('[data-direct-results] button').click()
                    page.wait_for_url('**/entry?id=17')
                    assert any(x.get('q')==['DOC-17'] for x in req)
                assert page.locator('#entry-source').input_value()=='DOC-17'
                assert page.get_by_role('button',name='Save',exact=True).is_enabled()
                assert page.get_by_role('button',name='Save & Print').is_enabled()
                assert page.evaluate('document.documentElement.scrollWidth')<=w+2
                if w>=901:
                    box=page.locator('.direct-purchase-footer').bounding_box()
                    assert box and box['y']+box['height']<=h+1,(title,w,h,box)
                assert not errors,errors
                page.close()
    browser.close()
print('PASS 18 common purchase entry browser cases: GRN, invoice and payment; GRN/payment source search, locked invoice from pending receipt, responsive EN/RTL, same footer.')
