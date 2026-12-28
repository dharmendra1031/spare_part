# Browser entry-point fixture, not a live database. Use the real stock.js.
from pathlib import Path
from urllib.parse import parse_qs
from playwright.sync_api import sync_playwright
from InventoryPickerFixture import picker_dialog
root=Path(__file__).resolve().parent.parent
html='''<form method="post" action="/submit" data-enter-next id="stock-form" data-product-url="/products" data-cost-url="/item" data-barcode-enabled="true" data-negative-stock="false" data-show-picker-cost="true" data-out-of-stock="Out of stock" data-item-error="Lookup error" data-busy="Busy" data-empty="Choose product" data-cost-invalid="Invalid" data-limit="Limit" data-duplicate="Duplicate">
<select name="Kind"><option value="3" selected data-number="OUT-1-000001">Out</option><option value="2" data-number="REC-1-000001">In</option><option value="6">Damage</option><option value="4" data-number="ADJ-IN-1-000001">Increase</option><option value="5" data-number="ADJ-OUT-1-000001">Decrease</option></select>
<input id="stock-voucher-number" readonly><input name="Note" required value="Fixture correction"><div id="stock-destination"><select></select></div><div id="stock-error"></div>
<div id="stock-entry-table"><div id="stock-lines"></div><div id="stock-next-seq"></div><input id="stock-barcode"><button type="button" id="stock-search-open">Search</button></div><span id="stock-item-count"></span><span id="stock-total-qty" data-mixed="Mixed units"></span><span id="stock-footer-cost"><strong id="stock-footer-cost-value"></strong></span><button id="stock-post" data-busy-text="Posting">Post</button>
<template id="stock-template"><div data-stock-line><input type="hidden" data-stock-product><span data-stock-seq></span><span data-stock-barcode></span><span data-stock-code></span><span data-product-label></span><span data-stock-unit></span><span data-stock-before></span><span data-stock-after></span><input data-stock-qty><div data-stock-cost><input data-unit-cost></div><span data-cost-message></span><div data-stock-total><input data-line-total></div><input data-selling-price><input data-expected-price><button type="button" data-stock-remove>Remove</button></div></template><dialog id="stock-adjustment-password-dialog"><input type="password" id="stock-adjustment-password" name="adjustmentPassword" maxlength="128" data-enter-native required disabled><button type="button" id="stock-adjustment-confirm">Confirm</button><button type="button" id="stock-adjustment-cancel">Cancel</button></dialog></form>
''' + picker_dialog()
mock="""() => {const rows=[{id:1,code:'A',barcode:'111',brand:'Brand A',name:'Zero item',unit:'PCS',currentQuantity:'0.000',unitCost:'4.000',salePrice:'6.000',text:'Zero item'},{id:2,code:'B',barcode:'222',brand:'Brand B',name:'Available item',unit:'PCS',currentQuantity:'5.000',unitCost:'5.000',salePrice:'7.000',text:'Available item'}];window.itemCalls=0;window.pickerCalls=[];window.fetch=async(url)=>{const u=new URL(url,location.href);if(u.pathname==='/products'){const q=u.searchParams.get('q'),p=Number(u.searchParams.get('page')),brand=u.searchParams.get('brandId');window.pickerCalls.push({q,p,brand});const filtered=brand?rows.filter(x=>String(x.id)===brand):rows;return {ok:true,json:async()=>q==='pages'?{items:[filtered[Math.min(p-1,filtered.length-1)]],hasMore:p===1}:{items:filtered,hasMore:false}};}window.itemCalls++;const item=rows.find(x=>String(x.id)===u.searchParams.get('id')||x.barcode===u.searchParams.get('barcode'));return item?{ok:true,json:async()=>item}:{ok:false,status:404}};}"""
with sync_playwright() as p:
    browser=p.chromium.launch(channel='msedge',headless=True)
    page=browser.new_page(viewport={'width':1008,'height':561})
    page.route('https://fixture.invalid/**',lambda route:route.fulfill(status=200,content_type='text/html',body=html))
    page.goto('https://fixture.invalid/')
    page.evaluate(mock)
    page.add_script_tag(path=str(root/'wwwroot/js/fils.js'))
    page.add_script_tag(path=str(root/'wwwroot/js/inventory-item-picker.js'))
    page.add_script_tag(path=str(root/'wwwroot/js/stock.js'))
    page.click('#stock-search-open')
    page.wait_for_selector('[data-picker-results] tr')
    rows=page.locator('[data-picker-results] tr')
    page.select_option('[data-picker-brand-filter]','2')
    page.wait_for_function("document.querySelectorAll('[data-picker-results] tr').length===1 && pickerCalls.at(-1).brand==='2'")
    page.select_option('[data-picker-brand-filter]','')
    page.wait_for_function("document.querySelectorAll('[data-picker-results] tr').length===2")
    page.fill('[data-picker-query]','pages')
    page.wait_for_function("!document.querySelector('[data-picker-next]').disabled")
    page.click('[data-picker-next]')
    page.wait_for_function("document.querySelector('[data-picker-page]').textContent==='2'")
    assert rows.first.locator('td').first.inner_text()=='41'
    page.fill('[data-picker-query]','')
    page.wait_for_function("document.querySelectorAll('[data-picker-results] tr').length===2 && document.querySelector('[data-picker-page]').textContent==='1'")
    assert rows.nth(0).get_attribute('aria-disabled')=='true'
    assert rows.nth(0).locator('td').nth(6).inner_text()=='0.000 · Out of stock'
    rows.nth(0).locator('td').first.click()
    assert page.locator('#stock-lines > div').count()==0 and page.evaluate('window.itemCalls')==0
    rows.nth(1).locator('td').first.click()
    page.wait_for_selector('#stock-lines > div')
    assert page.locator('[data-stock-product]').input_value()=='2'
    assert page.locator('[data-stock-qty]').input_value()=='1'
    page.click('[data-stock-remove]')
    page.fill('#stock-barcode','111');page.press('#stock-barcode','Enter')
    page.wait_for_function("document.querySelector('#stock-error').textContent==='Out of stock'")
    assert page.locator('#stock-lines > div').count()==0
    page.select_option('[name=Kind]','2');page.fill('#stock-barcode','')
    page.click('#stock-search-open');page.wait_for_selector('[data-picker-results] tr')
    assert rows.nth(0).get_attribute('aria-disabled') is None
    rows.nth(0).locator('td').first.click()
    page.wait_for_selector('#stock-lines > div')
    assert page.locator('[data-stock-product]').input_value()=='1'
    assert page.locator('[data-unit-cost]').input_value()=='4.000'
    assert page.locator('#stock-item-count').inner_text()=='1' and page.locator('#stock-total-qty').inner_text()=='1.000'
    assert page.locator('#stock-footer-cost-value').inner_text()=='4.000'
    assert page.locator('#stock-voucher-number').input_value()=='REC-1-000001'
    assert page.locator('[data-product-label]').inner_text()=='Zero item'
    assert page.locator('[data-stock-code]').inner_text()=='A'
    page.evaluate("""() => { window.posts=[]; document.querySelector('#stock-form').addEventListener('submit',e=>{e.preventDefault();window.posts.push(Object.fromEntries(new FormData(e.target)));}); }""")
    page.select_option('[name=Kind]','4')
    assert page.locator('[data-stock-code]').inner_text()=='Brand A'
    assert page.locator('#stock-voucher-number').input_value()=='ADJ-IN-1-000001'
    page.click('#stock-post')
    assert page.locator('#stock-adjustment-password-dialog').is_visible() and page.evaluate('posts.length')==0
    page.click('#stock-adjustment-confirm')
    assert page.locator('#stock-adjustment-password-dialog').is_visible() and page.evaluate('posts.length')==0
    page.fill('#stock-adjustment-password','FixtureOnly!123')
    page.click('#stock-adjustment-cancel')
    page.wait_for_function("document.querySelector('#stock-adjustment-password').disabled")
    assert page.locator('#stock-adjustment-password').input_value()=='' and page.evaluate('posts.length')==0
    page.click('#stock-post');page.fill('#stock-adjustment-password','FixtureOnly!123');page.press('#stock-adjustment-password','Enter')
    assert page.evaluate("posts.length===1 && posts[0].adjustmentPassword==='FixtureOnly!123' && posts[0].Kind==='4'")
    page.evaluate("document.querySelector('#stock-form').dataset.negativeStock='true'")
    page.select_option('[name=Kind]','5')
    assert page.locator('#stock-voucher-number').input_value()=='ADJ-OUT-1-000001' and not page.locator('#stock-footer-cost').is_visible()
    page.click('#stock-post')
    assert page.locator('#stock-adjustment-password-dialog').is_visible()
    page.fill('#stock-adjustment-password','FixtureOnly!123');page.click('#stock-adjustment-confirm')
    assert page.evaluate("posts.length===2 && posts[1].adjustmentPassword==='FixtureOnly!123' && posts[1].Kind==='5'")
    page.select_option('[name=Kind]','2')
    assert page.locator('[data-stock-code]').inner_text()=='A'
    page.wait_for_function("!document.querySelector('[data-unit-cost]').disabled && document.querySelector('[data-unit-cost]').value==='4.000'")
    page.click('#stock-post')
    assert page.evaluate("posts.length===3 && !('adjustmentPassword' in posts[2])")
    print('PASS adjustment confirm/cancel, blank, keyboard, both kinds, brand label and no password for ordinary receipt.')
    print('PASS outbound zero blocked via click and scan, available item one-click adds; inbound zero adds with verified lookup.')
    # Verify the actual browser network POST, rather than FormData in a submit listener.
    for key,printing in ((True,False),(False,False),(True,True)):
        actual=browser.new_page(viewport={'width':1008,'height':561})
        payloads=[]
        def route_actual(route):
            if route.request.method=='POST':
                payloads.append(parse_qs(route.request.post_data or ''))
                if printing:
                    return route.fulfill(json={'id':42,'token':'9ac7483e-8868-4ce3-b7cd-22f4f24ae76b','printUrl':'/Inventory/Print/42','nextUrl':'/fresh'})
                return route.fulfill(status=200,content_type='text/html',body='<p>Fixture saved</p>')
            if route.request.url.endswith('/Inventory/Print/42') or route.request.url.endswith('/fresh'):
                return route.fulfill(status=200,content_type='text/html',body='<p>Fixture saved</p>')
            return route.fulfill(status=200,content_type='text/html',body=html)
        actual.context.route('https://fixture.invalid/**',route_actual)
        actual.goto('https://fixture.invalid/')
        actual.evaluate("window.nativeFetch=window.fetch.bind(window)")
        actual.evaluate(mock)
        for script in ('site.js','fils.js','inventory-item-picker.js','stock.js'):
            actual.add_script_tag(path=str(root/'wwwroot/js'/script))
        actual.select_option('[name=Kind]','4' if key else '5')
        actual.fill('#stock-barcode','222');actual.press('#stock-barcode','Enter')
        actual.wait_for_selector('#stock-lines > div')
        if printing:
            actual.evaluate("""() => {
                const form=document.querySelector('#stock-form');form.dataset.savePrint="";
                const token=document.createElement('input');token.name='Token';token.type='hidden';token.value='9ac7483e-8868-4ce3-b7cd-22f4f24ae76b';form.append(token);
                const button=document.createElement('button');button.id='stock-print';button.type='submit';button.name='print';button.value='true';button.textContent='Save & Print';form.append(button);
                const pickerFetch=window.fetch;window.fetch=(url,opts)=>new URL(url,location.href).pathname==='/submit'?window.nativeFetch(url,opts):pickerFetch(url,opts);
            }""")
            actual.add_script_tag(path=str(root/'wwwroot/js/save-and-print.js'))
        actual.click('#stock-print' if printing else '#stock-post')
        actual.fill('#stock-adjustment-password','FixtureActual!123')
        if printing:
            with actual.expect_popup() as newtab:actual.press('#stock-adjustment-password','Enter')
            actual.wait_for_url('https://fixture.invalid/fresh')
            newtab.value.wait_for_url('https://fixture.invalid/Inventory/Print/42')
            newtab.value.close()
            assert payloads[0]['print']==['true']
        else:
            if key: actual.press('#stock-adjustment-password','Enter')
            else: actual.click('#stock-adjustment-confirm')
            actual.wait_for_url('https://fixture.invalid/submit')
        assert len(payloads)==1 and payloads[0]['adjustmentPassword']==['FixtureActual!123'], 'Actual HTTP request omitted adjustment credential'
        assert payloads[0]['Kind']==['4' if key else '5']
        actual.close()
    print('PASS actual stock adjustment HTTP POST: Enter, Confirm and common Save & Print send assigned password once.')
    browser.close()
