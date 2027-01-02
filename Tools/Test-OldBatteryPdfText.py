"""Check actual rendered receipt and report contain different, appropriate data."""
import os
from pathlib import Path

from pypdf import PdfReader

root = Path(os.environ["RUNNER_TEMP"]) / "old-battery-rdlc"

def read(language, scenario):
    matches = list(root.rglob(f"{language}-{scenario}.pdf"))
    assert len(matches) == 1, matches
    # ReportViewer's Arabic text extraction may replace date punctuation with a
    # control character. Normalize it but keep exact transaction identifiers and amounts.
    return " ".join(
        page.extract_text().replace("\x10", "-").replace("\x03", " ")
        for page in PdfReader(matches[0]).pages
    ).split()

for language in ("en-KW", "ar-KW"):
    receipt = " ".join(read(language, "cash-purchase"))
    report = " ".join(read(language, "cash-report"))
    for expected in (
        "OLD BATTERY CASH PURCHASE RECEIPT", "Sample automotive company",
        "Sample branch", "Sample operator", "OB-2-000004", "Bosch / S4 95 Ah",
        "2.500", "5.000",
    ):
        assert expected in receipt, (language, "receipt", expected, receipt)
    assert "01-12-2026" not in receipt, (language, receipt)
    assert "OLD BATTERY CASH PURCHASE REPORT" in report, (language, report)
    for expected in ("Sample branch", "OB-2-000004", "2.500", "5.000"):
        assert expected in report, (language, report)
    if language == "en-KW":
        for report_only in ("Period:", "Receipts", "Batteries received", "Actual old battery purchases paid separately"):
            assert report_only in report and report_only not in receipt, (report_only, report, receipt)
        assert "Paid (KD)" in receipt, receipt
    print(f"PASS {language}: individual receipt vs cash purchase report PDF")

multi = list(root.rglob("en-KW-multipage.pdf"))
assert len(multi) == 1, multi
pages = [" ".join(p.extract_text().replace("\x03", " ").split()) for p in PdfReader(multi[0]).pages]
assert len(pages) > 1
assert "Sample branch" in pages[0] and all("Sample branch" not in p for p in pages[1:]), pages
assert all("Sample automotive company" not in p for p in pages), pages
assert all("Received date" in page and "Qty" in page for page in pages), pages
joined = " ".join(pages)
for index in range(1, 76):
    assert joined.count(f"INV-2-{index:06d}") == 1, (index, joined)
print("PASS multipage old battery history headings, all 75 records, original receipt unchanged.")
