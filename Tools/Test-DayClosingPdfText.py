"""Check actual fixed A4 render: no missing/duplicated sections, exact sample values."""
from pathlib import Path
import os
from pypdf import PdfReader
root = Path(os.environ['RUNNER_TEMP']) / 'old-battery-rdlc'
def load(name):
    files=list(root.rglob(name+'.pdf'))
    assert len(files)==1,files
    return PdfReader(files[0])
def extract(doc):
    return ' '.join(' '.join(p.extract_text().replace('\x03',' ').replace('\x10','-').split()) for p in doc.pages)
for lang in ('en-KW','ar-KW'):
    text=extract(load(lang+'-day-closing'))
    assert '#Error' not in text and '400.000' in text and '900.000' in text and '950.000' in text, text
    for marker in ('Sample Branch Address','87654321','test@example.com'):
        assert marker in text, (marker,text)
    assert 'Company Only Address' not in text and '12345678' not in text and 'Sample Battery House' not in text, text
    if lang=='en-KW':
        assert 'Sample Main Branch' in text and 'Branch: 1' in text, text
        for label in ('DAY CLOSING REPORT','30-12-2026','DC-000001','1. DAILY SALES SUMMARY','2. USER-WISE SALES','3. EXPENSES AND CASH PAYOUTS','4. PAYMENT SUMMARY','5. FINAL CASH IN HAND','Cashier signature','Manager signature','1,000.000','30.000','20.000','100.000','450.000','Ahmed','Mohammed','Ramesh','Admin','CASH DIFFERENCE'):
            assert label.lower() in text.lower(), (label,text)
    multi=extract(load(lang+'-multipage-day-closing'))
    for i in range(1,91): assert multi.count(f'User {i:03d}')==1,(i,multi)
    print('PASS',lang,'actual Day Closing PDF content and multipage completeness')
