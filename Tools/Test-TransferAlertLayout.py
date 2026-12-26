# Isolated browser fixture, with simulated JSON and no external provider or customer data.
from pathlib import Path
from playwright.sync_api import sync_playwright, expect
from urllib.parse import parse_qs
root=Path(__file__).resolve().parent.parent
css='\n'.join((root/'wwwroot/css'/p).read_text(encoding='utf-8') for p in ['site.css','transfer-alerts.css'])
js=(root/'wwwroot/js/transfer-alerts.js').read_text(encoding='utf-8')
with sync_playwright() as p:
    browser=p.chromium.launch(channel='msedge',headless=True)
    for width,height in [(360,640),(768,500),(1366,768)]:
        for direction in ['ltr','rtl']:
            page=browser.new_page(viewport={'width':width,'height':height})
            unread=[1]
            latest=[12]
            calls=[]
            html=f'''<!doctype html><html dir="{direction}"><head><meta name="viewport" content="width=device-width,initial-scale=1"><style>{css}</style></head><body><header class="topbar"><span class="topbar-title">Workspace / Dashboard</span><div class="topbar-account"><span>ENG</span>
            <details class="transfer-alerts" id="transfer-alerts" data-branch="2" data-feed="/feed" data-read="/read" data-empty="No alerts" data-error="Error" data-from="From" data-new="New incoming transfers">
            <summary class="button secondary transfer-alert-button">Bell<span id="transfer-alert-badge" class="transfer-alert-badge" hidden></span></summary>
            <section class="transfer-alert-menu"><header><strong>Incoming transfers</strong><button id="transfer-alert-read" type="button" class="button secondary">Mark all read</button></header>
            <p id="transfer-alert-message" role="status"></p><ul id="transfer-alert-list"></ul><a class="button secondary" href="/history">View transfer history</a>
            <form id="transfer-alert-token" hidden><input name="__RequestVerificationToken" value="fixture-token"></form></section></details>
            <div id="transfer-alert-toast" class="transfer-alert-toast" role="status" hidden></div><span>Fixture user</span></div></header></body></html>'''
            def route(r):
                if '/feed?' in r.request.url:
                    assert 'branch=2' in r.request.url
                    r.fulfill(json={'branch':2,'unread':unread[0],'latest':latest[0],'items':[{'id':latest[0],'number':'TRF-1-000001','from':'Source branch','date':'26-12-2026 12:00','unread':unread[0]>0,'url':'/Inventory/Details/12?branch=2'}]})
                elif r.request.url.endswith('/read'):
                    args=parse_qs(r.request.post_data or '')
                    assert args=={'branch':['2'],'through':[str(latest[0])],'__RequestVerificationToken':['fixture-token']}
                    calls.append(args);unread[0]=0;r.fulfill(status=204)
                else:r.fulfill(body=html,content_type='text/html')
            page.route('http://alerts.fixture/**',route);page.goto('http://alerts.fixture/')
            page.add_script_tag(content=js)
            expect(page.locator('#transfer-alert-badge')).to_have_text('1')
            page.locator('#transfer-alerts summary').click()
            expect(page.locator('#transfer-alert-list a')).to_contain_text('TRF-1-000001')
            box=page.locator('.transfer-alert-menu').bounding_box()
            assert box and box['x']>=-1 and box['x']+box['width']<=width+1 and box['y']+box['height']<=height+1,(width,height,direction,box)
            page.locator('#transfer-alert-read').click()
            expect(page.locator('#transfer-alert-badge')).to_be_hidden()
            assert len(calls)==1
            if width==1366 and direction=='ltr':
                latest[0]=13;unread[0]=1
                expect(page.locator('#transfer-alert-toast')).to_be_visible(timeout=8000)
            page.close()
            print('PASS',width,height,direction,'alert menu bounds, unread badge, branch/token mark-read')
    browser.close()
