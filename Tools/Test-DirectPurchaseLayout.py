# Render real stylesheet on the exact Direct Purchase layout contract, without live database data.
from pathlib import Path
from playwright.sync_api import sync_playwright
root=Path(__file__).resolve().parent.parent
css=(root/'wwwroot/css/site.css').read_text(encoding='utf-8')+'\n'+(root/'wwwroot/css/direct-purchase-premium.css').read_text(encoding='utf-8')
view=(root/'Views/Purchase/Edit.cshtml').read_text(encoding='utf-8')
for token in ('direct-purchase-premium','direct-purchase-header','direct-purchase-metric','direct-purchase-notes','direct-purchase-products-heading','direct-purchase-footer','purchase-lines','purchase-entry','data-direct-footer-cost','data-direct-footer-tax','data-direct-footer-total','data-direct-footer-sale'):
    assert token in view,token
def page(rtl,vat,rows,order=False,saved=False):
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
    success='<div class="notice direct-purchase-saved" role="status"><span>Purchase saved: <strong>PUR-INV-1-000001</strong></span><a href="#details">View invoice</a><a href="#print">Print invoice</a></div>' if saved else ''
    print_button='' if order else '<button class="button secondary" type="submit" name="print" value="true">Save &amp; Print</button>'
    return f'''<!doctype html><html dir="{"rtl" if rtl else "ltr"}"><head><style>{css}</style></head><body>
     <div class="app"><aside class="sidebar"><div class="brand">Keifac Retail</div><a class="nav-link active">{title}</a></aside>
     <div class="workspace"><header class="topbar"><button class="menu-toggle">☰</button><span class="topbar-title">Workspace / {title}</span><span class="topbar-tag">MANAGE1</span></header>
     <main class="content" id="main-content"><div class="page-heading direct-purchase-page-heading"><h1>{title}</h1>{success}<button class="button secondary">History</button></div>
     <form class="form-panel direct-purchase-premium" id="purchase-form"><div class="form-grid direct-purchase-header">{field}</div>
     <div class="section-heading direct-purchase-products-heading"><h2>Products</h2><button type="button" class="button secondary">+ New Product</button></div>
     <div class="transaction-item-grid direct-purchase-grid {"has-item-tax" if vat else ""}">
       <div class="transaction-item-row transaction-item-head">{cells(True)}</div><div id="purchase-lines">{''.join(f'<div class="transaction-item-row">{cells()}</div>' for _ in range(rows))}</div><div class="transaction-item-row" id="purchase-entry">{cells(entry=True)}</div>
     </div><div class="purchase-footer-shell direct-purchase-footer"><div class="direct-totals-footer">
       <span>Net Cost: <strong data-direct-footer-cost>0.000</strong> KD</span><span>VAT: <strong data-direct-footer-tax>0.000</strong> KD</span>
       <span>Supplier Invoice Total: <strong data-direct-footer-total>0.000</strong> KD</span><span>Net Sale: <strong data-direct-footer-sale>0.000</strong> KD</span></div>
       {"" if order else '<p class="direct-purchase-hint">Saving receives all items and posts the supplier invoice. Record payment separately.</p>'}
       <div class="form-actions"><button class="button primary" type="submit">{"Save draft" if order else "Save"}</button>{print_button}<a class="button secondary">Cancel</a></div>
     </div></form></main><footer class="footer">© Copyright</footer></div></div></body></html>'''
with sync_playwright() as p:
    browser=p.chromium.launch(channel='msedge',headless=True)
    for w,h in [(1920,1080),(1366,768),(1008,561),(390,844),(360,640)]:
        for rtl in [False,True]:
            for vat in [False,True]:
                for order in [False,True]:
                    pg=browser.new_page(viewport={'width':w,'height':h})
                    pg.set_content(page(rtl,vat,24,order,saved=not order))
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
                    if not order:
                        b=pg.locator('button[name=print]').bounding_box()
                        assert b and b['width']>0 and b['x']>=0 and b['x']+b['width']<=w+1 and b['y']+b['height']<=h+1,(w,h,rtl,vat,b)
                    print(f'PASS {"PO" if order else "DP"} {w}x{h} {"RTL" if rtl else "LTR"} VAT={vat}: header aligned, item scroll, action accessible')
                    pg.close()
    # Exercise PRG and the real new-tab script. A synthetic PDF route stands in for
    # the separately tested RDLC renderer; no database writes occur in this fixture.
    assert 'id="direct-purchase-print-link"' in view and 'direct-purchase-preview' not in view
    assert 'name="print" value="true"' in view
    print_js=(root/'wwwroot/js/direct-purchase-print.js').read_text(encoding='utf-8')
    token='9ac7483e-8868-4ce3-b7cd-22f4f24ae76b'
    def print_page(saved=False,failed=False,auto=False):
        link=f'<a id="direct-purchase-print-link" data-print-token="{token}" data-auto-print="{str(auto).lower()}" href="/PurchaseBilling/Details/42?storeId=2&amp;pdf=true" target="_blank" rel="noopener">Print invoice</a>' if saved else ''
        error='<p id="validation">Save rejected</p>' if failed else ''
        entry_value='' if saved else 'SUP-REF'
        return f'<!doctype html><html><body>{link}{error}<form method="post" action="/Purchase/Direct" id="purchase-form" data-print-wait-url="/purchase-print-wait.html"><input type="hidden" name="Token" value="{token}"><input name="SupplierReference" value="{entry_value}" required><button type="submit">Save</button><button type="submit" name="print" value="true">Save &amp; Print</button></form><script>{print_js}</script></body></html>'
    ctx=browser.new_context()
    state={'fail':False,'auto':False,'posts':0}
    # Real loopback HTTP PRG: intercepted redirects can bypass Playwright's mock
    # route and never deliver the fresh GET. Exercise actual browser redirects.
    from http.server import BaseHTTPRequestHandler,ThreadingHTTPServer
    from threading import Thread
    class PrintFixture(BaseHTTPRequestHandler):
        def html(self,body):
            data=body.encode('utf-8')
            self.send_response(200);self.send_header('Content-Type','text/html; charset=utf-8')
            self.send_header('Content-Length',str(len(data)));self.end_headers();self.wfile.write(data)
        def do_GET(self):
            if self.path.startswith('/purchase-print-wait.html'):
                self.html((root/'wwwroot/purchase-print-wait.html').read_text(encoding='utf-8'))
            elif self.path.startswith('/PurchaseBilling/Details/42'):
                self.html('<h1>Exact posted purchase invoice 42</h1>')
            else:self.html(print_page(saved='saved=1' in self.path,auto=state['auto']))
        def do_POST(self):
            body=self.rfile.read(int(self.headers.get('Content-Length','0'))).decode('utf-8')
            state['posts']+=1
            if state['fail']:self.html(print_page(failed=True))
            else:
                state['auto']='print=true' in body
                self.send_response(303);self.send_header('Location','/Purchase/Direct?saved=1');self.send_header('Content-Length','0');self.end_headers()
        def log_message(self,*args):pass
    server=ThreadingHTTPServer(('127.0.0.1',0),PrintFixture)
    Thread(target=server.serve_forever,daemon=True).start()
    purchase_url=f'http://127.0.0.1:{server.server_port}/Purchase/Direct'
    pg=ctx.new_page();pg.goto(purchase_url)
    with pg.expect_popup() as popup_info:
        pg.get_by_role('button',name='Save & Print').click()
    pdf=popup_info.value
    pg.wait_for_url(lambda url: '/Purchase/Direct?saved=1' in url)
    assert pg.locator('#direct-purchase-print-link').get_attribute('data-auto-print')=='true'
    pdf.wait_for_url(lambda url: '/PurchaseBilling/Details/42' in url and 'pdf=true' in url)
    assert pg.locator('input[name=SupplierReference]').input_value()==''
    assert pg.locator('dialog').count()==0 and state['posts']==1
    assert pdf.get_by_role('heading',name='Exact posted purchase invoice 42').is_visible()
    pdf.close()
    pg.goto(purchase_url);state['fail']=True
    with pg.expect_popup() as rejected_info:
        pg.get_by_role('button',name='Save & Print').click()
    rejected=rejected_info.value
    for _ in range(60):
        if rejected.is_closed():break
        pg.wait_for_timeout(50)
    assert rejected.is_closed(),'Rejected save left its print tab open'
    assert pg.locator('#validation').is_visible()
    assert len(ctx.pages)==1 and state['posts']==2
    state['fail']=False;pg.goto(purchase_url)
    pg.get_by_role('button',name='Save',exact=True).click()
    pg.wait_for_url(lambda url: '/Purchase/Direct?saved=1' in url)
    assert len(ctx.pages)==1 and state['posts']==3 and pg.locator('input[name=SupplierReference]').input_value()==''
    print('PASS Direct Purchase print: exact invoice in new tab; fresh original entry; failed post closes blank tab; Save does not print')
    ctx.close()
    server.shutdown();server.server_close()
    browser.close()
