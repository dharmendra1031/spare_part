"""Browser layout fixture for the production chart CSS; amounts below are illustrative."""
from pathlib import Path
from playwright.sync_api import sync_playwright
import os
root=Path(__file__).resolve().parents[1]
css=(root/"wwwroot/css/site.css").read_text(encoding="utf-8")+"\n"+(root/"wwwroot/css/visual-charts.css").read_text(encoding="utf-8")
view=(root/"Views/Shared/_VisualChart.cshtml").read_text(encoding="utf-8")
assert "visual-chart-fill" in view and "visual-chart-axis" in view and "Unknown" in view
home=(root/"Views/Home/Index.cshtml").read_text(encoding="utf-8")
assert "dashboard-hero" not in home and "Today's money activity" not in home and "TodayPartsSales" not in home
assert "compact-primary-grid" in home and "compact-stock-bar" in home and "compact-secondary-grid" in home
assert "else if(allZero" in view
reportview=(root/"Views/Reports/Index.cshtml").read_text(encoding="utf-8")
assert '_ReportSelector' in reportview and '<input type="hidden" name="kind"' in reportview
assert '_ReportWorkspace' in reportview and 'report-chart-disclosure" open' not in reportview
selector=(root/"Views/Shared/_ReportSelector.cshtml").read_text(encoding="utf-8")
workspace=(root/"Views/Shared/_ReportWorkspace.cshtml").read_text(encoding="utf-8")
catalog=(root/"Data/ReportWorkspace.cs").read_text(encoding="utf-8")
sidebar=(root/"Views/Shared/_Sidebar.cshtml").read_text(encoding="utf-8")
assert 'x.Category==current.Category' in selector and 'data-native-select' in selector
assert 'new[]{"Sales","Inventory","Purchase","Accounts"}' in workspace
assert 'CanAsync("Reports","View")' in catalog and 'CanAsync("Reports","Consolidated")' in catalog
assert sidebar.count("data-report-workspace-link")==1
assert "asp-route-kind=\"daily-sales\"" not in reportview
assert "visual-report-split" not in reportview and "report-chart-disclosure" in reportview
assert reportview.count('<partial name="_ListPager" />')==1 and 'ViewData["InlineListPager"]=true' in reportview
assert 'name="page" type="number"' in (root/"Views/Shared/_ListPager.cshtml").read_text(encoding="utf-8")
out=Path(os.environ.get("RUNNER_TEMP","/tmp"))/"visual-chart-layout"
out.mkdir(parents=True,exist_ok=True)
def chart(title, labels, dual=False):
    rows=[]
    for i,label in enumerate(labels):
        amount=-20 if i==2 else (i+1)*10
        left=0 if amount<0 else 25
        width=25 if amount<0 else min(75,amount)
        series_label='<span class="visual-chart-series-label">Sales</span>' if dual else ''
        line=f'<div class="visual-chart-line">{series_label}<div class="visual-chart-track"><span class="visual-chart-axis" style="left:25%"></span><span class="visual-chart-fill {"negative" if amount<0 else "green"}" style="left:{left}%;width:{width}%"></span></div><bdi class="visual-chart-number">{amount:.3f}</bdi></div>'
        if dual:
            line+='<div class="visual-chart-line"><span class="visual-chart-series-label">Purchases</span><div class="visual-chart-track"><span class="visual-chart-axis" style="left:25%"></span><span class="visual-chart-fill blue" style="left:25%;width:32%"></span></div><bdi class="visual-chart-number">123.456</bdi></div>'
        rows.append(f'<div class="visual-chart-row"><bdi class="visual-chart-label">{label}</bdi><div class="visual-chart-series">{line}</div></div>')
    return f'<section class="visual-chart"><header class="visual-chart-heading"><div><h3>{title}</h3><p>Whole selected period · net posted activity</p></div><span class="visual-chart-unit">KD</span></header><div class="visual-chart-rows">{"".join(rows)}</div></section>'
def fixture(rtl,report):
    content=('<div class="page-heading report-workspace-heading"><h1>Reports</h1><div class="report-workspace-meta"><span>Branch: Bait Batariyat</span><bdi>29-12-2026</bdi></div></div><nav class="report-workspace-tabs"><a class="is-current" aria-current="page" href="/Reports?kind=daily-sales">Sales</a><a href="/Inventory">Inventory</a><a href="/Reports?kind=purchase">Purchase</a><a href="/Sales/Accounts">Accounts</a></nav><section class="report-flow"><form class="report-filter-form"><div class="form-grid"><div class="field report-workspace-selector"><label>Report</label><select id="report-workspace-select" data-native-select><option>Sales</option></select></div><div class="field"><label>From</label><input type="date"></div><div class="field"><label>To</label><input type="date"></div></div><div class="form-actions"><button class="button primary">Search</button><button class="button secondary">Print</button></div></form><div class="visual-report-totals">'+''.join(f'<article class="visual-total {tone}"><span>{label}</span><strong>1,234.567</strong></article>' for label,tone in [('Posted','blue'),('Returns','red'),('Net','green')])+'</div><details class="report-chart-disclosure"><summary>Chart</summary>'+chart("Net sales",["19 Dec","20 Dec","21 Dec","22 Dec","23 Dec","24 Dec"])+'</details><div class="visual-report-table"><div class="table-scroll"><table class="data-table"><thead><tr>'+''.join(f'<th>Column {i}</th>' for i in range(6))+'</tr></thead><tbody><tr>'+''.join('<td>123.456</td>' for _ in range(6))+'</tr></tbody></table></div></div><nav class="pager list-pager">Records: 20 <input type="number" value="1" min="1" max="2"><button>Go</button></nav></section>') if report else ('<div class="compact-primary-grid">'+''.join(f'<a class="compact-metric {tone}"><span class="compact-metric-icon">↗</span><span class="compact-metric-label">{title}</span><strong>1,234.567</strong><small>Net · KD</small></a>' for title,tone in [("Sales today","green"),("Purchases today","blue"),("Collection today","teal"),("Expenses today","red")])+'</div><div class="visual-dashboard-charts compact-charts">'+chart("Last 7 days",[f"{i} Dec" for i in range(18,25)],True)+'<section class="visual-chart compact-stock-alerts"><h3>Stock alerts</h3><a class="compact-stock amber"><span class="compact-stock-icon">!</span><span>Low stock</span><strong>4</strong></a><a class="compact-stock red"><span class="compact-stock-icon">×</span><span>Out of stock</span><strong>80</strong></a><div class="compact-stock-bar"><span class="amber" style="width:5%"></span><span class="red" style="width:95%"></span></div></section></div><div class="compact-secondary-grid"><a class="compact-metric blue"><span>Known stock value</span><strong>1,234.567</strong></a><a class="compact-metric blue"><span>Active customers</span><strong>2</strong></a></div>')
    return f'<!doctype html><html dir="{"rtl" if rtl else "ltr"}"><head><meta name="viewport" content="width=device-width,initial-scale=1"><style>{css}</style></head><body><main style="padding:12px">{content}</main></body></html>'
with sync_playwright() as p:
    browser=p.chromium.launch(executable_path=os.environ["TEST_CHROMIUM"],headless=True,args=["--no-sandbox"]) if os.environ.get("TEST_CHROMIUM") else p.chromium.launch(channel="msedge" if os.name=="nt" else "chromium",headless=True)
    for width,height in [(1920,1080),(1366,768),(1008,561),(390,844),(360,640)]:
        for rtl in [False,True]:
            for report in [False,True]:
                page=browser.new_page(viewport={"width":width,"height":height})
                page.set_content(fixture(rtl,report))
                if report:
                    assert page.locator(".report-workspace-tabs a").count()==4
                    assert page.locator("#report-workspace-select").count()==1
                    assert not page.locator(".report-chart-disclosure").evaluate("(e)=>e.open")
                    page.locator(".report-chart-disclosure summary").click()
                checks=page.evaluate("""()=>{const rect=e=>e.getBoundingClientRect();return {width:document.documentElement.scrollWidth,good:[...document.querySelectorAll('.visual-chart-line')].every(l=>{const t=rect(l.querySelector('.visual-chart-track'));const n=rect(l.querySelector('.visual-chart-number'));return t.width>=20&&(t.right<=n.left+1||n.right<=t.left+1)}),bars:[...document.querySelectorAll('.visual-chart-fill')].every(b=>{const r=rect(b),t=rect(b.parentElement);return r.left>=t.left-1&&r.right<=t.right+1})}}""")
                label=f"{width}x{height}-{'rtl' if rtl else 'ltr'}-{'report' if report else 'dashboard'}"
                assert checks["width"]<=width+1 and checks["good"] and checks["bars"],(label,checks)
                if report:
                    assert page.locator(".report-filter-form").count()==1 and page.locator(".list-pager").count()==1
                    panel=page.locator(".report-flow").bounding_box()
                    table=page.locator(".visual-report-table").bounding_box()
                    assert abs(panel["width"]-table["width"])<=2,(label,panel,table)
                    page.locator(".report-chart-disclosure summary").click()
                    assert not page.locator(".report-chart-disclosure").evaluate("(e)=>e.open")
                    page.locator(".report-chart-disclosure summary").click()
                page.screenshot(path=str(out/(label+".png")),full_page=True)
                page.close()
                print("PASS",label)
    browser.close()
# Report filter behavior with the real shared JS (no production database).
from urllib.parse import urlparse, parse_qs
sitejs=(root/"wwwroot/js/site.js").read_text(encoding="utf-8")
daily=(root/"Views/Reports/DailySales.cshtml").read_text(encoding="utf-8")
toggle=(root/'Views/Shared/_ReportViewToggle.cshtml').read_text(encoding='utf-8')
assert 'data-report-auto' in daily and '_ReportViewToggle' in daily and 'name="view" value="summary"' in toggle and 'name="view" value="details"' in toggle
assert 'UiText.Get("Search")' not in daily
with sync_playwright() as p:
    browser=p.chromium.launch(executable_path=os.environ["TEST_CHROMIUM"],headless=True,args=["--no-sandbox"]) if os.environ.get("TEST_CHROMIUM") else p.chromium.launch(channel="msedge" if os.name=="nt" else "chromium",headless=True)
    page=browser.new_page()
    def serve(route):
        q=parse_qs(urlparse(route.request.url).query)
        current=q.get("view",["summary"])[0]
        first=q.get("from",["2026-12-26"])[0]
        last=q.get("to",["2026-12-28"])[0]
        route.fulfill(content_type="text/html",body=f"""<!doctype html><html><body><main>
        <form data-report-auto method="get" action="/Reports">
        <input name="kind" type="hidden" value="daily-sales">
        <input type="date" name="from" value="{first}" required>
        <input type="date" name="to" value="{last}" required>
        <input type="radio" name="view" value="summary" {'checked' if current=='summary' else ''}>
        <input type="radio" name="view" value="details" {'checked' if current=='details' else ''}>
        <button name="pdf" value="true" type="submit" formtarget="_blank">Print</button>
        </form></main><script>{sitejs}</script></body></html>""")
    page.route("https://report-fixture.invalid/**",serve)
    page.goto("https://report-fixture.invalid/Reports")
    page.locator('[name="from"]').fill("2026-12-27")
    page.wait_for_url("**from=2026-12-27**")
    assert "pdf=" not in page.url
    page.locator('[name="view"][value="details"]').check()
    page.wait_for_url("**view=details")
    assert "from=2026-12-27" in page.url and "to=2026-12-28" in page.url
    previous=page.url
    page.locator('[name="from"]').fill("2026-12-29")
    page.wait_for_timeout(450)
    assert page.url==previous
    page.locator('[name="to"]').fill("2026-12-29")
    page.wait_for_url("**from=2026-12-29**")
    assert "view=details" in page.url and "pdf=" not in page.url
    browser.close()
    print("PASS Auto-load, invalid range guard, Summary/Details and no accidental print")
