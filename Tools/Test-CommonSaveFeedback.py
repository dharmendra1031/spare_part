# Real browser form POST/redirect, shared feedback dialog and print handoff; no live data.
from pathlib import Path
from http.server import BaseHTTPRequestHandler,ThreadingHTTPServer
from urllib.parse import parse_qs,urlparse
from threading import Thread,Event
import json
from playwright.sync_api import sync_playwright
root=Path(__file__).resolve().parent.parent
token="9ac7483e-8868-4ce3-b7cd-22f4f24ae76b"
other="bff0a2cb-acb2-4f10-9e2d-e7c4fb772fe2"
posted=[]
release=Event()
def markup(state="",rtl=False,auto=False,print_token=token):
    data='<p data-erp-feedback-source="success" hidden>Record saved.</p>' if state=="success" else ""
    if state=="branch":
        data='<p data-erp-feedback-source="success" data-erp-feedback-brief="true" hidden>Branch changed. Reopen any forms from your previous branch.</p>'
    if state=="success":
        data+=f'<div data-erp-feedback-source="success" hidden><a data-transaction-print-link data-print-token="{print_token}" data-auto-print="{str(auto).lower()}" href="/Inventory/Print/42" target="_blank">Print saved document</a></div>'
    if state=="error":
        data+='<div class="validation-summary-errors"><ul><li>Insufficient stock.</li></ul></div>'
    value="retry-me" if state=="error" else ""
    return f'''<!doctype html><html lang="{"ar" if rtl else "en"}" dir="{"rtl" if rtl else "ltr"}"><head>
<link rel="stylesheet" href="/site.css"><link rel="stylesheet" href="/save-feedback.css"></head>
<body class="erp-feedback-enabled"><main id="main-content"><h1 style="margin:0">Stock voucher</h1>{data}
<form action="/entry" method="post" data-save-print><input type="hidden" name="Token" value="{token}">
<input id="reason" name="Note" required value="{value}" {"class=input-validation-error" if state=="error" else ""}>
<button id="save" type="submit" data-busy-text="Saving">Save</button><button id="print" type="submit" name="print" value="true">Save &amp; Print</button></form></main>
<dialog id="erp-save-feedback" class="erp-save-feedback" data-processing="Processing…" data-success="Saved successfully" data-error="Please check" data-warning="Attention" data-wait="Please wait">
<div class="erp-feedback-icon"></div><h2 id="erp-feedback-title"></h2><div class="erp-feedback-content"></div><button type="button" class="erp-feedback-ok">OK</button></dialog>
<script src="/site.js" defer></script><script src="/save-and-print.js" defer></script><script src="/save-feedback.js" defer></script></body></html>'''
class Fixture(BaseHTTPRequestHandler):
    def log_message(self,*args):pass
    def send(self,body,ctype="text/html"):
        self.send_response(200);self.send_header("Content-Type",ctype);self.end_headers();self.wfile.write(body.encode())
    def do_GET(self):
        path=urlparse(self.path).path;q=parse_qs(urlparse(self.path).query)
        if path=="/Inventory/Print/42":return self.send("Saved stock voucher 42","text/plain")
        if path=="/purchase-print-wait.html":raise AssertionError("obsolete waiting page requested")
        if path.endswith(".js"):return self.send((root/"wwwroot/js"/path[1:]).read_text(encoding="utf-8"),"application/javascript")
        if path.endswith(".css"):return self.send((root/"wwwroot/css"/path[1:]).read_text(encoding="utf-8"),"text/css")
        return self.send(markup(q.get("state",[""])[0],q.get("rtl",["0"])[0]=="1",q.get("auto",["0"])[0]=="1",q.get("token",[token])[0]))
    def do_POST(self):
        fields=parse_qs(self.rfile.read(int(self.headers["Content-Length"])).decode());posted.append(fields)
        release.wait(5)
        if fields.get("Note")==["retry-me"]:return self.send(markup("error"))
        if self.headers.get("X-Requested-With")=="XMLHttpRequest":
            assert fields.get("print")==["true"]
            return self.send(json.dumps({"id":42,"token":other if fields.get("Note")==["mismatch"] else token,
                 "printUrl":"/Inventory/Print/42","nextUrl":"/entry?state=success&auto=0"}),"application/json")
        self.send_response(303);self.send_header("Location","/entry?state=success&auto="+("1" if fields.get("print")==["true"] else "0"));self.end_headers()
server=ThreadingHTTPServer(("127.0.0.1",0),Fixture);Thread(target=server.serve_forever,daemon=True).start()
url=f"http://127.0.0.1:{server.server_port}"
with sync_playwright() as p:
    browser=p.chromium.launch(channel="msedge",headless=True)
    page=browser.new_page(viewport={"width":1366,"height":768})
    page.goto(url+"/entry?state=branch")
    page.wait_for_selector('#erp-save-feedback[data-kind="success"][open]')
    assert "Branch changed" in page.locator(".erp-feedback-content").inner_text()
    page.wait_for_selector("#erp-save-feedback",state="hidden",timeout=2000)
    page.goto(url+"/entry?state=success")
    page.wait_for_selector('#erp-save-feedback[data-kind="success"][open]')
    page.wait_for_timeout(1200)
    assert page.locator("#erp-save-feedback").is_visible(), "Ordinary save must retain its longer timeout"
    page.goto(url+"/entry")
    baseline=page.locator("h1").bounding_box()["y"]
    page.fill("#reason","valid")
    # Playwright selectors auto-wait on a pending navigation. Observe the actual
    # dialog synchronously after the application's submit handlers, persist only
    # the boolean evidence, then check it after the real HTTP response/redirect.
    page.evaluate("""() => document.addEventListener('submit', e => {
        const dlg=document.getElementById('erp-save-feedback');
        sessionStorage.setItem('fixtureProcessing', JSON.stringify({
          open:dlg.open, state:dlg.dataset.kind, disabled:document.getElementById('save').disabled,
          visible:getComputedStyle(dlg).display!=='none', prevented:e.defaultPrevented
        }));
    })""")
    release.set();page.locator("#save").click()
    page.wait_for_url("**/entry?state=success&auto=0")
    assert page.evaluate("JSON.parse(sessionStorage.getItem('fixtureProcessing'))")=={"open":True,"state":"processing","disabled":True,"visible":True,"prevented":False}
    page.wait_for_selector('#erp-save-feedback[data-kind="success"][open]')
    assert page.locator("h1").bounding_box()["y"]==baseline and page.locator("#reason").input_value()==""
    assert len(posted)==1 and "print" not in posted[0]
    page.wait_for_selector("#erp-save-feedback",state="hidden",timeout=5000)
    page.fill("#reason","retry-me");page.locator("#save").click()
    page.wait_for_selector('#erp-save-feedback[data-kind="error"][open]')
    assert "Insufficient stock" in page.locator(".erp-feedback-content").inner_text()
    assert page.locator("#reason").input_value()=="retry-me" and page.locator("h1").bounding_box()["y"]==baseline
    page.locator(".erp-feedback-ok").click()
    assert page.locator("#reason").input_value()=="retry-me"
    page.fill("#reason","print-this")
    with page.expect_popup() as popup:page.locator("#print").click()
    printed=popup.value;printed.wait_for_url("**/Inventory/Print/42")
    page.wait_for_url("**/entry?state=success&auto=0")
    assert posted[-1]["print"]==["true"] and len(posted)==3
    assert page.locator("#reason").input_value()==""
    printed.close();page.close()
    # Mismatched saved token must close the reserved tab without opening a different PDF.
    page=browser.new_page()
    page.goto(url+"/entry");page.fill("#reason","mismatch")
    with page.expect_popup() as rejected:page.locator("#print").click()
    bad=rejected.value
    for _ in range(60):
        if bad.is_closed():break
        page.wait_for_timeout(50)
    assert bad.is_closed()
    page.wait_for_selector('#erp-save-feedback[data-kind="warning"][open]')
    assert page.locator("#reason").input_value()=="mismatch"
    page.close()
    page=browser.new_page(viewport={"width":390,"height":844})
    page.goto(url+"/entry?state=error&rtl=1")
    page.wait_for_selector('#erp-save-feedback[data-kind="error"][open]')
    box=page.locator("#erp-save-feedback").bounding_box()
    assert box["x"]>=0 and box["x"]+box["width"]<=390
    print("PASS common feedback: real POST processing, no header shift, fresh success, preserved error form, one Save & Print, exact token, RTL mobile.")
    browser.close()
server.shutdown()
