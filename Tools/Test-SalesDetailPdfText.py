"""Validate the fixed sales versus sales-with-expenses PDF, including zero sales."""
import os
import re
from pathlib import Path
from pypdf import PdfReader
root=Path(os.environ["RUNNER_TEMP"])/"old-battery-rdlc"
def normalize(text):
    # ReportViewer may extract a PDF font space as U+0003 and minus as U+0010.
    return " ".join(text.replace("\x03", " ").replace("\x10", "-").split())

def report(name):
    matches=list(root.rglob(f"en-KW-{name}.pdf"))
    assert len(matches)==1,matches
    return normalize(" ".join(p.extract_text() for p in PdfReader(matches[0]).pages))
sale=report("sales-detail")
expense=report("sales-expenses")
empty=report("sales-empty-expenses")
hidden=report("sales-hidden-commission")
for txt in (sale,expense):
    for marker in ("INV-2-000123","GALES","N100","DIN55","7.000","15.000","22.000","Subtotal","BATTERY","WIPERS","Date","Sample Branch Address","12345678","test@example.com"):
        assert marker in txt,(marker,txt)
    assert "Old" in txt,txt
    assert txt.count("26-12-2026")>=3,("Separate date cells",txt)
assert "Grand total" in sale,sale
for marker in ("Battery Sub Total","Others Subtotal","Total Sales","KNET Amount","WAMD","Expense"):
    assert marker in expense,(marker,expense)
assert re.search(r"Expense\s+5\.000",expense) and re.search(r"Cash\s+2\.000",expense),expense
assert "Commission paid (period)" in sale and "1.500" in sale,sale
assert "commission" not in hidden.lower() and "1.500" not in hidden,hidden
assert "Battery Sub Total" not in sale,sale
assert "-5.000" in empty and "Total Sales" in empty,empty
print("PASS actual sales detail PDFs: subtotal, expense subtraction, empty-sale period and two document modes.")

multi=list(root.rglob("en-KW-sales-multipage.pdf"))
assert len(multi)==1,multi
pages=[normalize(p.extract_text()) for p in PdfReader(multi[0]).pages]
summary=[p for p in pages if "Battery Sub Total" in p]
assert len(summary)==1 and "Total Sales" in summary[0] and "Expense" in summary[0] and re.search(r"Cash\s+2\.000",summary[0]),pages
for page in pages:
    if "INV-2-000123" in page:
        assert "Document no." in page and "Part no." in page and "KNET" in page,(page,pages)
assert "Sample Branch Address" in pages[0] and all("Sample Branch Address" not in p for p in pages[1:]),pages
joined=" ".join(pages)
assert joined.count("Subtotal (KD)")==2 and joined.count("766.000")==2 and "778.000" in summary[0] and "756.000" in summary[0],pages
# The physical header must also repeat in the Arabic PDF (Latin tender labels are unchanged).
ar=list(root.rglob("ar-KW-sales-multipage.pdf"))
assert len(ar)==1,ar
ar_pages=[normalize(p.extract_text()) for p in PdfReader(ar[0]).pages]
for page in ar_pages:
    if "INV-2-000123" in page:
        assert "KNET" in page and "Cash" in page,(page,ar_pages)
print("PASS multipage physical headers, exact category subtotals and final total remain together.")


replacement=report("sales-replacements")
for marker in ("BR-2-000001","BR-2-000002","BR PAID A","BR PAID B","BR ZERO","4.500","19.500","26.500","Total Sales","Expense"):
    assert marker in replacement,(marker,replacement)
print("PASS actual sales-with-expenses PDF includes BR charges once and leaves zero replacements visible.")

other=report("sales-other")
for marker in ("OTHER TENDER","CREDIT ITEM","1.250","6.000","7.250","Net sales less recorded tender","Grand total","Other"):
    assert marker in other,(marker,other)
for marker in ("BATTERY","WIPERS","Subtotal"):
    assert marker in other,(marker,other)
daily=report("daily-sales")
for marker in ("Daily Sales Report","Invoice / return / BR count","22.500","3.000","19.500","Total","Sample Branch Address","12345678"):
    assert marker in daily,(marker,daily)
print("PASS category subtotals, other tender and daily posted-document summary PDFs.")

approved=report("approved-expense-footer")
for label,value in (("Battery Sub Total","561.000"),("Others Subtotal","30.000"),("Total Sales","591.000"),("KNET Amount","30.000"),("WAMD","100.000"),("Expense","12.000"),("Cash","449.000")):
    assert re.search(re.escape(label)+r"\s+"+re.escape(value),approved),(label,value,approved)
assert "Credit / advances / adjustments" not in approved and "Cash portion of expense" not in approved,approved
mixed=report("expense-footer-mixed")
for label,value in (("WAMD","15.000"),("Other tender","5.000"),("Credit / advances / adjustments","10.000"),("Expense","6.000"),("Cash portion of expense","4.000"),("Cash","16.000")):
    assert re.search(re.escape(label)+r"\s+"+re.escape(value),mixed),(label,value,mixed)
print("PASS approved seven-row footer 591-30-100-12=449; mixed credit, noncash expense and tender reconciliation.")
