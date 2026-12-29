"""Synthetic browser fixture for the actual scoped sales report CSS; no live data."""
from pathlib import Path
from playwright.sync_api import sync_playwright
root=Path(__file__).resolve().parents[1]
css=(root/"wwwroot/css/site.css").read_text(encoding="utf-8")
view=(root/"Views/Reports/SalesDetail.cshtml").read_text(encoding="utf-8")
for marker in ('sales-detail-filters','sales-date-cell','sales-return-row','sales-final','ViewData["InlineListPager"]=true'):
    assert marker in view,marker
headers=["#","Document no.","Date","Brand","Part no.","Qty","Cash","KNET","Other","Total (KD)","Old"]
cols=["serial","invoice","date","brand","part","qty","cash","knet","other","total","old"]
html=f"""<!doctype html><html dir="ltr"><meta charset="UTF-8"><style>{css}</style>
<body><main class="content"><section class="form-panel sales-detail-report">
<form class="sales-detail-filters"><div class="field sales-report-kind"><label>Report</label><select><option>Sales with Expenses</option></select></div>
<div class="field sales-report-date"><label>From date</label><input type="date" value="2026-12-18"></div><div class="field sales-report-date"><label>To date</label><input type="date" value="2026-12-27"></div>
<div class="sales-report-actions"><button class="button primary">Search</button><button class="button secondary">Print / PDF</button></div></form>
<div class="sales-detail-meta"><span>Records: 2</span><span>18-12-2026 – 27-12-2026</span></div>
<div class="table-scroll sales-detail-scroll"><table class="data-table sales-detail-table"><colgroup>{''.join(f'<col class="sales-col-{c}">' for c in cols)}</colgroup>
<thead><tr>{''.join(f'<th>{c}</th>' for c in headers)}</tr></thead><tbody>
<tr class="sales-category"><th colspan="11">BATTERY</th></tr><tr><td>1</td><td>INV-1-000001 / SRET-1-000001</td><td class="sales-date-cell">26-12-2026</td><td>SUPER GOLD</td><td>105D31L</td><td class="amount-cell">-1 PCS</td><td class="amount-cell">-27.000</td><td class="amount-cell">0.000</td><td class="amount-cell">0.000</td><td class="amount-cell sales-line-total">-27.000</td><td class="sales-old-cell"><span class="sales-old-mark">Old</span></td></tr>
<tr class="sales-category-total"><th colspan="9">BATTERY — Subtotal (KD)</th><th class="amount-cell">-27.000</th><th></th></tr></tbody><tfoot><tr class="sales-final"><th colspan="9">Sales after expenses</th><th class="amount-cell">200.000</th><th></th></tr></tfoot></table></div></section></main></body></html>"""
with sync_playwright() as p:
    browser=p.chromium.launch(channel="msedge",headless=True)
    page=browser.new_page()
    for direction in ("ltr","rtl"):
        for width in (1600,768,390):
            page.set_viewport_size({"width":width,"height":900})
            page.set_content(html.replace('dir="ltr"',f'dir="{direction}"'))
            state=page.evaluate("""() => {
                const q=s=>document.querySelector(s), rect=s=>q(s).getBoundingClientRect(), sc=q('.sales-detail-scroll');
                return {outer:document.documentElement.scrollWidth,viewport:innerWidth,actionTop:rect('.sales-report-actions').top,inputTop:rect('.sales-report-date input').top,scroll:sc.scrollWidth,visible:sc.clientWidth,cells:q('thead tr').cells.length,align:getComputedStyle(q('.amount-cell')).textAlign}
            }""")
            assert state["outer"]<=state["viewport"]+1,(direction,width,state)
            assert state["cells"]==11 and state["align"]=="end",(direction,width,state)
            if width==1600:assert abs(state["actionTop"]-state["inputTop"])<=3,state
            if width==390:assert state["scroll"]>state["visible"],state
    browser.close()
print("PASS compact sales report filter, separate Date, numeric alignment and RTL/mobile table scrolling.")
