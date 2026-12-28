"""Validate the fixed sales versus sales-with-expenses PDF, including zero sales."""
import os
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
for txt in (sale,expense):
    for marker in ("INV-2-000123","GALES","N100","DIN55","7.000","15.000","22.000","Subtotal","Date","Sample Branch Address","12345678","test@example.com"):
        assert marker in txt,(marker,txt)
    assert "Old" in txt,txt
    assert txt.count("26-12-2026")>=3,("Separate date cells",txt)
for marker in ("Less: expenses","POS exchange credit (already adjusted)","Less: old battery cash purchase","Sales after deductions","3.000","2.000","17.000"):
    assert marker in expense,(marker,expense)
assert "Sales after deductions" not in sale,sale
assert "Less: expenses" not in sale,sale
assert "-5.000" in empty and "Sales after deductions" in empty,empty
print("PASS actual sales detail PDFs: subtotal, expense subtraction, empty-sale period and two document modes.")

multi=list(root.rglob("en-KW-sales-multipage.pdf"))
assert len(multi)==1,multi
pages=[normalize(p.extract_text()) for p in PdfReader(multi[0]).pages]
summary=[p for p in pages if "Sales after deductions" in p]
assert len(summary)==1 and "Subtotal" in summary[0] and "Less: expenses" in summary[0] and "Less: old battery cash purchase" in summary[0] and "POS exchange credit (already adjusted)" in summary[0], pages
print("PASS multipage subtotal, expenses and final total remain together.")


replacement=report("sales-replacements")
for marker in ("BR-2-000001","BR-2-000002","BR PAID A","BR PAID B","BR ZERO","4.500","19.500","26.500","21.500","Sales after deductions"):
    assert marker in replacement,(marker,replacement)
print("PASS actual sales-with-expenses PDF includes BR charges once and leaves zero replacements visible.")
