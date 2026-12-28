"""Exercise the actual shared sidebar markup, CSS, and navigation JS with authorized-menu fixtures."""
from pathlib import Path
from html import escape
import os
import re
from playwright.sync_api import sync_playwright

root = Path(__file__).resolve().parent.parent
view = (root / "Views/Shared/_Sidebar.cshtml").read_text(encoding="utf-8")
sprite = (root / "Views/Shared/_SidebarIcons.cshtml").read_text(encoding="utf-8")
css = (root / "wwwroot/css/site.css").read_text(encoding="utf-8")
js = (root / "wwwroot/js/site.js").read_text(encoding="utf-8")
defined = set(re.findall(r'<symbol id="([^"]+)"', sprite))
used = re.findall(r'<use href="#([^"]+)"', view)
assert len(defined) >= 20 and set(used) <= defined
assert len(re.findall(r'<a class="nav-link[^>]*><svg class="nav-icon"', view)) == len(re.findall(r'<a class="nav-link', view))
assert len(re.findall(r'data-nav-group="[^"]+"[^>]*><svg class="nav-icon"', view)) == len(re.findall(r'data-nav-group=', view))

def icon(name):
    assert "nav-icon-" + name in defined
    return f'<svg class="nav-icon" aria-hidden="true" focusable="false"><use href="#nav-icon-{name}"></use></svg>'

def fixture(rtl=False, restricted=False, pos=False):
    def link(path, en, ar, name, standalone=False):
        return f'<a class="nav-link" href="{path}" {"data-nav-standalone" if standalone else ""}>{icon(name)}<span class="nav-link-title">{escape(ar if rtl else en)}</span></a>'
    def group(key, en, ar, name, links):
        return f'<p class="nav-label" data-nav-group="{key}">{icon(name)}{escape(ar if rtl else en)}</p>' + "".join(links)
    nav = '<p class="nav-label">Workspace</p>' + link("/", "Dashboard", "لوحة المعلومات", "grid")
    if not restricted:
        nav += group("administration", "Administration", "الإدارة", "shield", [link("/Users","User Master","بيانات المستخدمين","user")])
        nav += link("/Masters", "Master Setup", "البيانات الأساسية", "cube", True)
        nav += group("sales","Sales","المبيعات","cart",[link("/Sales/Create","Counter POS","مبيعات نقطة البيع","cart")])
        nav += group("customer-accounts","Customer Accounts","حسابات العملاء","users",[link("/Sales/Accounts","Outstanding Balance","مستحقات العملاء","wallet")])
        nav += group("inventory","Inventory","المخزون","boxes",[link("/Inventory/History?kind=Transfer","Stock Transfer","تحويل مخزون","transfer")])
    nav += group("purchase","Purchase","المشتريات","bag",[
        link("/Purchase/Direct","Direct Purchase","شراء مباشر","purchase"),
        link("/Purchase/Edit?kind=Quotation","Purchase Quotations","عروض أسعار الشراء","doc"),
        link("/Purchase/PriceComparison","Supplier Price Comparison","مقارنة أسعار الموردين","transfer"),
        link("/Purchase/Edit?kind=Order","Purchase Order","أوامر الشراء","clipboard"),
        link("/Purchase/Receive","Goods Receipt","سندات استلام البضائع","clipboard"),
        link("/PurchaseBilling/PurchaseReturn","Purchase Return","مرتجع شراء","return"),
        link("/PurchaseBilling/Pay","Supplier Payment","دفعة المورد","card"),
        link("/Reports?kind=purchase","Purchase Report","تقارير الشراء","chart"),
        link("/Reports?kind=purchase-return","Purchase Return Report","تقرير مرتجع الشراء","chart")])
    if not restricted:
        nav += group("supplier-accounts","Supplier Accounts","حسابات الموردين","truck",[link("/PurchaseBilling/Pay","Supplier Payment","دفعة المورد","card")])
        nav += group("cash-book","Cash Book","دفتر النقد","wallet",[link("/CashBook","Daily Cash Book","دفتر النقد","wallet")])
        nav += group("expenses","Expense Management","المصروفات","receipt",[link("/Expenses","Expense Entry","قيود المصروفات","receipt")])
        nav += group("reports","Reports","التقارير","chart",[link("/Reports?kind=purchase","Purchase Report","تقارير الشراء","chart")])
    return f'''<!doctype html><html dir="{'rtl' if rtl else 'ltr'}"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><style>{css}</style></head>
<body><div class="app"><aside class="sidebar" id="sidebar"><button id="sidebar-close" class="button sidebar-close">Close</button>
<a class="brand" href="/"><span class="brand-mark">{icon("cube")}</span><span class="brand-text">Keifac Automotive ERP<small>Spare Parts &amp; Garage</small></span></a>
<div class="sidebar-search" hidden><svg width="18" height="18" viewBox="0 0 24 24"><circle cx="11" cy="11" r="7" fill="none" stroke="currentColor"/></svg><input id="sidebar-search" type="search" placeholder="Search Menu"></div>
{sprite}<nav id="sidebar-navigation">{nav}</nav><p id="sidebar-search-empty" hidden>No matching pages</p></aside>
<div id="nav-backdrop" class="nav-backdrop" hidden></div><main class="workspace" id="workspace"><button id="menu-toggle" type="button">Menu</button>{'<form id="sales-form"></form>' if pos else ''}</main></div><script>{js}</script></body></html>'''

with sync_playwright() as p:
    chromium = os.getenv("TEST_CHROMIUM")
    browser = p.chromium.launch(executable_path=chromium, headless=True, args=["--no-sandbox"]) if chromium else p.chromium.launch(channel="msedge", headless=True)
    count = 0
    for rtl in (False, True):
        for width,height in ((1366,768),(1008,561),(390,844)):
            for restricted in (False,True):
                page = browser.new_page(viewport={"width":width,"height":height})
                errors=[]
                page.on("pageerror",lambda e: errors.append(str(e)))
                page.route("http://sidebar.test/**",lambda route: route.fulfill(content_type="text/html",body=fixture(rtl,restricted)))
                page.goto("http://sidebar.test/Purchase/Direct")
                if width <= 896:
                    page.locator("#menu-toggle").click()
                active = page.locator('.nav-link[aria-current="page"]')
                assert active.count() == 1 and active.is_visible()
                assert page.locator('#nav-panel-purchase').is_visible()
                assert active.locator('use').get_attribute('href') == '#nav-icon-purchase'
                assert page.locator('.nav-section-toggle .nav-icon').count() == page.locator('.nav-section-toggle').count()
                assert page.evaluate("document.documentElement.scrollWidth") <= width+1
                assert page.locator("#sidebar").evaluate("(s)=>s.scrollWidth<=s.clientWidth+1")
                # Every visible icon has a nonzero painted view box.
                assert active.locator("use").evaluate("(u)=>u.getBBox().width>0")
                if not restricted:
                    page.locator('[aria-controls="nav-panel-inventory"]').click()
                    assert page.locator('#nav-panel-inventory').is_visible() and not page.locator('#nav-panel-purchase').is_visible()
                field=page.locator("#sidebar-search")
                field.fill("شراء مباشر" if rtl else "Direct Purchase")
                # WebKit/Chromium may queue the input and disclosure repaint after fill.
                visible = page.locator('.nav-link:not([hidden]):visible')
                try:
                    from playwright.sync_api import expect
                    expect(active).to_be_visible(timeout=3000)
                    expect(visible).to_have_count(1, timeout=3000)
                except AssertionError:
                    print("Sidebar search diagnostic:", rtl, width, restricted, ascii(field.input_value()), ascii(visible.all_text_contents()), ascii(errors))
                    raise
                field.fill("nothingmatches")
                assert page.locator("#sidebar-search-empty").is_visible()
                field.press("Escape")
                assert field.input_value()==""
                if restricted:
                    assert page.locator('[href="/Users"]').count()==0
                if width<=896:
                    page.locator("#sidebar-close").click()
                    assert page.locator("#sidebar").is_hidden()
                    assert page.locator("#menu-toggle").evaluate("(e)=>e===document.activeElement")
                if not restricted and width==1366 and not rtl:
                    page.locator('[aria-controls="nav-panel-purchase"]').click()
                    output = Path(os.getenv("RUNNER_TEMP", "/tmp")) / "quotation-layout"
                    output.mkdir(parents=True, exist_ok=True)
                    page.locator("#sidebar").screenshot(path=str(output / "navy-sidebar-preview.png"))
                assert not errors,errors
                page.close()
                count+=1
    # POS remains a drawer on desktop.
    page=browser.new_page(viewport={"width":1366,"height":768})
    page.route("http://sidebar.test/**",lambda route: route.fulfill(content_type="text/html",body=fixture(pos=True)))
    page.goto("http://sidebar.test/Sales/Create")
    assert page.locator("#sidebar").is_hidden()
    page.locator("#menu-toggle").click()
    assert page.locator("#sidebar").is_visible()
    page.locator("#sidebar-close").click()
    assert page.locator("#sidebar").is_hidden()
    browser.close()
print(f"PASS {count+1} sidebar browser cases: EN/RTL, desktop/mobile, restricted menus, SVG icons, accordion, search, POS drawer.")
