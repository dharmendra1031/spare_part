# Text extraction is CI-only; production report is a static RDLC.
import os,re
from pathlib import Path
from pypdf import PdfReader
root=Path(os.environ["RUNNER_TEMP"])/"fixed-invoice-test"
files=list(root.rglob("*-A4.pdf"))
assert len(files)>=14, f"Expected all invoice scenarios, got {len(files)}"
for path in files:
    expected="201" if path.name.startswith("en-KW-") else "101"
    actual=" ".join(PdfReader(path).pages[0].extract_text().split())
    assert re.search(r"POS\s+Terminal\s*:\s*"+expected+r"\b",actual,re.I), (path.name,actual[:800])
    print("PASS saved POS terminal",expected,path.name)

for path in files:
    if "-settings-" not in path.name: continue
    actual=" ".join(PdfReader(path).pages[0].extract_text().split())
    grouped="-grouped-" in path.name
    assert ("1,234.500" if grouped else "1234.500") in actual, (path.name,actual)
    assert ("KD" if grouped else "KWD")+" " in actual, (path.name,actual)
    assert ("ARABIC-PART-FIXTURE" in actual)==grouped, (path.name,actual)
    assert bool(re.search(r"VAT\s*\(5\s*%\)",actual))==grouped, (path.name,actual)
    assert ("61.725" in actual), (path.name,actual)
    print("PASS static invoice settings",path.name)


# The old battery is an internal receipt unless it has a value and branch print
# settings permit showing it. Hidden priced exchanges must reconcile as ordinary discount.
for language in ("en-KW", "ar-KW"):
    for scenario, visible, discount, total in (
        ("exchange", True, "2.000", "29.400"),
        ("hidden-exchange", False, "7.000", "29.400"),
        ("zero-exchange-yes", False, "2.000", "34.650"),
        ("zero-exchange-no", False, "2.000", "34.650"),
    ):
        matches=[p for p in files if p.name == f"{language}-{scenario}-A4.pdf"]
        assert len(matches)==1, (language, scenario)
        path=matches[0]
        actual=" ".join(" ".join(page.extract_text().split()) for page in PdfReader(path).pages)
        assert ("OLD-MODEL-77" in actual)==visible, (path.name, actual)
        assert bool(re.search(r"Old\s+Battery\s+Exchange",actual,re.I))==visible, (path.name,actual)
        assert "35.000" in actual and total in actual, (path.name,actual)
        assert re.search(r"KD\s*"+re.escape(discount)+r"(?![0-9.])",actual), (path.name,actual)
        if visible:
            assert re.search(r"KD\s*5\.000(?![0-9.])",actual), (path.name,actual)
        else:
            assert not re.search(r"KD\s*5\.000(?![0-9.])",actual), (path.name,actual)
        print("PASS old-battery customer PDF visibility and reconciliation",path.name)
