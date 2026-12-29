# Chromium fixture: actual POS scripts, synthetic responses only; no real sale/printer/SQL.
from pathlib import Path
from urllib.parse import urlsplit, parse_qs
from playwright.sync_api import sync_playwright, expect
root=Path(__file__).resolve().parent.parent/'wwwroot'
def page_html(saved=0, branch='2', split=False, negative=False):
    previous=f'<a id="last-invoice" href="/Sales/Details/{saved}">Last invoice</a>' if saved else ''
    split_buttons='<button type="button" data-pay-method="1" data-cash-method="false">Card</button><button type="button" id="sale-split-choice">Split Payment</button>' if split else ''
    split_tender='<input name="Payments[1].PaymentTypeId" type="hidden" value="2"><input data-tender id="pay-1" name="Payments[1].Amount" type="hidden" value="0">' if split else ''
    split_modal='''<dialog id="sale-payment-dialog" data-split-title="Split Payment" data-split-min="Two methods required" data-split-total="Must equal total" data-invalid="Invalid">
      <h2 id="sale-payment-dialog-title"></h2><button type="button" id="sale-payment-close">Cancel</button>
      <span id="sale-modal-total"></span><div id="sale-cash-panel" hidden><input id="sale-cash-received"><span id="sale-cash-change"></span><button id="sale-cash-exact">Exact</button></div>
      <div id="sale-split-panel"><input id="sale-draft-0" data-split-draft type="number"><input id="sale-draft-1" data-split-draft type="number"><span id="sale-modal-paid"></span><span id="sale-modal-due"></span></div>
      <p id="sale-payment-message" hidden></p><button type="button" id="sale-payment-apply">Confirm payment</button>
    </dialog>''' if split else ''
    return f'''<!doctype html><html lang="en" dir="ltr"><head><meta charset="utf-8">
    <script src="/lib/jquery/jquery.min.js" defer></script><script src="/lib/select2/select2.min.js" defer></script>
    <script src="/js/selects.js" defer></script><script src="/js/pos-clock.js" defer></script>
    <script src="/js/fils.js" defer></script><script src="/js/pos-product-cards.js" defer></script><script src="/js/sales.js" defer></script><script src="/js/pos-invoice-history.js" defer></script><script src="/js/pos-save.js" defer></script>
    </head><body><header><button id="pos-find-invoice">Previous invoices</button></header>
    <main id="main-content"><form action="/Sales/Create" id="sales-form" method="post"
    data-counter-pos="true" data-saved-invoice-id="{saved or ''}" data-counter-ready="true" data-default-cash="true"
    data-credit="true" data-split="{str(split).lower()}" data-customer-required="Select a customer." data-pay-required="Choose payment." data-barcode-enabled="true" data-stock-check="{str(not negative).lower()}" data-stock-tracked="true" data-item-url="/Sales/Item"
    data-save-error="Unconfirmed" data-error="Invalid" data-stock-error="Insufficient stock" data-price-error="Set price" data-price-not-set="Price not set" data-available="Available" data-out-of-stock="Out of stock" data-negative-stock-label="Negative stock">
    <input type="hidden" name="Token" value="token-{saved}"><input type="hidden" name="__RequestVerificationToken" value="csrf-{saved}">
    <input type="hidden" id="terminal" name="TerminalId" value="2">
    <div class="pos-counter-meta" data-pos-utc-ms="1797894000000"><div><strong id="pos-current-invoice-number">INV-{saved+1:06d}</strong></div>
    <div><strong id="pos-branch-code">{branch}</strong></div><div><strong id="pos-terminal-code">201</strong></div>
    <div><time id="pos-kuwait-date"></time><time id="pos-kuwait-time"></time></div><div><strong>Cashier A</strong></div></div>
    {previous}<p id="sale-error" hidden></p><p id="sale-status"></p><span id="sale-count"></span>
    <section id="sale-catalog" data-url="/Sales/Catalog" data-loading="Loading" data-currency="KD" data-empty="No products" data-barcode-label="Barcode" data-add-label="Add" data-oem-label="OEM">
    <input id="sale-catalog-search" data-direct-search="yes" type="search"><button type="button" id="sale-catalog-retry">Search</button>
    <button type="button" id="pos-open-product-search">Products</button>
    <select id="pos-filter-brand" data-filter="brand"><option value="">All</option><option value="1">Brand</option></select>
    <dialog id="pos-product-search-dialog"><input id="pos-product-query" type="search">
    <select data-dialog-filter="brand"><option value="">All</option><option value="1">Brand</option></select>
    <button type="button" id="pos-close-product-search">Close</button><label><input type="checkbox" id="pos-compare-mode" data-brand-label="Brand" data-part-label="Part No." data-price-label="Sale Price (KD)" data-qty-label="Available Qty" data-table-title="Matching items" data-table-hint="Click a part number" data-items-label="items" data-chart-title="Sale price comparison" data-chart-current-page="Current search page" data-chart-same-part="Same part number" data-chart-low="Lowest price" data-chart-high="Highest price" data-chart-no-price="No selling prices" data-chart-note="Only prices on this page">Compare brands</label><div id="sale-catalog-grid"></div>
    <p id="sale-catalog-status"></p><span id="sale-catalog-page"></span><button type="button" id="sale-catalog-prev">Prev</button>
    <button type="button" id="sale-catalog-next">Next</button></dialog></section>
    <div id="counter-contact" data-url="/References/Search" data-reselect="Select a match" data-hint="Enter 8 digits" data-add="true" data-mobile="false" data-new="New customer" data-error="Check mobile">
      <select id="counter-sale-type" data-native-select data-enter-native data-contact-required="Name and eight-digit mobile required"><option value="cash" selected>Cash</option><option value="credit">Credit</option></select>
      <input type="hidden" name="CustomerId" id="CustomerId"><input type="tel" name="CounterMobile" id="pos-customer-mobile" maxlength="8"><input name="CounterName" id="pos-customer-name">
      <button type="button" id="counter-customer-clear" hidden>Clear</button><div id="counter-contact-status"></div><div id="counter-matches"></div>
    </div>
    <details id="pos-customer-account" hidden data-url="/Sales/PosCustomerAccount" data-ledger="/Sales/Ledger" data-accounts="/Sales/Accounts" data-history="/Sales/Index?workflow=customer" data-loading="Loading" data-error="Error"><summary>Previous balance <span id="pos-customer-outstanding"></span></summary><a data-customer-account-link="accounts">Customer Account</a><button type="button" id="pos-customer-account-retry" hidden>Retry</button></details>
    <div id="pos-historical-customer" hidden></div><div id="pos-historical-lines" hidden></div><div id="pos-historical-summary" hidden></div>
    <div id="sale-lines"></div>
    <template id="sale-template"><section data-sale-line>
    <input type="hidden" name="Lines[__index__].ProductId" value="0"><span data-product-name></span>
    <input name="Lines[__index__].Quantity" data-qty value="1"><input name="Lines[__index__].Rate" data-rate value="0">
    <span data-line-total></span><button type="button" data-qty-change="1">+</button><button type="button" data-sale-remove>Remove</button>
    </section></template>
    <div id="sale-payment-options"><button type="button" data-pay-method="0" data-cash-method="true">Cash</button>{split_buttons}</div>
    <input type="hidden" id="counter-credit-choice" name="CounterCreditChoice">
    <div id="counter-cash-field"><input id="counter-received" type="number"></div>
    <div id="sale-payment-details"><input name="Payments[0].PaymentTypeId" type="hidden" value="1"><input data-tender id="pay-0" name="Payments[0].Amount" type="hidden" value="0">
    <input id="cash-received-0" name="Payments[0].CashReceived" type="hidden" value="">{split_tender}</div>
    <input id="sale-total" name="ConfirmedTotal" value="0.000" readonly><p id="sale-paid"></p><p id="sale-due"></p>
    <button data-sale-submit type="submit" id="sale-save" disabled>Save</button><button data-sale-submit type="submit" id="sale-save-print" name="print" value="true" disabled>Save &amp; Print</button></form>{split_modal}
    <dialog id="pos-customer-popup" data-url="/Sales/PosCustomerPopup" data-loading="Loading customer records" data-error="Unable to load" data-receipt-url="/Sales/PosCustomerReceipt" data-return-url="/Sales/PartialReturn" data-account-title="Customer Account" data-return-title="Return" data-receipt-title="Receive payment" data-paid="Payment recorded" data-returned="Return recorded" data-unknown="Unknown payment result"><h2 id="pos-customer-popup-title"></h2><button type="button" id="pos-customer-popup-close">Close</button><p id="pos-customer-popup-status" hidden></p><div id="pos-customer-popup-body"></div><nav id="pos-customer-popup-tabs"><button data-pos-popup-tab="accounts">Outstanding</button><button data-pos-popup-tab="ledger">Ledger</button><button data-pos-popup-tab="history">Invoices</button></nav><button type="button" id="pos-customer-popup-retry" hidden>Retry</button></dialog>
    <dialog id="pos-invoice-dialog" data-search-url="/Sales/PreviousInvoices" data-detail-url="/Sales/PreviousInvoice">
    <button id="pos-invoice-close">Close</button><input id="pos-invoice-query"><input id="pos-invoice-name"><input id="pos-invoice-mobile"><input id="pos-invoice-part"><input id="pos-invoice-serial"><input id="pos-invoice-from" type="date"><input id="pos-invoice-to" type="date">
    <button id="pos-invoice-search">Search</button><p id="pos-invoice-message"></p><div id="pos-invoice-results"></div></dialog></main></body></html>'''
with sync_playwright() as p:
    b=p.chromium.launch(channel='msedge',headless=True)
    c=b.new_context()
    state={'receipts':[], 'returns':[], 'posts':[], 'prints':[], 'lookups':0, 'history':0,'historyFilters':[], 'success':0, 'fail':True, 'bad_refresh':False, 'catalog':[], 'negative':False}
    def route(r):
        u=urlsplit(r.request.url);q=parse_qs(u.query);path=u.path
        if path.startswith(('/js/','/lib/')):
            r.fulfill(status=200,content_type='application/javascript; charset=utf-8',body=(root/path.lstrip('/')).read_bytes());return
        if path=='/Sales/Catalog':
            term=q.get('q',[''])[0]
            state['catalog'].append(term)
            items=[{'id':1,'brand':'Bosch','partNumber':'55D23L','name':'55D23L','rate':'10.000','unit':'PCS','available':'0.000','barcode':'123','costPrice':'88.888'},
                   {'id':2,'brand':'Varta','partNumber':'55D23L','name':'55D23L','rate':'12.000','unit':'PCS','available':'7.000','barcode':'456','costPrice':'99.999'}]
            if state['negative']: items[0]['available']='-2.000'
            if term=='Varta': items=items[1:]
            if term=='Mixed': items[1]['partNumber']='80D26L'
            if term=='Liquid': items=[dict(items[1],unit='LTR',available='2.500')]
            if term=='NoPrice': items=[dict(items[0],rate='0.000')]
            r.fulfill(json={'page':1,'lastPage':1,'hasMore':False,'items':items});return
        if path=='/Sales/Item':
            state['lookups']+=1
            if q.get('id')==['2']:
                r.fulfill(json={'id':2,'rate':'12.000','available':'7','unit':'PCS','text':'55D23L (PCS)','brand':'Varta'});return
            r.fulfill(json={'id':1,'rate':'10.000','available':'-2.000' if state['negative'] else str(4-state['success']),'unit':'PCS','text':'55D23L (PCS)','brand':'Bosch'});return
        if path=='/References/Search':
            rows=[{'id':19,'text':'Ahmed 12345678','customerName':'Ahmed','customerMobile':'12345678'}] if q.get('q')==['12345678'] else []
            r.fulfill(json=rows);return
        if path=='/Sales/PosCustomerAccount':
            r.fulfill(json={'customerId':19,'outstanding':'10.000'});return
        if path=='/Sales/PosCustomerPopup':
            assert q.get('customerId')==['19']
            kind=q.get('kind',[''])[0];page=int(q.get('page',['1'])[0])
            r.fulfill(content_type='text/html; charset=utf-8',body=f'<section data-pos-customer-popup-content>{kind} page {page}<button type="button" data-pos-popup-page="{page+1}">Next</button><a href="/Sales/Details/99" data-pos-bind-invoice="99">INV-000099</a></section>');return
        if path=='/Sales/PosCustomerReceipt':
            if r.request.method=='POST':
                state['receipts'].append(r.request.post_data)
                r.fulfill(json={'saved':True,'invoiceId':99,'customerId':19,'paymentId':8});return
            assert q.get('id')==['99'] and q.get('customerId')==['19']
            r.fulfill(content_type='text/html; charset=utf-8',body='<section data-pos-customer-popup-content><form action="/Sales/PosCustomerReceipt" method="post"><input name="InvoiceId" value="99"><input name="customerId" value="19"><input name="Amount" value="2.000"><button type="submit">Confirm payment</button></form></section>');return
        if path=='/Sales/PartialReturn':
            assert q.get('id')==['99'] and q.get('lineId')==['42'] and q.get('posPopup')==['true']
            r.fulfill(content_type='text/html; charset=utf-8',body='<section data-pos-customer-popup-content><form action="/Sales/PreviewReturn" data-return-preview method="post"><input name="id" value="99"><input name="lines[0].LineId" value="42"><button type="submit">Calculate return</button></form></section>');return
        if path=='/Sales/PreviewReturn':
            r.fulfill(content_type='text/html; charset=utf-8',body='<section data-pos-customer-popup-content><form action="/Sales/ReturnSelected" method="post"><input name="id" value="99"><button type="submit">Post return</button></form></section>');return
        if path=='/Sales/ReturnSelected':
            state['returns'].append(r.request.post_data);r.fulfill(json={'saved':True,'invoiceId':99});return
        if path=='/Sales/PreviousInvoice':
            assert q.get('id')==['99']
            r.fulfill(content_type='text/html; charset=utf-8',body='<div data-pos-history-detail><template data-history-number>INV-000099</template><template data-history-count>1</template><template data-history-customer><button type="button" data-history-resume>New Bill</button></template><template data-history-lines><p>Old item</p><button type="button" data-pos-bound-return="99" data-return-line="42">Return</button></template><template data-history-summary><p>Old summary</p><button type="button" data-pos-bound-receipt="99" data-customer-id="19">Receive payment</button></template></div>');return
        if path=='/Sales/PreviousInvoices':
            state['history']+=1;state['historyFilters'].append(q);r.fulfill(content_type='text/html; charset=utf-8',body='<div data-pos-history-list>Results</div>');return
        if path=='/Sales/Print':
            state['prints'].append(r.request.post_data);r.fulfill(content_type='text/html; charset=utf-8',body='Print fixture');return
        if path=='/Sales/Create' and r.request.method=='POST':
            state['posts'].append(r.request.post_data)
            if state['fail']:
                state['fail']=False;r.fulfill(status=400,json={'errors':['Rejected fixture']});return
            state['success']+=1;sid=state['success']
            r.fulfill(json={'id':sid,'invoiceUrl':f'/Sales/Details/{sid}','printUrl':'/Sales/Print','nextUrl':f'/Sales/Create?savedId={sid}'});return
        if path=='/Sales/Create':
            saved=int(q.get('savedId',['0'])[0]);bad=state['bad_refresh']
            if bad: state['bad_refresh']=False
            state['negative']=q.get('negativeFixture')==['1']
            r.fulfill(content_type='text/html; charset=utf-8',body=page_html(saved,branch='wrong' if bad else '2',split=q.get('splitFixture')==['1'],negative=state['negative']));return
        r.fulfill(status=404,body='Not found')
    c.route('https://pos.example/**',route)
    pg=c.new_page()
    errors=[]
    pg.on('pageerror',lambda e:errors.append(str(e)))
    pg.goto('https://pos.example/Sales/Create')
    pg.evaluate('window.noReloadMarker=123')
    pg.evaluate("()=>{sessionStorage.setItem('unloads','0');window.addEventListener('beforeunload',()=>sessionStorage.setItem('unloads',String(Number(sessionStorage.getItem('unloads'))+1)));}")
    def scan():
        pg.bring_to_front()
        expect(pg.locator('#pos-invoice-dialog')).not_to_be_visible()
        expect(pg.locator('#pos-invoice-results')).to_be_empty()
        scanner=pg.locator('#sale-catalog-search')
        scanner.click()
        expect(scanner).to_be_focused()
        scanner.fill('123')
        scanner.press('Enter')
        try:
            expect(pg.locator('#sale-total')).to_have_value('10.000')
            expect(pg.locator('#sale-save')).to_be_enabled()
        except AssertionError:
            print('SCAN DIAGNOSTIC',state,errors,pg.evaluate("()=>({active:document.activeElement?.id,scanner:document.getElementById('sale-catalog-search')?.value,error:document.getElementById('sale-error')?.textContent,form:{...document.getElementById('sales-form').dataset},lines:document.getElementById('sale-lines').innerHTML})"))
            raise
    def fresh(sid):
        expect(pg.locator('[name=Token]')).to_have_value(f'token-{sid}')
        expect(pg.locator('[name=__RequestVerificationToken]')).to_have_value(f'csrf-{sid}')
        expect(pg.locator('#pos-current-invoice-number')).to_have_text(f'INV-{sid+1:06d}')
        expect(pg.locator('#sale-total')).to_have_value('0.000')
        expect(pg.locator('#sale-count')).to_have_text('0')
        expect(pg.locator('#counter-sale-type')).to_have_value('cash')
        expect(pg.locator('#pos-customer-mobile')).to_have_value('')
        expect(pg.locator('#pos-customer-name')).to_have_value('')
        expect(pg.locator('#sale-save')).to_be_disabled()
        expect(pg.locator('#last-invoice')).to_have_attribute('href',f'/Sales/Details/{sid}')
        expect(pg.locator('#sale-catalog-search')).to_be_focused()
        assert pg.evaluate('window.noReloadMarker')==123
        assert pg.locator('#pos-filter-brand + .select2').count()==1
        assert pg.evaluate("sessionStorage.getItem('unloads')")=='0'
    scan()
    pg.locator('#sale-save').click()
    expect(pg.locator('#sale-error')).to_have_text('Rejected fixture')
    expect(pg.locator('#sale-total')).to_have_value('10.000')
    expect(pg.locator('[name=Token]')).to_have_value('token-0')
    pg.locator('#sale-save').click()
    fresh(1)
    assert state['lookups']==1 and len(state['posts'])==2
    pg.locator('#pos-find-invoice').click()
    expect(pg.locator('#pos-invoice-results')).to_have_text('Results')
    pg.fill('#pos-invoice-query','10')
    pg.fill('#pos-invoice-name','Kumar')
    pg.fill('#pos-invoice-mobile','1234')
    pg.fill('#pos-invoice-part','80D26L')
    pg.fill('#pos-invoice-serial','BAT-1')
    pg.fill('#pos-invoice-from','2026-12-01')
    pg.fill('#pos-invoice-to','2026-12-28')
    pg.locator('#pos-invoice-search').click()
    expect(pg.locator('#pos-invoice-results')).to_have_text('Results')
    assert state['historyFilters'][-1]=={'invoiceNo':['10'],'customerName':['Kumar'],'mobileNo':['1234'],'partNo':['80D26L'],'serialNo':['BAT-1'],'from':['2026-12-01'],'to':['2026-12-28'],'page':['1']}
    pg.locator('#pos-invoice-close').click()
    assert state['history']==2
    scan()
    with pg.expect_popup() as popup:
        pg.locator('#sale-save-print').click()
    popup.value.wait_for_url('https://pos.example/Sales/Print')
    popup.value.close()
    pg.bring_to_front()
    fresh(2)
    assert len(state['prints'])==1 and 'csrf-1' in state['prints'][0]
    pg.locator('#pos-find-invoice').click()
    expect(pg.locator('#pos-invoice-results')).to_have_text('Results')
    pg.locator('#pos-invoice-close').click()
    assert state['history']==3
    assert state['lookups']==2 and len(state['posts'])==3 and 'token-1' in state['posts'][2]
    scan()
    state['bad_refresh']=True
    pg.locator('#sale-save').click()
    pg.wait_for_function("() => document.querySelector('[name=Token]')?.value==='token-3' && window.noReloadMarker===undefined")
    assert len(state['posts'])==4 and state['success']==3
    # Comparison mode uses the same actual catalog and item lookup, default remains unchecked.
    pg.locator('#sale-catalog-search').focus()
    pg.keyboard.press('F2')
    expect(pg.locator('#pos-product-search-dialog')).to_be_visible()
    expect(pg.locator('#pos-compare-mode')).not_to_be_checked()
    expect(pg.locator('#sale-catalog-grid .pos-product-card')).to_have_count(2)
    query=pg.locator('#pos-product-query')
    query.fill('55D23L')
    query.press('Enter')
    expect(pg.locator('#sale-catalog-grid .pos-product-card')).to_have_count(2)
    before=len(state['catalog'])
    pg.locator('#pos-compare-mode').check()
    expect(pg.locator('.pos-compare-table tbody tr')).to_have_count(2)
    assert len(state['catalog'])==before, 'Mode switch must not make another API request'
    assert pg.locator('.pos-compare-table thead th').all_inner_texts()==['Brand','Part No.','Sale Price (KD)','Available Qty']
    assert pg.locator('.pos-compare-table tbody tr').first.locator('td').all_inner_texts()==['Bosch','55D23L','10.000','0 PCS']
    assert pg.locator('.pos-compare-table tbody tr').last.locator('td').all_inner_texts()==['Varta','55D23L','12.000','7 PCS']
    assert '88.888' not in pg.locator('.pos-compare-table').inner_text() and '99.999' not in pg.locator('.pos-compare-table').inner_text()
    expect(pg.locator('.pos-compare-chart .pos-compare-low .pos-compare-stat-value')).to_have_text('10.000')
    expect(pg.locator('.pos-compare-chart .pos-compare-high .pos-compare-stat-value')).to_have_text('12.000')
    assert pg.locator('.pos-compare-bar-label').all_inner_texts()==['Bosch','Varta']
    assert pg.locator('.pos-compare-bar-value').all_inner_texts()==['10.000','12.000']
    assert '88.888' not in pg.locator('.pos-compare-chart').inner_text() and '99.999' not in pg.locator('.pos-compare-chart').inner_text()

    pg.locator('#pos-compare-mode').uncheck()
    expect(pg.locator('.pos-product-card')).to_have_count(2)
    expect(pg.locator('.pos-compare-chart')).to_have_count(0)
    assert len(state['catalog'])==before
    pg.locator('#pos-compare-mode').check()
    query.fill('Mixed')
    query.press('Enter')
    expect(pg.locator('.pos-compare-bar-label').first).to_contain_text('Bosch')
    expect(pg.locator('.pos-compare-bar-label').first).to_contain_text('55D23L')
    expect(pg.locator('.pos-compare-bar-label').last).to_contain_text('Varta')
    expect(pg.locator('.pos-compare-bar-label').last).to_contain_text('80D26L')
    query.fill('Liquid')
    query.press('Enter')
    expect(pg.locator('.pos-compare-table tbody tr')).to_have_count(1)
    expect(pg.locator('.pos-compare-table tbody tr td').last).to_have_text('2.500 LTR')
    query.fill('NoPrice')
    query.press('Enter')
    expect(pg.locator('.pos-compare-chart-empty')).to_have_text('No selling prices')
    expect(pg.locator('.pos-compare-bar')).to_have_count(0)
    query.fill('Varta')
    query.press('Enter')
    expect(pg.locator('.pos-compare-table tbody tr')).to_have_count(1)
    expect(pg.locator('.pos-compare-table tbody tr').first.locator('td').first).to_have_text('Varta')
    expect(pg.locator('.pos-compare-chart .pos-compare-low .pos-compare-stat-value')).to_have_text('12.000')
    expect(pg.locator('.pos-compare-chart .pos-compare-high .pos-compare-stat-value')).to_have_text('12.000')
    pg.locator('.pos-compare-pick').click()
    expect(pg.locator('#pos-product-search-dialog')).not_to_be_visible()
    expect(pg.locator('#sale-lines [name$=".ProductId"]')).to_have_value('2')
    expect(pg.locator('#sale-total')).to_have_value('12.000')
    assert state['catalog'][-1]=='Varta'
    print('PASS comparison opt-in/default cards, same query, zero stock, no cost, toggle without refetch, price chart parity, unset prices ignored, mixed models labeled, correct cart item.')
    # Real browser, actual production JS: select Credit before adding a line or customer.
    pg.goto('https://pos.example/Sales/Create')
    expect(pg.locator('#counter-sale-type')).to_have_value('cash')
    expect(pg.locator('#pos-customer-mobile')).to_have_attribute('aria-required','false')
    pg.locator('#counter-sale-type').select_option('credit')
    expect(pg.locator('#pos-customer-mobile')).to_be_focused()
    expect(pg.locator('#pos-customer-mobile')).to_have_attribute('aria-required','true')
    pg.locator('#pos-customer-mobile').fill('1234')
    expect(pg.locator('#CustomerId')).to_have_value('')
    pg.locator('#pos-customer-mobile').fill('12345678')
    expect(pg.locator('#CustomerId')).to_have_value('19')
    expect(pg.locator('#pos-customer-name')).to_have_value('Ahmed')
    pg.locator('#sale-catalog-search').fill('123')
    pg.locator('#sale-catalog-search').press('Enter')
    expect(pg.locator('#sale-total')).to_have_value('10.000')
    expect(pg.locator('#sale-due')).to_have_text('10.000')
    expect(pg.locator('#sale-paid')).to_have_text('0.000')
    expect(pg.locator('#counter-credit-choice')).to_have_value('credit')
    expect(pg.locator('#sale-save')).to_be_enabled()
    pg.locator('#counter-customer-clear').click()
    expect(pg.locator('#sale-save')).to_be_disabled()
    expect(pg.locator('#counter-credit-choice')).to_have_value('')
    pg.locator('#counter-sale-type').select_option('cash')
    expect(pg.locator('#pos-customer-mobile')).to_have_attribute('aria-required','false')
    expect(pg.locator('#sale-paid')).to_have_text('10.000')
    expect(pg.locator('#sale-due')).to_have_text('0.000')
    expect(pg.locator('#sale-save')).to_be_enabled()
    pg.locator('#counter-sale-type').select_option('credit')
    expect(pg.locator('#sale-save')).to_be_disabled()
    expect(pg.locator('#pos-customer-mobile')).to_be_focused()
    pg.locator('#pos-customer-mobile').fill('12345678')
    expect(pg.locator('#CustomerId')).to_have_value('19')
    expect(pg.locator('#sale-save')).to_be_enabled()
    pg.locator('#sale-payment-options [data-pay-method]').click()
    expect(pg.locator('#counter-sale-type')).to_have_value('cash')
    expect(pg.locator('#sale-due')).to_have_text('0.000')
    print('PASS cash default and optional contact, credit dropdown focus, exact mobile bind, full due, invalid contact blocks, cash switch and normal payment.')
    # One customer account, tabs, paging, then bind invoice; payment and item return stay in POS.
    expect(pg.locator('#pos-customer-account')).to_be_visible()
    pg.locator('#pos-customer-account summary').click()
    pg.locator('[data-customer-account-link="accounts"]').click()
    for kind in ['ledger','accounts','history']:
        pg.locator('[data-pos-popup-tab="'+kind+'"]').click()
        expect(pg.locator('#pos-customer-popup-body')).to_contain_text(kind+' page 1')
        pg.locator('#pos-customer-popup-body [data-pos-popup-page]').click()
        expect(pg.locator('#pos-customer-popup-body')).to_contain_text(kind+' page 2')
    pg.locator('#pos-customer-popup-body [data-pos-bind-invoice]').click()
    expect(pg.locator('#pos-current-invoice-number')).to_have_text('INV-000099')
    expect(pg.locator('#sales-form')).to_have_attribute('data-history-bound','true')
    pg.locator('[data-pos-bound-receipt]').click()
    expect(pg.locator('#pos-customer-popup-body')).to_contain_text('Confirm payment')
    pg.get_by_role('button',name='Confirm payment').click()
    expect(pg.locator('#pos-historical-summary')).to_contain_text('Payment recorded')
    assert len(state['receipts'])==1
    pg.locator('[data-pos-bound-return]').click()
    pg.get_by_role('button',name='Calculate return').click()
    expect(pg.locator('#pos-customer-popup-body')).to_contain_text('Post return')
    pg.get_by_role('button',name='Post return').click()
    expect(pg.locator('#pos-historical-summary')).to_contain_text('Return recorded')
    assert len(state['returns'])==1
    pg.locator('[data-history-resume]').click()
    expect(pg.locator('#sales-form')).not_to_have_attribute('data-history-bound','true')
    expect(pg.locator('#CustomerId')).to_have_value('19')
    expect(pg.locator('#sale-total')).to_have_value('10.000')
    print('PASS unified customer popup, invoice bind, receipt, item return and original cart restored.')
    # Same Part No., different brands and keyboard-only split payment confirmation.
    pg.goto('https://pos.example/Sales/Create?splitFixture=1')
    scan()
    names=pg.locator('#sale-lines [data-product-name]')
    expect(names).to_have_count(1)
    assert names.all_inner_texts()==['Bosch '+chr(0x2014)+' 55D23L (PCS)'], ascii(names.all_inner_texts())
    pg.locator('#sale-catalog-search').focus()
    pg.keyboard.press('F2')
    expect(pg.locator('#pos-product-search-dialog')).to_be_visible()
    query=pg.locator('#pos-product-query')
    query.fill('Varta')
    query.press('Enter')
    expect(pg.locator('#sale-catalog-grid .pos-product-card')).to_have_count(1)
    pg.locator('#sale-catalog-grid .pos-product-card').click()
    expect(names).to_have_count(2)
    assert names.all_inner_texts()==['Bosch '+chr(0x2014)+' 55D23L (PCS)','Varta '+chr(0x2014)+' 55D23L (PCS)'], ascii(names.all_inner_texts())
    expect(pg.locator('#sale-total')).to_have_value('22.000')
    before_posts=len(state['posts'])
    pg.locator('#sale-split-choice').click()
    first=pg.locator('#sale-draft-0');second=pg.locator('#sale-draft-1')
    expect(first).to_be_focused()
    first.fill('30');first.press('Enter');expect(first).to_be_focused()
    first.fill('7');first.press('Enter');expect(second).to_be_focused()
    second.fill('15');second.press('Enter')
    expect(pg.locator('#sale-payment-apply')).to_be_focused()
    expect(pg.locator('#sale-payment-dialog')).to_be_visible()
    pg.keyboard.press('Enter')
    expect(pg.locator('#sale-payment-dialog')).not_to_be_visible()
    expect(pg.locator('#pay-0')).to_have_value('7.000')
    expect(pg.locator('#pay-1')).to_have_value('15.000')
    expect(pg.locator('#sale-due')).to_have_text('0.000')
    assert len(state['posts'])==before_posts, 'Enter must not post an invoice'
    print('PASS same part different brands in cart and keyboard-only split payment without invoice posting.')
    # Negative stock ON still permits repeated scans and manual quantity changes.
    pg.goto('https://pos.example/Sales/Create?negativeFixture=1')
    scan()
    scanner=pg.locator('#sale-catalog-search')
    scanner.fill('123');scanner.press('Enter')
    expect(pg.locator('#sale-total')).to_have_value('20.000')
    pg.locator('#sale-lines [data-qty-change="1"]').click()
    expect(pg.locator('#sale-total')).to_have_value('30.000')
    expect(pg.locator('#sale-save')).to_be_enabled()
    scanner.focus();pg.keyboard.press('F2')
    expect(pg.locator('#pos-product-search-dialog')).to_be_visible()
    query=pg.locator('#pos-product-query')
    query.fill('55D23L');query.press('Enter')
    pg.locator('#pos-compare-mode').check()
    expect(pg.locator('.pos-compare-table tbody tr').first.locator('td').last).to_have_text('-2 PCS')
    assert len(state['posts'])==before_posts
    print('PASS negative stock ON repeat scan and quantity increase, actual signed balance in comparison.')
    assert not errors,errors
    print('PASS: rejected cart retained, two consecutive invoice saves with new form token/CSRF, barcode focus, fresh stock lookups, single history listener, direct print POST, invalid branch refresh GET fallback.')
    b.close()
