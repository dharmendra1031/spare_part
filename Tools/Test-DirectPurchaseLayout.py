# Render real stylesheet on the exact Direct Purchase layout contract, without live database data.
from pathlib import Path
from playwright.sync_api import sync_playwright
root=Path(__file__).resolve().parent.parent
css=(root/'wwwroot/css/site.css').read_text(encoding='utf-8')+'\n'+(root/'wwwroot/css/direct-purchase-premium.css').read_text(encoding='utf-8')
view=(root/'Views/Purchase/Edit.cshtml').read_text(encoding='utf-8')
for token in ('direct-purchase-premium','direct-purchase-header','direct-purchase-metric','direct-purchase-notes','direct-purchase-products-heading','direct-purchase-footer','purchase-lines','purchase-entry','data-direct-footer-cost','data-direct-footer-tax','data-direct-footer-total','data-direct-footer-sale'):
    assert token in view,token
def page(rtl,vat,rows,order=False):
    fields=['Store Code','Store Name','Supplier Code','Supplier Name','Mobile No.','Supplier Invoice No.','Date','Trans No. (preview)','Trans Date','Due date (optional)','Supplier Invoice Total incl. tax (KD)','Supplier Terms','Net Cost (KD)','Net Sale (KD)']
    if order: fields=['Store Code','Store Name','Supplier Code','Supplier Name','Mobile No.','Supplier Reference','PO Date','PO Number (preview)','Order Total (KD)','Payment Terms','Net Cost (KD)','Net Sale (KD)']
    metric_start=len(fields)-2
    field=''
    for i,name in enumerate(fields):
        metric=' direct-purchase-metric' if i>=metric_start else ''
        control='<select><option>Cash</option></select>' if i==metric_start-1 else ('<div class="direct-lookup-field"><input readonly value="1"><button type="button" class="button secondary">⌕</button></div>' if i in (0,2) else '<input value="0.000" readonly>' if i>=12 else '<input value="Sample">')
        field+=f'<div class="field{metric}"><label>{name}</label>{control}</div>'
    field+='<div class="field wide direct-purchase-notes"><label>Notes</label><textarea></textarea></div>'
    labels=['#','Barcode / search','Code','Part No.','Unit','Qty','Cost price (KD)','Sale price (KD)','Discount (KD)','VAT','Total cost (KD)','Total sale (KD)','']
    def cells(head=False,entry=False):
        a=[]
        for i,txt in enumerate(labels):
            cl=' class="item-tax-cell"' if i==9 else ''
            if head: a.append(f'<span{cl}>{txt}</span>')
            elif i==1: a.append('<div class="item-picker"><input placeholder="Barcode / search"><button class="button secondary" type="button">⌕</button></div>')
            else: a.append(f'<span{cl}>{"—" if entry else "5.000"}</span>')
        return ''.join(a)
    title='Purchase Order' if order else 'Direct Purchase'
    return f'''<!doctype html><html dir="{"rtl" if rtl else "ltr"}"><head><style>{css}</style></head><body>
     <div class="app"><aside class="sidebar"><div class="brand">Keifac Retail</div><a class="nav-link active">{title}</a></aside>
     <div class="workspace"><header class="topbar"><button class="menu-toggle">☰</button><span class="topbar-title">Workspace / {title}</span><span class="topbar-tag">MANAGE1</span></header>
     <main class="content" id="main-content"><div class="page-heading"><h1>{title}</h1><button class="button secondary">History</button></div>
     <form class="form-panel direct-purchase-premium" id="purchase-form"><div class="form-grid direct-purchase-header">{field}</div>
     <div class="section-heading direct-purchase-products-heading"><h2>Products</h2><button type="button" class="button secondary">+ New Product</button></div>
     <div class="transaction-item-grid direct-purchase-grid {"has-item-tax" if vat else ""}">
       <div class="transaction-item-row transaction-item-head">{cells(True)}</div><div id="purchase-lines">{''.join(f'<div class="transaction-item-row">{cells()}</div>' for _ in range(rows))}</div><div class="transaction-item-row" id="purchase-entry">{cells(entry=True)}</div>
     </div><div class="purchase-footer-shell direct-purchase-footer"><div class="direct-totals-footer">
       <span>Net Cost: <strong data-direct-footer-cost>0.000</strong> KD</span><span>VAT: <strong data-direct-footer-tax>0.000</strong> KD</span>
       <span>Supplier Invoice Total: <strong data-direct-footer-total>0.000</strong> KD</span><span>Net Sale: <strong data-direct-footer-sale>0.000</strong> KD</span></div>
       {"" if order else '<p class="direct-purchase-hint">Saving receives all items and posts the supplier invoice. Record payment separately.</p>'}
       <div class="form-actions"><button class="button primary" type="submit">{"Save draft" if order else "Save purchase"}</button><a class="button secondary">Cancel</a></div>
     </div></form></main><footer class="footer">© Copyright</footer></div></div></body></html>'''
with sync_playwright() as p:
    browser=p.chromium.launch(channel='msedge',headless=True)
    for w,h in [(1920,1080),(1366,768),(1008,561),(390,844),(360,640)]:
        for rtl in [False,True]:
            for vat in [False,True]:
                for order in [False,True]:
                    pg=browser.new_page(viewport={'width':w,'height':h})
                    pg.set_content(page(rtl,vat,24,order))
                    a=pg.evaluate("""() => {
                      const box=s=>document.querySelector(s).getBoundingClientRect();
                      const doc=document.documentElement,items=document.querySelector('.transaction-item-grid'),header=box('.direct-purchase-header'),heading=box('.direct-purchase-products-heading'),grid=box('.transaction-item-grid'),footer=box('.direct-purchase-footer'),save=box('.form-actions .primary');
                      return {pageWidth:doc.scrollWidth,pageHeight:doc.scrollHeight,headerEnd:header.bottom,headingStart:heading.top,headingEnd:heading.bottom,gridStart:grid.top,gridEnd:grid.bottom,footerStart:footer.top,footerEnd:footer.bottom,saveTop:save.top,saveBottom:save.bottom,gridScroll:items.scrollHeight>items.clientHeight,gridHeight:items.clientHeight};
                    }""")
                    assert a['pageWidth']<=w+2,(w,h,rtl,vat,a)
                    assert a['headerEnd']<=a['headingStart']+1 and a['headingEnd']<=a['gridStart']+1,(w,h,rtl,vat,a)
                    assert a['gridScroll'] and a['gridHeight']>=65,(w,h,rtl,vat,a)
                    if w>=901:
                        assert a['gridEnd']<=a['footerStart']+1 and a['pageHeight']<=h+1 and a['saveBottom']<=h and a['saveTop']>=0,(w,h,rtl,vat,a)
                    else:
                        pg.evaluate('window.scrollTo(0,document.documentElement.scrollHeight)')
                        pg.wait_for_function("document.querySelector('.transaction-item-grid').getBoundingClientRect().bottom <= document.querySelector('.direct-purchase-footer').getBoundingClientRect().top + 1")
                        pg.locator('#purchase-entry').scroll_into_view_if_needed()
                        box=pg.locator('.form-actions .primary').bounding_box()
                        assert box and box['y']>=0 and box['y']+box['height']<=h+1,(w,h,rtl,vat,box)
                    print(f'PASS {"PO" if order else "DP"} {w}x{h} {"RTL" if rtl else "LTR"} VAT={vat}: header aligned, item scroll, action accessible')
                    pg.close()
    browser.close()
