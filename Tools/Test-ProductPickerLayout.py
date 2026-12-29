# Real browser layout fixture using production CSS and matching POS picker markup.
import os
from pathlib import Path
from playwright.sync_api import sync_playwright
root=Path(__file__).resolve().parent.parent
css=(root/'wwwroot/css/site.css').read_text(encoding='utf-8')+(root/'wwwroot/css/battery-counter.css').read_text(encoding='utf-8')
source=(root/'Views/Shared/_PosProductSearchDialog.cshtml').read_text(encoding='utf-8')
assert all(x in source for x in ('pos-search-controls','pos-dialog-brand','pos-dialog-category','data-dialog-filter="brandId"','data-dialog-filter="categoryId"','pos-compare-mode'))
sales=(root/'wwwroot/js/fils.js').read_text(encoding='utf-8')+'\n'+(root/'wwwroot/js/sales.js').read_text(encoding='utf-8')
renderer=sales[sales.index('        function catalogQuantity('):sales.index('        // Compare is a presentation-only')]
pick_handler=sales[sales.index('        grid.addEventListener("click",async e=>{'):sales.index('        if(!searchDialog)load(1);')]
fixture_script="""() => {
 const searchDialog=document.querySelector('dialog'), grid=document.querySelector('#sale-catalog-grid');
 const comparison={dataset:{partLabel:'Part No.',brandLabel:'Brand',priceLabel:'Sale Price (KD)'}};
 const catalog={dataset:{barcodeLabel:'Barcode',currency:'KD',addLabel:'Add',oemLabel:'OEM'}};
 const form={dataset:{priceNotSet:'Price not set',outOfStock:'Out of stock',available:'Available'}};
 searchDialog.dataset.photoLabel='Photo';searchDialog.dataset.stockLabel='Stock';
 const stockTracked=true,stockCheck=true,milli=x=>BigInt(Math.round(Number(x)*1000)),itemBalance=p=>milli(p.available),format=x=>(Number(x)/1000).toFixed(3);
 const products=Array.from({length:30},(_,i)=>({id:i+1,partNumber:'Bosch S4 Battery 12V 60Ah '+i,brand:'Bosch',barcode:'5901234123457',rate:'18.000',available:i===2?'0.000':'10.000',unit:'PCS'}));
 """+renderer+"""
 window.renderFixture=mode=>{
   const list=mode==='list';
   grid.classList.toggle('is-list',list);
   grid.replaceChildren(...(list?[listHeading(),...products.map(p=>card(p,true))]:products.map(p=>card(p))));
   grid.scrollTop=0;
 };
 let cardPending=0,pending=0;const sync=()=>{},error={hidden:false},scan={value:''};
 const item=async args=>{window.lastPickedId=args.id;return args;};
 const addFound=found=>{window.addedId=found.id;};
 const stockMessage=()=>'',message=()=>{},showError=()=>{};
 """+pick_handler+"""
}"""
out=Path(os.environ.get('RUNNER_TEMP','.'))/'counter-layout'
out.mkdir(parents=True,exist_ok=True)
markup='''<form id="sales-form" class="pos-simple-counter"><section class="pos-catalog"><dialog id="pos-product-search-dialog" class="pos-product-search-dialog">
<div class="pos-dialog-heading"><h2>Product Search</h2><button type="button" id="pos-close-product-search" class="button secondary">Close</button></div>
<div class="pos-search-controls"><div class="pos-search-query"><label for="pos-product-query">Part No. or Brand</label><input id="pos-product-query" type="search" placeholder="Part No. or Brand"></div>
<div class="pos-search-filters pos-dialog-filters"><div class="field"><label for="pos-dialog-brand">Brand</label><select id="pos-dialog-brand"><option>All brands</option><option>Bosch</option></select></div><div class="field"><label for="pos-dialog-category">Category</label><select id="pos-dialog-category"><option>All categories</option><option>Battery</option></select></div></div><label class="pos-compare-option" for="pos-compare-mode"><input id="pos-compare-mode" type="checkbox">Compare brands (table)</label></div>
<div class="pos-catalog-view-options"><button class="button secondary pos-icon-btn" aria-pressed="true">▦ <span class="pos-view-label">Grid</span></button><button class="button secondary pos-icon-btn" aria-pressed="false">☰ <span class="pos-view-label">List</span></button></div>
<div class="pos-catalog-grid" id="sale-catalog-grid"></div><div class="pos-catalog-pages"><button class="button secondary">First</button><button class="button secondary">Previous</button><span id="sale-catalog-page">1 / 3</span><button class="button secondary">Next</button><button class="button secondary">Last</button></div>
</dialog></section></form>'''
with sync_playwright() as p:
 b=p.chromium.launch(channel='msedge',headless=True)
 for width,height in [(1366,768),(1008,561),(390,844),(360,640)]:
  for direction in ('ltr','rtl'):
   page=b.new_page(viewport={'width':width,'height':height})
   page.set_content(f'<!doctype html><html dir="{direction}"><head><meta name="viewport" content="width=device-width,initial-scale=1"><style>{css}</style></head><body>{markup}</body></html>')
   page.add_script_tag(path=str(root/'wwwroot/js/pos-product-cards.js'))
   page.evaluate(fixture_script)
   page.locator('dialog').evaluate('el=>el.showModal()')
   for mode in ('grid','list'):
    page.evaluate('mode=>window.renderFixture(mode)',mode)
    result=page.evaluate("""()=>{const d=document.querySelector('dialog'),g=document.querySelector('#sale-catalog-grid'),r=s=>document.querySelector(s).getBoundingClientRect().toJSON();return {dialog:r('dialog'),header:r('.pos-dialog-heading'),controls:r('.pos-search-controls'),grid:r('#sale-catalog-grid'),footer:r('.pos-catalog-pages'),overflow:d.scrollHeight-d.clientHeight,gridOverflow:g.scrollHeight-g.clientHeight,text:getComputedStyle(g.querySelector('.pos-product-name')).textAlign,controlsReachable:[...d.querySelectorAll('input,select,.pos-icon-btn,.pos-catalog-pages button,#pos-close-product-search')].every(el=>{const r=el.getBoundingClientRect();return r.width>0&&r.height>0&&el.contains(document.elementFromPoint(r.x+r.width/2,r.y+r.height/2))})}}""")
    assert result['dialog']['left']>=-1 and result['dialog']['right']<=width+1 and result['dialog']['bottom']<=height+1,(width,height,direction,mode,result)
    assert result['overflow']<=1 and result['grid']['height']>50 and result['gridOverflow']>0,(width,height,direction,mode,result)
    assert result['header']['bottom']<=result['controls']['top']+1 and result['grid']['bottom']<=result['footer']['top']+1 and result['controlsReachable'],(width,height,direction,mode,result)
    if mode=='grid':
     assert result['text']=='center',result
     assert page.locator('.pos-product-add').count()==30
     assert page.locator('.pos-product-card').first.locator('.pos-product-stock').inner_text()=='Available: 10 PCS'
    else:
     assert page.locator('.pos-compact-row').count()==30
     assert page.locator('.pos-product-add').count()==0
     assert page.locator('.pos-compact-empty').count()==1
     assert page.locator('.pos-compact-row').nth(0).locator('.pos-compact-price').inner_text()=='KD 18.000'
     assert page.locator('.pos-compact-row').nth(0).locator('.pos-compact-stock').inner_text()=='10 PCS'
     density=page.evaluate("""()=>{const g=document.querySelector('#sale-catalog-grid'),h=g.querySelector('.pos-compact-heading'),r=g.getBoundingClientRect();return {visible:[...g.querySelectorAll('.pos-compact-row')].filter(el=>{const b=el.getBoundingClientRect();return b.top>=r.top&&b.bottom<=r.bottom}).length,header:getComputedStyle(h).display,scrollWidth:g.scrollWidth,width:g.clientWidth}}""")
     assert density['scrollWidth']<=density['width']+1,(width,height,direction,density)
     if width>=1000:
      assert density['visible']>=(12 if height>=768 else 8),(width,height,direction,density)
      assert density['header']=='grid',(width,height,direction,density)
     # The production delegated click handler receives the product id from the row.
     page.locator('.pos-compact-row').first.locator('.pos-compact-brand').click()
     page.wait_for_function("window.addedId==='1'")
     assert page.evaluate('window.lastPickedId')=='1'
     page.locator('dialog').evaluate('el=>el.showModal()')
    page.locator('#sale-catalog-grid').evaluate('el=>el.scrollTop=el.scrollHeight')
    assert abs(page.locator('.pos-catalog-pages').bounding_box()['y']-result['footer']['y'])<=1
    if direction=='ltr':
     page.locator('#sale-catalog-grid').evaluate('el=>el.scrollTop=0')
     page.screenshot(path=str(out/f'product_picker_{width}x{height}_{mode}.png'))
    print(width,height,direction,mode,'PASS fixed header / filters / pager; item list only scrolls')
   page.locator('#pos-compare-mode').check()
   page.locator('#sale-catalog-grid').evaluate("""el=>{el.classList.add('is-comparison');el.innerHTML='<div class="pos-compare-layout"><section class="pos-compare-panel"><div class="pos-compare-heading"><div><h3 class="pos-compare-title">Matching items</h3><p class="pos-compare-hint">Click a part number to add it to the invoice.</p></div><span class="pos-compare-count">30 items</span></div><table class="data-table pos-compare-table"><thead><tr><th>Brand</th><th>Part No.</th><th>Sale Price (KD)</th><th>Available Qty</th></tr></thead><tbody>'+Array.from({length:30},(_,i)=>'<tr><td>Varta</td><td><button type="button" class="pos-compare-pick">55D23L / 85D23L '+i+'</button></td><td class="pos-compare-number">12.000</td><td class="pos-compare-number">7 PCS</td></tr>').join('')+'</tbody></table></section><section class="pos-compare-chart"><h3 class="pos-compare-title">Sale price comparison</h3><p class="pos-compare-hint">Same part number · Current search page · KD</p><div class="pos-compare-stats"><div class="pos-compare-stat pos-compare-low"><span class="pos-compare-stat-label">Lowest price</span><strong class="pos-compare-stat-value">12.000</strong><span class="pos-compare-stat-name">Varta</span></div><div class="pos-compare-stat pos-compare-high"><span class="pos-compare-stat-label">Highest price</span><strong class="pos-compare-stat-value">24.000</strong><span class="pos-compare-stat-name">AcDelco</span></div></div><div class="pos-compare-bars">'+Array.from({length:30},(_,i)=>'<div class="pos-compare-bar-row"><span class="pos-compare-bar-label">Varta '+i+'</span><span class="pos-compare-bar-track"><span class="pos-compare-bar" style="inline-size:80%"></span></span><strong class="pos-compare-bar-value">12.000</strong></div>').join('')+'</div><div class="pos-compare-axis"><span>0</span><span>24.000 KD</span></div><p class="pos-compare-chart-note">Only set selling prices on this page are compared.</p></section></div>';el.scrollTop=0}""")
   result=page.evaluate("""()=>{const d=document.querySelector('dialog'),g=document.querySelector('#sale-catalog-grid'),f=document.querySelector('.pos-catalog-pages');return {outerOverflow:d.scrollHeight-d.clientHeight,gridHeight:g.clientHeight,gridOverflow:g.scrollHeight-g.clientHeight,gridWidth:g.clientWidth,gridScrollWidth:g.scrollWidth,gridBottom:g.getBoundingClientRect().bottom,footerTop:f.getBoundingClientRect().top,footerBottom:f.getBoundingClientRect().bottom}}""")
   assert result['outerOverflow']<=1 and result['gridHeight']>50 and result['gridOverflow']>0 and result['gridScrollWidth']<=result['gridWidth']+1,(width,height,direction,result)
   assert result['gridBottom']<=result['footerTop']+1 and result['footerBottom']<=height+1,(width,height,direction,result)
   panel=page.locator('.pos-compare-panel').bounding_box();chart=page.locator('.pos-compare-chart').bounding_box()
   if width>960: assert abs(panel['y']-chart['y'])<=1 and (panel['x']+panel['width']<=chart['x']+1 or chart['x']+chart['width']<=panel['x']+1),(width,direction,panel,chart)
   else: assert chart['y']>=panel['y']+panel['height']-1,(width,direction,panel,chart)
   if direction=='ltr': page.screenshot(path=str(out/f'product_picker_{width}x{height}_compare.png'))
   print(width,height,direction,'compare PASS fixed footer and no horizontal overflow')
   page.close()
 b.close()
